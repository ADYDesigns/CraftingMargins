// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using System.Net;
using CraftingMargins.Core;
using CraftingMargins.Data;
using CraftingMargins.Data.Etsy;
using Microsoft.Data.Sqlite;

namespace CraftingMargins.Tests;

/// <summary>
/// What was typed in or synced must survive the bad days: restoring twice, a damaged file, a
/// file another program is holding, a sync or a save that stops half way.
/// </summary>
public sealed class IntegrityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "CraftingMarginsTests", Guid.NewGuid().ToString("N"));
    private readonly IAppPaths _paths;
    private readonly Database _db;

    public IntegrityTests()
    {
        Directory.CreateDirectory(_dir);
        _paths = new FolderAppPaths(_dir);
        _db = new Database(_paths.DatabaseFile);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static readonly DateOnly Day = new(2026, 1, 1);
    private void SaveMaterial(string name) => _db.SaveMaterials([new Material { Name = name, Prices = [new(Day, 0.02m)] }]);
    private string MaterialName => Assert.Single(_db.LoadMaterials()).Name;
    private string BackupOn(int day) => Backups.MakeBackup(_db, _paths.BackupFolder, 10, new DateTime(2026, 1, day, 9, 0, 0), _paths)!;

    // ---------- backups ----------

    [Theory]
    [InlineData(0)]     // closing backups turned off
    [InlineData(1)]
    [InlineData(3)]
    public void Restoring_the_oldest_backup_never_deletes_it_first(int keep)
    {
        var files = new List<string>();
        for (int day = 1; day <= 5; day++) { SaveMaterial($"Day {day}"); files.Add(BackupOn(day)); }
        SaveMaterial("Now");

        Backups.Restore(_db, _paths.BackupFolder, files[0], keep, _paths);

        Assert.Equal("Day 1", MaterialName);
        Assert.True(File.Exists(files[0]));                     // still there to restore again
        // What was replaced can be brought back too.
        Backups.Restore(_db, _paths.BackupFolder, Backups.List(_paths.BackupFolder)[0], keep, _paths);
        Assert.Equal("Now", MaterialName);
    }

    [Fact]
    public void A_file_that_is_not_a_backup_is_refused_and_changes_nothing()
    {
        SaveMaterial("Current");
        Directory.CreateDirectory(_paths.BackupFolder);

        var empty = Path.Combine(_paths.BackupFolder, "Crafting Margins Backup 2026-01-01 090000.db");
        File.WriteAllBytes(empty, []);
        Assert.Throws<InvalidDataException>(() => Backups.Restore(_db, _paths.BackupFolder, empty, 3, _paths));

        var other = Path.Combine(_paths.BackupFolder, "Crafting Margins Backup 2026-01-02 090000.db");
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = other, Pooling = false }.ToString()))
        {
            c.Open();
            Database.Exec(c, null, "CREATE TABLE Something(Id INTEGER); PRAGMA user_version = 1;");
        }
        Assert.Throws<InvalidDataException>(() => Backups.Restore(_db, _paths.BackupFolder, other, 3, _paths));

        var text = Path.Combine(_paths.BackupFolder, "Crafting Margins Backup 2026-01-03 090000.db");
        File.WriteAllText(text, new string('x', 5000));
        Assert.Throws<InvalidDataException>(() => Backups.Restore(_db, _paths.BackupFolder, text, 3, _paths));

        Assert.Equal("Current", MaterialName);
    }

    /// <summary>Overwrites the middle of a database file, leaving its first page alone so it still opens.</summary>
    private static void Damage(string file)
    {
        using var f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite);
        f.Seek(4096, SeekOrigin.Begin);
        var junk = new byte[f.Length - 4096];
        Array.Fill(junk, (byte)0xA5);
        f.Write(junk);
    }

    [Fact]
    public void A_damaged_backup_is_refused_and_changes_nothing()
    {
        SaveMaterial("Old");
        var backup = BackupOn(1);
        SaveMaterial("Current");
        Damage(backup);
        Assert.Throws<InvalidDataException>(() => Backups.Restore(_db, _paths.BackupFolder, backup, 3, _paths));
        Assert.Equal("Current", MaterialName);
    }

    [Fact]
    public void Damaged_data_never_pushes_a_good_backup_out()
    {
        SaveMaterial("Good");
        var good = BackupOn(1);
        Damage(_paths.DatabaseFile);
        Assert.ThrowsAny<Exception>(() => Backups.MakeBackup(_db, _paths.BackupFolder, 1, new DateTime(2026, 1, 2, 9, 0, 0), _paths));
        Assert.Equal([good], Backups.List(_paths.BackupFolder));
        Assert.Equal([good], Directory.GetFiles(_paths.BackupFolder));      // no half-made file left behind
    }

    [Fact]
    public void A_backup_can_be_restored_over_damaged_data_and_the_damaged_file_is_kept()
    {
        for (int n = 0; n < 200; n++) _db.LogImport($"file {n}", "Orders", 1, new string('x', 200));
        SaveMaterial("Good");
        var good = BackupOn(1);
        Damage(_paths.DatabaseFile);
        Backups.Restore(_db, _paths.BackupFolder, good, 3, _paths);
        Assert.Equal("Good", MaterialName);
        Assert.Single(Directory.GetFiles(_paths.BackupFolder, "Damaged data *.db"));
    }

    [Fact]
    public void Backing_up_by_hand_with_backups_turned_off_leaves_the_old_ones_alone()
    {
        BackupOn(1);
        BackupOn(2);
        Backups.MakeBackup(_db, _paths.BackupFolder, 0, new DateTime(2026, 1, 3, 9, 0, 0), _paths);
        Assert.Equal(3, Backups.List(_paths.BackupFolder).Count);
    }

    [Fact]
    public void A_data_folder_copy_that_is_cut_off_does_not_look_complete()
    {
        new AppSettings().Save(_paths);
        var to = Path.Combine(Path.GetTempPath(), "CraftingMarginsTests", Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(_paths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.ThrowsAny<IOException>(() => DataLocation.Copy(_dir, to));
            Assert.False(DataLocation.HasData(to));
            DataLocation.Copy(_dir, to);                        // trying again finishes the job
            Assert.True(DataLocation.HasData(to));
            Assert.Empty(Directory.GetFiles(to, "*.copying", SearchOption.AllDirectories));
        }
        finally { try { Directory.Delete(to, true); } catch { } }
    }

    // ---------- settings and category rules ----------

    [Fact]
    public void Category_rules_that_cannot_be_read_are_kept_aside_before_a_new_one_is_saved()
    {
        File.WriteAllText(_paths.CategoryRulesFile, "[{ \"Type\": \"Fee\", broken");
        CategoryRulesStore.Add(_paths, "Fee", "New kind", Category.ListingFees);
        Assert.Equal("New kind", Assert.Single(CategoryRulesStore.Load(_paths)).TitleContains);
        Assert.Contains("broken", File.ReadAllText(_paths.CategoryRulesFile + ".unreadable"));
    }

    [Fact]
    public void Files_another_program_is_holding_are_not_replaced_with_defaults()
    {
        CategoryRulesStore.Add(_paths, "Fee", "Mine", Category.ListingFees);
        using (new FileStream(_paths.CategoryRulesFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => CategoryRulesStore.Add(_paths, "Fee", "Another", Category.ListingFees));
        Assert.Equal("Mine", Assert.Single(CategoryRulesStore.Load(_paths)).TitleContains);

        new AppSettings { ShopName = "My shop" }.Save(_paths);
        using (new FileStream(_paths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => AppSettings.Load(_paths));
        Assert.Equal("My shop", AppSettings.Load(_paths).ShopName);
    }

    // ---------- saves and syncs that stop half way ----------

    [Fact]
    public void Moving_a_listings_costs_happens_completely_or_not_at_all()
    {
        _db.SaveRules([new MappingRule { ListingId = "old", Name = "Rule" }]);
        _db.SaveListingPackaging(new() { ["old"] = 1.5m });
        using (var c = _db.Open())
            Database.Exec(c, null, "CREATE TRIGGER Stop BEFORE INSERT ON DatedSettings BEGIN SELECT RAISE(ABORT, 'disk full'); END");

        Assert.Throws<SqliteException>(() => _db.MoveListingCosts(new Dictionary<string, string> { ["old"] = "new" }));
        Assert.Equal("old", Assert.Single(_db.LoadRules()).ListingId);

        using (var c = _db.Open()) Database.Exec(c, null, "DROP TRIGGER Stop");
        Assert.Equal(1, _db.MoveListingCosts(new Dictionary<string, string> { ["old"] = "new" }));
        Assert.Equal("new", Assert.Single(_db.LoadRules()).ListingId);
        Assert.Equal(1.5m, _db.LoadListingPackaging()["new"]);
    }

    private static string Receipt(int id, long updated, string status = "paid") =>
        $$"""{"receipt_id":{{id}},"status":"{{status}}","is_paid":true,"created_timestamp":{{updated}},"updated_timestamp":{{updated}},"grandtotal":{"amount":1000,"divisor":100},"transactions":[]}""";

    [Fact]
    public async Task An_order_cancelled_on_Etsy_is_marked_even_if_the_sync_is_cut_off_later()
    {
        var start = new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        const int day = 86400;
        _db.UpsertOrders([new Order { OrderId = "1", SaleDate = new DateOnly(2026, 10, 1) }]);
        // Order 1 was cancelled; then 60 newer orders, a day apart, and the connection drops at the 55th.
        var receipts = new List<string> { Receipt(1, start, "canceled") };
        for (int n = 1; n <= 60; n++) receipts.Add(Receipt(100 + n, start + n * day));
        var fake = new FakeEtsy((req, _) =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/receipts")) return FakeEtsy.Json($"{{\"count\":61,\"results\":[{string.Join(",", receipts)}]}}");
            if (path.EndsWith("/155/payments")) throw new HttpRequestException("connection dropped");
            return FakeEtsy.Json("""{"count":0,"results":[]}""");
        });
        var tokens = new EtsyTokens { AccessToken = "1.a", RefreshToken = "1.r", ExpiresAtUtc = DateTime.UtcNow.AddHours(1), RefreshIssuedUtc = DateTime.UtcNow };
        var client = new EtsyClient(new HttpClient(fake), "k", "s", tokens, _ => Task.CompletedTask, (_, _) => Task.CompletedTask);
        var settings = new AppSettings { EtsyShopId = 555, ApiSyncFrom = "2026-10-01" };

        await Assert.ThrowsAsync<HttpRequestException>(() => new EtsySync(client, _db, settings, TimeZoneInfo.Utc).SyncAsync());

        Assert.True(settings.ReceiptsModifiedSince > start + day);      // the next sync won't ask for order 1 again
        Assert.True(_db.LoadOrders().Single(o => o.OrderId == "1").IsCancelled);
    }

    [Fact]
    public async Task The_sign_in_wait_ignores_an_answer_that_is_not_for_this_sign_in()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var wait = LoopbackListener.WaitForCallbackAsync($"http://localhost:{port}/callback", CancellationToken.None, "right");
        using var http = new HttpClient();
        await http.GetStringAsync($"http://localhost:{port}/callback?code=x&state=wrong");
        Assert.False(wait.IsCompleted);
        await http.GetStringAsync($"http://localhost:{port}/callback?code=y&state=right");
        Assert.Contains("code=y", await wait.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // ---------- odd values ----------

    [Fact]
    public void A_very_long_number_in_an_option_is_no_number_rather_than_an_error()
    {
        Assert.Null(EtsyText.FirstInteger("Engraved 000000000000999999999999000000"));
        Assert.Equal(2, EtsyText.FirstInteger("2 Sets (A-F)"));
    }

    [Fact]
    public void A_listing_with_the_same_option_name_twice_does_not_stop_the_sync()
    {
        var l = System.Text.Json.JsonSerializer.Deserialize<EtsyListing>("""
            {"listing_id":7100000001,"title":"Lamp","state":"active","price":{"amount":1500,"divisor":100},
             "inventory":{"products":[{"property_values":[{"property_name":"Size","values":["S"]},{"property_name":"Size ","values":["M"]}],
               "offerings":[{"price":{"amount":1500,"divisor":100},"quantity":1,"is_enabled":true}]}]}}
            """, EtsyJson.Options)!;
        Assert.Single(EtsyMapper.ToListing(l).Offerings);
    }

    [Fact]
    public void Names_that_start_like_a_formula_come_back_from_the_cost_files_unchanged()
    {
        _db.SaveMaterials([new Material { Name = "-Clear resin", Unit = "g", Prices = [new(Day, 0.02m)] }]);
        CostsFile.Export(_db, _dir);
        foreach (var f in Directory.GetFiles(_dir, "*.csv", SearchOption.AllDirectories))
            Assert.True(new CsvImporter(_db, new AppSettings()).ImportFile(f).Ok);
        Assert.Equal("-Clear resin", MaterialName);
    }

    [Fact]
    public void Orders_in_another_currency_are_refused()
    {
        var file = Path.Combine(_dir, "orders.csv");
        File.WriteAllText(file, "Sale Date,Order ID,Number of Items,Currency,Order Value,Sales Tax,Card Processing Fees\n01/02/26,501,1,GBP,10.00,0,0.50\n");
        var r = Assert.Single(new CsvImporter(_db, new AppSettings()).ImportFiles([file]));
        Assert.False(r.Ok);
        Assert.Contains("GBP", r.Summary);
        Assert.Empty(_db.LoadOrders());
    }

    [Theory]
    [InlineData("", "1")]
    [InlineData("7001", "lots")]
    public void Sold_items_without_a_number_or_with_an_unreadable_quantity_are_refused_whole(string transaction, string quantity)
    {
        var file = Path.Combine(_dir, "items.csv");
        File.WriteAllText(file, "Sale Date,Item Name,Quantity,Price,Transaction ID,Listing ID,Order ID\n" +
                                $"01/02/26,Lamp,{quantity},10.00,{transaction},71,501\n");
        Assert.False(Assert.Single(new CsvImporter(_db, new AppSettings()).ImportFiles([file])).Ok);
        Assert.Empty(_db.LoadItems());
    }
}
