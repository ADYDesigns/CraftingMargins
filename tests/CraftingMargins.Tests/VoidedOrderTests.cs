// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using System.Net;
using CraftingMargins.Core;
using CraftingMargins.Data;
using CraftingMargins.Data.Etsy;
using Microsoft.Data.Sqlite;

namespace CraftingMargins.Tests;

/// <summary>Cancelled and fully refunded orders: not sales, but what was spent on them is a loss.</summary>
public sealed class VoidedOrderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cm-void-" + Guid.NewGuid().ToString("N"));
    private string DbFile => Path.Combine(_dir, "shop.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static readonly DateOnly Sold = new(2026, 11, 9), Refunded = new(2026, 11, 15), Last = new(2026, 11, 30);

    private static StatementLine Line(DateOnly d, string type, string title, string info, decimal net)
    {
        var l = new StatementLine { Date = d, Type = type, Title = title, Info = info, Amount = net, Net = net };
        StatementIds.Fill(l);
        return l;
    }

    private static StatementLine Label(string id, decimal net, DateOnly? day = null, string title = "USPS shipping label") =>
        Line(day ?? Sold, "Shipping", title, $"Label #{id}", net);

    private static IEnumerable<StatementLine> Sale(string id, decimal paid, decimal fee) =>
        [Line(Sold, "Sale", $"Payment for Order #{id}", "", paid), Line(Sold, "Fee", "Transaction fee: Lamp", $"Order #{id}", -fee)];

    private static IEnumerable<StatementLine> Refund(string id, decimal paid, decimal fee) =>
        [Line(Refunded, "Refund", $"Refund for Order #{id}", "", -paid), Line(Refunded, "Fee", "Credit for transaction fee", $"Order #{id}", fee)];

    private static Order Ord(string id, decimal shipping, string status = "Completed", DateOnly? shipped = null, string outcome = "") =>
        new() { OrderId = id, SaleDate = Sold, DateShipped = shipped, Shipping = shipping, Status = status, ItemOutcome = outcome, OrderTotal = 20m };

    private static OrderItem Item(string order) =>
        new() { TransactionId = "t" + order, OrderId = order, ListingId = "7", ItemName = "Lamp", SaleDate = Sold, Quantity = 1, Price = 12m };

    /// <summary>
    /// Orders A and B ship on the day they sold; C sold that day too, was sent, then cancelled and
    /// refunded.  Making a lamp costs $4 and packaging is $1 an order.
    /// </summary>
    private static ShopData Shop(Order c, IEnumerable<StatementLine>? labels = null, bool refund = true) => new()
    {
        Orders = [Ord("901", 5m, shipped: Sold), Ord("902", 6m, shipped: Sold), c],
        Items = [Item("901"), Item("902"), Item("903")],
        Statement =
        [
            .. Sale("901", 20m, 1m), .. Sale("902", 20m, 1m), .. Sale("903", 20m, 1m), .. refund ? Refund("903", 20m, 1m) : [],
            .. labels ?? [Label("1", -5m), Label("2", -6m), Label("3", -8m)],
            Line(Last, "Marketing", "Etsy Ads", "", 0m),
        ],
        FeeRates = [new FeeRates { ListingFee = 0m }],
        Costs = new CostModel
        {
            Rules = [new MappingRule { Id = 1, ListingId = "7", Name = "Lamp", FixedCost = 4m }],
            CostSettings = [new CostSettings { PackagingPerOrder = 1m }],
        },
    };

    private static OrderProfit C(ShopData d) => OrderReport.Build(d).Single(o => o.OrderId == "903");

    [Fact]
    public void A_cancelled_order_that_went_out_loses_its_label_packaging_and_making_cost()
    {
        var data = Shop(Ord("903", 8m, "Canceled"));
        var c = C(data);
        Assert.True(c is { IsVoided: true, Voided: { Cancelled: true, WentOut: true, ItemLost: true }, LabelShared: false });
        Assert.Equal((0m, 0m, -8m, -4m, -1m), (c.Gross + c.Refunds, c.EtsyFees, c.Label, c.Costs, c.Packaging));
        Assert.Equal(-13m, c.Profit);
        Assert.StartsWith("Cancelled: ", c.ItemsText);
        Assert.Contains("the item is gone", c.Status);
    }

    [Fact]
    public void Its_label_no_longer_lands_on_the_other_orders_sent_that_day()
    {
        foreach (var charged in new[] { 8m, 0m, 7.5m })   // the exact price, not known, or not the same
        {
            var labels = OrderReport.AllocateLabelsDetailed(Shop(Ord("903", charged, "Canceled")));
            Assert.Equal((-5m, false), labels.ByOrder["901"]);
            Assert.Equal((-6m, false), labels.ByOrder["902"]);
            Assert.Equal(-8m, labels.ByOrder["903"].Amount);
            Assert.Equal(charged != 8m, labels.ByOrder["903"].Shared);     // a guess is said to be one
            Assert.Empty(labels.Unmatched);
        }
    }

    [Fact]
    public void The_month_counts_the_loss_but_not_the_sale()
    {
        var m = Assert.Single(PnLBuilder.Build(Shop(Ord("903", 8m, "Canceled"))));
        Assert.True(m.SelfTestPassed);
        Assert.Empty(m.Issues);
        Assert.Equal((2, 2), (m.Orders, m.Units));
        Assert.Equal((-19m, -12m, -3m), (m.ShippingLabels, m.FixedCosts, m.Packaging));
        // The month's profit is what its orders add up to, the cancelled one's loss included.
        Assert.Equal(m.NetProfit, OrderReport.Build(Shop(Ord("903", 8m, "Canceled"))).Sum(o => o.Profit));
    }

    [Fact]
    public void No_label_or_a_refunded_label_means_it_never_went_out()
    {
        StatementLine[][] cases =
        [
            [Label("1", -5m), Label("2", -6m)],
            [Label("1", -5m), Label("2", -6m), Label("3", -8m), Label("3", 8m, Refunded, "Credit for USPS shipping label")],
        ];
        foreach (var labels in cases)
        {
            var data = Shop(Ord("903", 8m, "Canceled", shipped: Sold), labels);
            var c = C(data);
            Assert.False(c.Voided!.WentOut || c.Voided.ItemLost);
            Assert.Equal(0m, c.Profit);
            Assert.Contains("no label was paid for", c.Status);
            Assert.Equal((-8m, -2m), (PnLBuilder.Build(data)[0].FixedCosts, PnLBuilder.Build(data)[0].Packaging));
            Assert.Equal(-5m, OrderReport.AllocateLabels(data)["901"].Amount);    // it took nobody else's label
        }
    }

    [Fact]
    public void What_the_user_says_about_the_item_wins()
    {
        var back = Shop(Ord("903", 8m, "Canceled", outcome: Order.ItemKept));
        Assert.Equal((-8m, 0m, -1m), (C(back).Label, C(back).Costs, C(back).Packaging));     // sent and returned: the box is still used up
        Assert.Contains("you have the item", C(back).Status);
        Assert.Equal(-8m, PnLBuilder.Build(back)[0].FixedCosts);

        var gone = Shop(Ord("903", 8m, "Canceled", outcome: Order.ItemGone), [Label("1", -5m), Label("2", -6m)]);
        Assert.Equal((0m, -4m, -1m), (C(gone).Label, C(gone).Costs, C(gone).Packaging));
    }

    [Fact]
    public void A_full_refund_without_cancelling_is_treated_the_same_and_a_partial_one_is_still_a_sale()
    {
        // Sent, by its ship date, though its label was bought somewhere Etsy doesn't show.
        var full = C(Shop(Ord("903", 0m, shipped: Sold), [Label("1", -5m), Label("2", -6m)]));
        Assert.True(full.Voided is { Cancelled: false, ItemLost: true });
        Assert.Equal(-5m, full.Profit);
        Assert.StartsWith("Fully refunded", full.Status);

        var partial = Shop(Ord("903", 8m, shipped: Sold), refund: false);
        partial.Statement.Add(Line(Refunded, "Refund", "Refund for Order #903", "", -5m));
        Assert.Null(C(partial).Voided);
        Assert.Equal(3, PnLBuilder.Build(partial)[0].Orders);
    }

    [Fact]
    public void Sales_reports_and_prices_leave_it_out()
    {
        var data = Shop(Ord("903", 8m, "Canceled"));
        var orders = OrderReport.Build(data);
        var all = new Period(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var product = Assert.Single(ProductReport.Build(data, orders, all));
        Assert.Equal((2, 2), (product.Orders, product.Units));
        Assert.Equal(2, AdReport.Build(data, orders, all)[^1].Orders);
        var shipping = ShippingReport.Build(data, all)[^1];
        Assert.Equal((2, 11m, -19m), (shipping.Orders, shipping.Charged, shipping.Labels));   // the shipping it was charged went back
        Assert.DoesNotContain(ShippingReport.LostOnShipping(orders, all), o => o.OrderId == "903");
        Assert.Equal(5.5m, PricingCheck.TypicalShipping(data, orders)["7"].Shipping);
    }

    [Fact]
    public void Until_its_money_is_on_a_statement_nothing_is_counted()
    {
        var c = Shop(Ord("903", 8m, "Canceled"), [Label("1", -5m), Label("2", -6m)]);
        c.Statement.RemoveAll(s => s.OrderId == "903");
        Assert.Null(C(c).ProfitIfKnown);
        Assert.Equal("Cancelled, not on statement yet", C(c).Status);
    }

    [Fact]
    public void A_sale_outside_Etsy_with_cancelled_as_its_note_is_still_a_sale() =>
        Assert.False(new Order { Source = Order.OtherSource, Status = "Cancelled" }.IsCancelled);

    // ---------- updating from the first published layout ----------

    /// <summary>Turns a database back into the layout versions up to 0.9.9 wrote.</summary>
    private void MakeSchema1()
    {
        using (var c = new Database(DbFile).Open())
            Database.Exec(c, null, "ALTER TABLE Orders DROP COLUMN ItemOutcome; DELETE FROM DatedSettings WHERE Kind='fetch-cancelled'; PRAGMA user_version = 1;");
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void Data_from_the_first_release_is_brought_up_to_date_without_losing_anything()
    {
        var old = new Database(DbFile);
        Assert.False(old.CancelledOrdersPending);              // a new shop has nothing to catch up on
        old.UpsertOrders([Ord("901", 5m)]);
        old.SetExtraShippingCost("901", 2.5m);
        old.UpsertItems([Item("901")]);
        old.SaveRules([new MappingRule { ListingId = "7", Name = "Lamp", FixedCost = 4m }]);
        old.SaveCostSettings([new CostSettings { PackagingPerOrder = 1m }]);
        old.ReplaceStatementMonths(["2026-11"], Sale("901", 20m, 1m));
        MakeSchema1();

        var db = new Database(DbFile);
        Assert.Equal(2, Database.StoredSchemaVersion(DbFile));
        var o = Assert.Single(db.LoadOrders());
        Assert.Equal((2.5m, ""), (o.ExtraShippingCost, o.ItemOutcome));
        Assert.Single(db.LoadItems());
        Assert.Equal(4m, Assert.Single(db.LoadRules()).FixedCost);
        Assert.Equal(1m, Assert.Single(db.LoadCostSettings()).PackagingPerOrder);
        Assert.Equal(2, db.LoadStatement().Count);
        Assert.True(db.CancelledOrdersPending);

        // Opening it again changes nothing, and a later import keeps what the user said.
        db.SetItemOutcome("901", Order.ItemKept);
        db.CancelledOrdersPending = false;
        db = new Database(DbFile);
        db.UpsertOrders([Ord("901", 5m)]);
        Assert.Equal(Order.ItemKept, db.LoadOrders()[0].ItemOutcome);
        Assert.False(db.CancelledOrdersPending);
    }

    [Fact]
    public void A_backup_is_made_before_the_update_and_can_be_restored_after_it()
    {
        new Database(DbFile).UpsertOrders([Ord("901", 5m)]);
        var backups = Path.Combine(_dir, "Backups");
        Assert.Null(Backups.MakeBackupBeforeUpdate(DbFile, backups));          // already up to date
        Assert.Null(Backups.MakeBackupBeforeUpdate(Path.Combine(_dir, "none.db"), backups));
        MakeSchema1();

        var file = Backups.MakeBackupBeforeUpdate(DbFile, backups);
        Assert.Equal(1, Database.StoredSchemaVersion(file!));                   // as it was
        Assert.Equal(1, Database.StoredSchemaVersion(DbFile));                  // and nothing changed by making it

        var db = new Database(DbFile);
        db.DeleteOrders(["901"]);
        db.CancelledOrdersPending = false;
        Backups.Restore(db, backups, file!, keep: 5);
        Assert.Equal(2, Database.StoredSchemaVersion(DbFile));
        Assert.Single(db.LoadOrders());
        Assert.True(db.CancelledOrdersPending);                                 // the old backup needs catching up too
    }

    // ---------- sync ----------

    private const long Day = 86400;
    private static readonly long Start = new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static string Receipt(int id, long updated, string status, bool paid = true, bool blank = false) => $$"""
        {"receipt_id":{{id}},"status":"{{status}}","is_paid":{{(paid ? "true" : "false")}},"created_timestamp":{{Start}},"updated_timestamp":{{updated}},
         "grandtotal":{"amount":{{(blank ? 0 : 2000)}},"divisor":100},"total_shipping_cost":{"amount":{{(blank ? 0 : 800)}},"divisor":100},
         "transactions":[{{(blank ? "" : $$"""{"transaction_id":{{id}}0,"receipt_id":{{id}},"listing_id":7,"title":"Lamp","quantity":1,"price":{"amount":1200,"divisor":100} }""")}}]}
        """;

    private static FakeEtsy Etsy(Func<string, string[]> receipts, params int[] paid) => new((req, _) =>
    {
        var path = req.RequestUri!.AbsolutePath;
        if (path.EndsWith("/receipts"))
        {
            var list = receipts(req.RequestUri.Query);
            return FakeEtsy.Json($"{{\"count\":{list.Length},\"results\":[{string.Join(",", list)}]}}");
        }
        if (path.EndsWith("/payments"))
            return paid.Any(p => path.EndsWith($"/{p}/payments"))
                ? FakeEtsy.Json("""{"count":1,"results":[{"payment_id":1,"amount_fees":{"amount":90,"divisor":100}}]}""")
                : FakeEtsy.Json("{}", HttpStatusCode.NotFound);
        return FakeEtsy.Json("""{"count":0,"results":[]}""");
    });

    private static Task<SyncResult> Sync(FakeEtsy fake, Database db, AppSettings settings)
    {
        var tokens = new EtsyTokens { AccessToken = "1.a", RefreshToken = "1.r", ExpiresAtUtc = DateTime.UtcNow.AddHours(1), RefreshIssuedUtc = DateTime.UtcNow };
        var client = new EtsyClient(new HttpClient(fake), "k", "s", tokens, _ => Task.CompletedTask, (_, _) => Task.CompletedTask);
        return new EtsySync(client, db, settings, TimeZoneInfo.Utc).SyncAsync();
    }

    [Fact]
    public async Task Sync_keeps_a_cancelled_order_and_what_was_sold_even_if_Etsy_blanks_it()
    {
        var db = new Database(DbFile);
        db.UpsertOrders([Ord("903", 8m, shipped: Sold)]);
        db.UpsertItems([Item("903")]);
        db.SetItemOutcome("903", Order.ItemKept);
        var settings = new AppSettings { EtsyShopId = 555, ApiSyncFrom = "2026-11-01" };
        var fake = Etsy(_ => [Receipt(903, Start + Day, "canceled", paid: false, blank: true)]);

        Assert.Equal(1, (await Sync(fake, db, settings)).Cancelled);
        var o = Assert.Single(db.LoadOrders());
        Assert.True(o.IsCancelled);
        Assert.Equal((8m, Sold, 20m, Order.ItemKept), (o.Shipping, o.DateShipped, o.OrderTotal, o.ItemOutcome));
        Assert.Single(db.LoadItems());

        Assert.Equal(0, (await Sync(fake, db, settings)).Cancelled);           // it's only news once
        Assert.Single(db.LoadItems());
    }

    [Fact]
    public async Task An_order_cancelled_before_it_was_paid_for_is_not_kept()
    {
        var db = new Database(DbFile);
        var fake = Etsy(_ => [Receipt(904, Start, "canceled", paid: false), Receipt(905, Start, "canceled", paid: false)], paid: 905);
        await Sync(fake, db, new AppSettings { EtsyShopId = 555, ApiSyncFrom = "2026-11-01" });
        Assert.Equal("905", Assert.Single(db.LoadOrders()).OrderId);           // this one has a payment, so money did come in
    }

    [Fact]
    public async Task The_first_sync_after_updating_brings_back_orders_the_old_version_deleted()
    {
        new Database(DbFile).UpsertOrders([Ord("901", 5m)]);
        MakeSchema1();
        var db = new Database(DbFile);
        var settings = new AppSettings { EtsyShopId = 555, ApiSyncFrom = "2026-11-20", ReceiptsModifiedSince = Start + 30 * Day };
        // Nothing new; asked for everything since the oldest order, Etsy still has the cancelled one.
        var fake = Etsy(q => q.Contains("min_created") ? [Receipt(901, Start, "paid"), Receipt(903, Start + Day, "canceled")] : [], paid: 903);

        await Sync(fake, db, settings);
        Assert.Equal(["901", "903"], db.LoadOrders().Select(o => o.OrderId).Order());
        Assert.Single(db.LoadItems());
        Assert.False(db.CancelledOrdersPending);
        Assert.Equal(Start + 30 * Day, settings.ReceiptsModifiedSince);
        Assert.Contains(fake.Calls, c => c.Request.RequestUri!.Query.Contains($"min_created={new DateTimeOffset(2026, 11, 9, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()}"));
        Assert.DoesNotContain(fake.Calls, c => c.Request.RequestUri!.AbsolutePath.EndsWith("/901/payments"));   // the rest aren't fetched again

        fake.Calls.Clear();
        await Sync(fake, db, settings);
        Assert.DoesNotContain(fake.Calls, c => c.Request.RequestUri!.AbsolutePath.EndsWith("/receipts") && c.Request.RequestUri.Query.Contains("min_created"));
    }
}
