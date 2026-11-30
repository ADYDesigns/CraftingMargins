// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using CraftingMargins.Core;
using CraftingMargins.Data;

namespace CraftingMargins.Tests;

/// <summary>CSV import and storage, using made-up files in a temp folder.</summary>
public sealed class DataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "CraftingMarginsTests", Guid.NewGuid().ToString("N"));
    private readonly FolderAppPaths _paths;
    private readonly Database _db;
    private readonly CsvImporter _importer;

    public DataTests()
    {
        Directory.CreateDirectory(_dir);
        _paths = new FolderAppPaths(_dir);
        _db = new Database(Path.Combine(_dir, "test.db"));
        _importer = new CsvImporter(_db, new AppSettings());
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string WriteCsv(string name, string content)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllText(p, content);
        return p;
    }

    private const string StatementHeader = "Date,Type,Title,Info,Currency,Amount,\"Fees & Taxes\",Net,\"Tax Details\"\n";

    [Fact]
    public void Statement_import_replaces_the_month()
    {
        var first = WriteCsv("etsy_statement_2026_10.csv", StatementHeader +
            "\"October 5, 2026\",Sale,\"Payment for Order #500\",,USD,$46.00,--,$46.00,--\n" +
            "\"October 5, 2026\",Fee,\"Processing fee\",\"Order #500\",USD,--,-$1.63,-$1.63,--\n");
        Assert.Equal(CsvKind.Statement, _importer.ImportFile(first).Kind);
        Assert.Equal(2, _db.LoadStatement().Count);

        // Re-downloaded later with one more line: must replace, not append.
        var grown = WriteCsv("statement copy.csv", StatementHeader +
            "\"October 5, 2026\",Sale,\"Payment for Order #500\",,USD,$46.00,--,$46.00,--\n" +
            "\"October 5, 2026\",Fee,\"Processing fee\",\"Order #500\",USD,--,-$1.63,-$1.63,--\n" +
            "\"October 9, 2026\",Fee,\"Listing fee\",\"Listing #9\",USD,--,-$0.20,-$0.20,--\n");
        _importer.ImportFile(grown);
        var lines = _db.LoadStatement();
        Assert.Equal(3, lines.Count);
        Assert.Equal("500", lines[0].OrderId);
        Assert.Equal(46.00m, lines[0].Net);
    }

    [Fact]
    public void Order_files_import_without_buyer_details()
    {
        var orders = WriteCsv("EtsySoldOrders2026.csv",
            "\"Sale Date\",\"Order ID\",\"Buyer User ID\",\"Full Name\",\"First Name\",\"Last Name\",\"Number of Items\",\"Payment Method\",\"Date Shipped\",\"Street 1\",\"Street 2\",\"Ship City\",\"Ship State\",\"Ship Zipcode\",\"Ship Country\",Currency,\"Order Value\",\"Coupon Code\",\"Coupon Details\",\"Discount Amount\",\"Shipping Discount\",Shipping,\"Sales Tax\",\"Order Total\",Status,\"Card Processing Fees\",\"Order Net\",\"Adjusted Order Total\",\"Adjusted Card Processing Fees\",\"Adjusted Net Order Amount\",Buyer,\"Order Type\",\"Payment Type\",\"InPerson Discount\",\"InPerson Location\",SKU\n" +
            "10/05/26,500,99999,Zed Testbuyer,Zed,Testbuyer,2,Card,10/06/2026,\"1 Fake Street\",,Faketown,CO,80000,United States,USD,36.00,,,0,0,6.60,3.40,46.00,Completed,1.63,44.37,,,,zedbuyer,online,online_cc,,,\n");
        var items = WriteCsv("EtsySoldOrderItems2026.csv",
            "\"Sale Date\",\"Item Name\",Buyer,Quantity,Price,\"Coupon Code\",\"Coupon Details\",\"Discount Amount\",\"Shipping Discount\",\"Order Shipping\",\"Order Sales Tax\",\"Item Total\",Currency,\"Transaction ID\",\"Listing ID\",\"Date Paid\",\"Date Shipped\",\"Ship Name\",\"Ship Address1\",\"Ship Address2\",\"Ship City\",\"Ship State\",\"Ship Zipcode\",\"Ship Country\",\"Order ID\",Variations,\"Order Type\",\"Listings Type\",\"Payment Type\",\"InPerson Discount\",\"InPerson Location\",\"VAT Paid by Buyer\",SKU\n" +
            "10/05/26,\"Sign &quot;Custom&quot;\",zedbuyer,2,18.00,,,0.00,0.00,6.60,0,36,USD,7001,L1,10/05/26,10/06/2026,\"Zed Testbuyer\",\"1 Fake Street\",,Faketown,CO,80000,\"United States\",500,\"Size:Large,Personalization:Zed's Garage\",online,listing,online_cc,,,,\n");

        var results = _importer.ImportFiles([orders, items]);
        Assert.All(results, r => Assert.True(r.Ok, r.Summary));

        var o = Assert.Single(_db.LoadOrders());
        Assert.Equal(new DateOnly(2026, 10, 5), o.SaleDate);
        Assert.Equal(new DateOnly(2026, 10, 6), o.DateShipped);
        Assert.Equal(1.63m, o.CardProcessingFees);
        var i = Assert.Single(_db.LoadItems());
        Assert.Equal("Sign \"Custom\"", i.ItemName);
        Assert.Equal("Size:Large", i.Variations);

        // Nothing about the buyer may be in the database file.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var bytes = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(_db.FilePath));
        foreach (var secret in new[] { "Zed", "Testbuyer", "Fake Street", "Faketown", "zedbuyer", "99999", "80000" })
            Assert.DoesNotContain(secret, bytes);
    }

    private void ImportItems(params (string Id, string Variations)[] rows) =>
        Assert.True(_importer.ImportFile(WriteCsv("EtsySoldOrderItems2026.csv",
            "\"Sale Date\",\"Item Name\",Quantity,Price,\"Order ID\",\"Transaction ID\",\"Listing ID\",Variations\n" +
            string.Concat(rows.Select(r => $"10/05/26,Lamp,1,16.00,{r.Id},{r.Id}1,900,\"{r.Variations}\"\n")))).Ok);

    [Fact]
    public void An_option_renamed_since_the_order_stays_an_option_of_its_own()
    {
        // The listing calls it "Shade color" now; past orders say "Color".
        _db.ReplaceApiListings([new Listing { ListingId = "900", Title = "Lamp", State = "active", Variations = [new("Base", ["Oak"]), new("Shade color", ["Blue"])],
            Offerings = [new(new() { ["Base"] = "Oak", ["Shade color"] = "Blue" }, 16m, 3, true)] }]);
        ImportItems(("1", "Base:Oak (round),Color:Blue"), ("2", "Base:Oak (round),Color:Red"));
        Assert.All(_db.LoadItems(), i => Assert.Contains(Variations.Parse(i.Variations), p => p is { Key: "Base", Value: "Oak (round)" }));

        // Text a buyer typed that only looks like an option is still part of the value.
        ImportItems(("3", "Base:Oak, time: 5pm"));
        Assert.Equal("Oak, time: 5pm", Assert.Single(Variations.Parse(_db.LoadItems().Single(i => i.OrderId == "3").Variations)).Value);
    }

    [Fact]
    public void A_renamed_option_seen_once_is_known_from_the_sale_the_sync_stored()
    {
        _db.ReplaceApiListings([new Listing { ListingId = "900", Title = "Lamp", State = "active", Variations = [new("Base", ["Oak"]), new("Shade color", ["Blue"])],
            Offerings = [new(new() { ["Base"] = "Oak", ["Shade color"] = "Blue" }, 16m, 3, true)] }]);
        _db.UpsertItems([new OrderItem { TransactionId = "11", OrderId = "1", ListingId = "900", SaleDate = new(2026, 10, 5), ItemName = "Lamp", Quantity = 1, Price = 16m, Variations = "Base:Oak,Color:Blue" }]);
        ImportItems(("1", "Base:Oak,Color:Blue"));
        Assert.Equal("Base:Oak,Color:Blue", Assert.Single(_db.LoadItems()).Variations);
    }

    [Fact]
    public void Manual_extra_shipping_survives_reimport()
    {
        _db.UpsertOrders([new Order { OrderId = "1", SaleDate = new(2026, 1, 1) }]);
        _db.SetExtraShippingCost("1", 4.50m);
        _db.UpsertOrders([new Order { OrderId = "1", SaleDate = new(2026, 1, 1), Status = "Completed" }]);
        Assert.Equal(4.50m, Assert.Single(_db.LoadOrders()).ExtraShippingCost);
    }

    [Fact]
    public void Unrecognized_file_is_rejected()
    {
        var r = _importer.ImportFile(WriteCsv("random.csv", "a,b,c\n1,2,3\n"));
        Assert.False(r.Ok);
        Assert.Equal(CsvKind.Unknown, r.Kind);
    }

    [Fact]
    public void Cost_model_round_trips()
    {
        _db.SaveMaterials([new Material { Name = "PLA", Unit = "oz", Prices = [new(new(2026, 1, 1), 0.018m)] }]);
        var mat = Assert.Single(_db.LoadMaterials());
        Assert.Equal("oz", mat.Unit);                 // the unit is stored with the material
        _db.SaveParts([new Part { Name = "Board", Versions = [new(new(2026, 1, 1), [new PartLine(mat.Id, 130m)], 240m, 12m)] }]);
        var part = Assert.Single(_db.LoadParts());
        _db.SaveRules([new MappingRule { ListingId = "L1", Name = "r", Conditions = new() { ["Size"] = "Large" }, Parts = [new(part.Id, 2, "Sets")], FixedCost = 1.25m }]);
        var rule = Assert.Single(_db.LoadRules());
        Assert.Equal("Large", rule.Conditions["size"]);
        Assert.Equal(1.25m, rule.FixedCost);
        Assert.Equal(new PartLine(mat.Id, 130m), Assert.Single(part.Versions[0].Lines));
        Assert.Equal((240m, 12m), (part.Versions[0].MachineMinutes, part.Versions[0].OwnMinutes));
        _db.SaveFeeRates([new FeeRates { OffsiteAdsRate = 0.12m }]);
        Assert.Equal(0.12m, Assert.Single(_db.LoadFeeRates()).OffsiteAdsRate);
    }

    [Fact]
    public void Backups_keep_exactly_n()
    {
        _db.UpsertOrders([new Order { OrderId = "1", SaleDate = new(2026, 1, 1) }]);
        for (int n = 0; n < 5; n++)
            Backups.MakeBackup(_db, ((IAppPaths)_paths).BackupFolder, keep: 3, now: new DateTime(2026, 11, 1, 10, 0, n));
        Assert.Equal(3, Backups.List(((IAppPaths)_paths).BackupFolder).Count);
        Assert.EndsWith("100004.db", Backups.List(((IAppPaths)_paths).BackupFolder)[0]);
    }
}
