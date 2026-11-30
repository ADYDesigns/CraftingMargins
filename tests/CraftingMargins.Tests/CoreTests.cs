// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using CraftingMargins.Core;

namespace CraftingMargins.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData("-$2.75", -2.75)]
    [InlineData("$31.40", 31.40)]
    [InlineData("--", 0)]
    [InlineData("", 0)]
    [InlineData("$1,234.50", 1234.50)]
    [InlineData("18.60", 18.60)]
    [InlineData("-21.40", -21.40)]
    public void Parses_etsy_money(string text, double expected) =>
        Assert.Equal((decimal)expected, Money.Parse(text));

    [Fact]
    public void Rounds_halves_away_from_zero()
    {
        Assert.Equal(0.59m, Money.RoundFee(0.065m * 9.00m));
        Assert.Equal(-0.59m, Money.RoundFee(-0.585m));
    }

    [Fact]
    public void Cleans_html_entities() =>
        Assert.Equal("Custom \"Mind the Gap\" & I'm", EtsyText.Clean("Custom &quot;Mind the Gap&quot; &amp; I&#39;m "));
}

public class FeeTests
{
    [Fact]
    public void Fees_of_a_two_unit_ad_sale_add_up()
    {
        var f = FeeCalculator.Compute(new FeeRates(), itemTotal: 36.00m, shipping: 6.60m, salesTax: 3.40m, units: 2, adAttributed: true);
        Assert.Equal(2.34m, f.TransactionItem);
        Assert.Equal(0.43m, f.TransactionShipping);
        Assert.Equal(1.63m, f.Processing);
        Assert.Equal(6.39m, f.OffsiteAds);
        Assert.Equal(0.40m, f.Listing);
    }

    [Fact]
    public void Offsite_ads_fee_is_capped_at_100()
    {
        var f = FeeCalculator.Compute(new FeeRates(), 800m, 0m, 0m, 1, adAttributed: true);
        Assert.Equal(100.00m, f.OffsiteAds);
    }

    [Fact]
    public void Organic_order_has_no_ad_fee() =>
        Assert.Equal(0m, FeeCalculator.Compute(new FeeRates(), 16m, 7m, 1m, 1, adAttributed: false).OffsiteAds);

    [Fact]
    public void Pricing_estimates_follow_the_spec_formulas()
    {
        var r = new FeeRates();
        // P=25, S=7, M=3: organic = 25 - 0.095*32 - 0.45 - 3 = 18.51 ; worst = 25 - 0.245*32 - 0.45 - 3 = 13.71
        Assert.Equal(18.51m, PricingEstimate.Organic(r, 25m, 7m, 3m));
        Assert.Equal(13.71m, PricingEstimate.WorstCase(r, 25m, 7m, 3m));
        var min = PricingEstimate.MinPriceForTarget(r, 5m, 7m, 3m);
        Assert.Equal(5m, Math.Round(PricingEstimate.WorstCase(r, min, 7m, 3m), 10));
    }

    [Fact]
    public void Effective_dated_rates_pick_the_right_version()
    {
        var versions = new List<FeeRates>
        {
            new() { EffectiveFrom = new(2020, 1, 1), OffsiteAdsRate = 0.15m },
            new() { EffectiveFrom = new(2026, 7, 3), OffsiteAdsRate = 0.12m },
        };
        Assert.Equal(0.15m, Effective.At(versions, v => v.EffectiveFrom, new(2026, 7, 2)).OffsiteAdsRate);
        Assert.Equal(0.12m, Effective.At(versions, v => v.EffectiveFrom, new(2026, 7, 3)).OffsiteAdsRate);
    }
}

public class VariationTests
{
    [Fact]
    public void Splits_pairs_but_keeps_commas_inside_values()
    {
        var v = Variations.Parse("Size:Large (12&quot; x 9&quot;),Base Style:Wooden Base,Thickness:1/4&quot;, 1/2&quot;,Sets of Letters:2 Sets (A-F)");
        Assert.Equal(4, v.Count);
        Assert.Equal("Large (12\" x 9\")", v[0].Value);
        Assert.Equal("1/4\", 1/2\"", v[2].Value);
        Assert.Equal("2 Sets (A-F)", v[3].Value);
    }

    [Fact]
    public void Strips_personalization()
    {
        var s = Variations.Strip("Color:White,Personalization:Bob Zedname", ["Personalization"]);
        Assert.Equal("Color:White", s);
    }

    [Fact]
    public void Empty_variations() => Assert.Empty(Variations.Parse(""));

    [Fact]
    public void Flags_personalization_not_in_listings()
    {
        var items = new[]
        {
            new OrderItem { Variations = "Size:Large,Name on lid:Pat" },
            new OrderItem { Variations = "Size:Large,Name on lid:Sam" },
        };
        var listings = new[] { new Listing { Variations = [new("Size", ["Large", "Small"])] } };
        Assert.Equal(["Name on lid"], Variations.SuspectFreeText(items, listings, []));
        Assert.Empty(Variations.SuspectFreeText(items, listings, ["Name on lid"]));
    }

    [Fact]
    public void Label_matched_by_amount_when_several_ship_same_day()
    {
        var d = new DateOnly(2026, 10, 5);
        var data = new ShopData
        {
            Statement =
            [
                new StatementLine { Date = d, Type = "Shipping", Title = "USPS shipping label", LabelId = "1", Net = -5.00m },
                new StatementLine { Date = d, Type = "Shipping", Title = "USPS shipping label", LabelId = "2", Net = -6.01m },
            ],
            Orders = [new Order { OrderId = "1", DateShipped = d, Shipping = 6.01m }, new Order { OrderId = "2", DateShipped = d, Shipping = 5.00m }],
        };
        var a = OrderReport.AllocateLabels(data);
        Assert.Equal((-6.01m, false), a["1"]);
        Assert.Equal((-5.00m, false), a["2"]);
    }
}

public class CategoryTests
{
    private readonly Categorizer _c = new();

    [Theory]
    [InlineData("Sale", "Payment for Order #1001", Category.GrossSales)]
    [InlineData("Tax", "Sales tax paid by buyer", Category.SalesTax)]
    [InlineData("Tax", "Refund to buyer for sales tax", Category.SalesTax)]
    [InlineData("Buyer Fee", "Colorado Retail Delivery Fee (paid by buyer)", Category.SalesTax)]
    [InlineData("Refund", "Refund for Order #1001", Category.Refunds)]
    [InlineData("Fee", "Transaction fee: Shipping", Category.TransactionFees)]
    [InlineData("Fee", "Transaction fee: Widget Holder - Blue", Category.TransactionFees)]
    [InlineData("Fee", "Credit for transaction fee on shipping", Category.TransactionFees)]
    [InlineData("Fee", "Processing fee", Category.ProcessingFees)]
    [InlineData("Fee", "Credit for processing fee", Category.ProcessingFees)]
    [InlineData("Fee", "Listing fee", Category.ListingFees)]
    [InlineData("Fee", "Credit for listing fee", Category.ListingFees)]
    [InlineData("Marketing", "Fee for sale made through Offsite Ads", Category.OffsiteAds)]
    [InlineData("Shipping", "USPS shipping label", Category.ShippingLabels)]
    [InlineData("Shipping", "Adjustment for USPS shipping label", Category.ShippingLabels)]
    [InlineData("Shipping", "Credit for USPS shipping label adjustment", Category.ShippingLabels)]
    [InlineData("Deposit", "$100.00 sent to your bank account", Category.Excluded)]
    [InlineData("Payment", "Card Payment", Category.Excluded)]
    public void Known_lines(string type, string title, string expected) =>
        Assert.Equal(expected, _c.Categorize(type, title));

    [Fact]
    public void Unknown_line_is_never_guessed() =>
        Assert.Equal(Category.Unknown, _c.Categorize("Fee", "Regulatory operating fee"));

    [Fact]
    public void User_rule_wins()
    {
        var c = new Categorizer([new CategoryRule("Fee", "Regulatory operating fee", Category.TransactionFees)]);
        Assert.Equal(Category.TransactionFees, c.Categorize("Fee", "Regulatory operating fee"));
    }

    [Fact]
    public void Ids_come_from_info_or_title()
    {
        var sale = new StatementLine { Type = "Sale", Title = "Payment for Order #3456", Info = "" };
        StatementIds.Fill(sale);
        Assert.Equal("3456", sale.OrderId);
        var label = new StatementLine { Type = "Shipping", Title = "USPS shipping label", Info = "Label #777" };
        StatementIds.Fill(label);
        Assert.Equal("777", label.LabelId);
        Assert.Null(label.OrderId);
    }
}

public class MappingTests
{
    // Made-up shop: a sign with a size, a mount and sets of letters.
    private static CostModel SignShop(bool failed = false, decimal hourRate = 0) => new()
    {
        Materials =
        [
            new Material { Id = 1, Name = "PLA", Prices = [new(new(2000, 1, 1), 0.018m)] },
            new Material { Id = 2, Name = "Magnets, set of 4", Unit = Units.Each, Prices = [new(new(2000, 1, 1), 0.75m)] },   // bought by the piece: a component
        ],
        Parts =
        [
            new Part { Id = 1, Name = "Large board", Versions = [PartVersion.Of(new(2000, 1, 1), 1, 130m, 240m)] },
            new Part { Id = 2, Name = "Large letter set", Versions = [PartVersion.Of(new(2000, 1, 1), 1, 20m, 60m)] },
            new Part { Id = 3, Name = "Large stand", Versions = [PartVersion.Of(new(2000, 1, 1), 1, 40m, 90m)] },
            new Part { Id = 4, Name = "Magnets x4", Versions = [PartVersion.Of(new(2000, 1, 1), 2, 1m)] },
        ],
        Rules =
        [
            new MappingRule { Id = 1, ListingId = "L1", Name = "Board", Conditions = new() { ["Size"] = "Large" }, Parts = [new(1, 1)] },
            new MappingRule { Id = 2, ListingId = "L1", Name = "Letters", Conditions = new() { ["Size"] = "Large" }, Parts = [new(2, 1, "Sets of Letters")] },
            new MappingRule { Id = 3, ListingId = "L1", Name = "Stand", Conditions = new() { ["Size"] = "Large", ["Base Style"] = "Wooden Base" }, Parts = [new(3, 1)] },
            new MappingRule { Id = 4, ListingId = "L1", Name = "Magnets", Conditions = new() { ["Base Style"] = "Rubber Feet" }, Parts = [new(4, 1)] },
            new MappingRule { Id = 5, ListingId = "L2", Name = "Simple product", FixedCost = 2.50m },
        ],
        Aliases = [new VariationAlias { ListingId = "L1", VariationName = "Size", OldValue = "Standard", NewValue = "Large" }],
        CostSettings = [new CostSettings { WastePercent = failed ? 0.10m : 0m, MachineHourRate = hourRate }],
    };

    private static readonly DateOnly Day = new(2026, 10, 1);

    [Fact]
    public void Wooden_base_with_two_letter_sets()
    {
        var c = SignShop().CostOf("L1", "Size:Large,Base Style:Wooden Base,Sets of Letters:2 Sets (A-F)", 1, Day);
        Assert.True(c.Mapped);
        Assert.Equal((130m + 2 * 20m + 40m) * 0.018m, c.Material);
        Assert.Equal(0m, c.Components);
    }

    [Fact]
    public void Magnets_add_hardware_not_stand()
    {
        var c = SignShop().CostOf("L1", "Size:Large,Base Style:Rubber Feet,Sets of Letters:1 Set", 2, Day);
        Assert.Equal(2 * (130m + 20m) * 0.018m, c.Material);
        Assert.Equal(2 * 0.75m, c.Components);
    }

    [Fact]
    public void Retired_value_alias_maps_to_current()
    {
        var model = SignShop();
        var c = model.CostOf("L1", "Size:Standard,Base Style:Wall,Sets of Letters:1 Set", 1, Day);
        Assert.True(c.Mapped);
        Assert.Equal((130m + 20m) * 0.018m, c.Material);
        Assert.True(model.IsRetired("L1", "Size", "Standard"));
    }

    [Fact]
    public void Unmapped_line_is_never_defaulted()
    {
        var c = SignShop().CostOf("L1", "Size:Small", 1, Day);
        Assert.False(c.Mapped);
        Assert.Equal(0m, c.Total);
        Assert.False(SignShop().CostOf("L9", "", 1, Day).Mapped);
    }

    [Fact]
    public void Simple_product_uses_fixed_cost_per_unit() =>
        Assert.Equal(7.50m, SignShop().CostOf("L2", "Color:Red", 3, Day).Total);

    [Fact]
    public void Failed_print_and_print_hour_rate()
    {
        var c = SignShop(failed: true, hourRate: 0.30m).CostOf("L1", "Size:Large,Base Style:Wall,Sets of Letters:1 Set", 1, Day);
        var material = (130m + 20m) * 0.018m;
        Assert.Equal(material * 0.10m, c.Waste);
        Assert.Equal((240m + 60m) / 60m, c.MakingHours);
        Assert.Equal((240m + 60m) / 60m * 0.30m, c.MachineCost);
    }

    [Fact]
    public void Weights_current_vs_at_sale_date()
    {
        var model = SignShop();
        model.Parts[0].Versions.Add(PartVersion.Of(new(2026, 11, 1), 1, 200m, 240m));
        var current = model.CostOf("L1", "Size:Large,Base Style:Wall,Sets of Letters:1 Set", 1, Day);
        Assert.Equal((200m + 20m) * 0.018m, current.Material);

        var dated = new CostModel
        {
            Materials = model.Materials, Parts = model.Parts, Rules = model.Rules, Aliases = model.Aliases,
            CostSettings = model.CostSettings, UseWeightsAtSaleDate = true,
        }.CostOf("L1", "Size:Large,Base Style:Wall,Sets of Letters:1 Set", 1, Day);
        Assert.Equal((130m + 20m) * 0.018m, dated.Material);
    }
}

public class PnLTests
{
    // One made-up month: an ad-attributed order, a label, a deposit.
    private static ShopData Month(params StatementLine[] extra)
    {
        var d = new DateOnly(2026, 10, 5);
        StatementLine L(string type, string title, string info, decimal amount, decimal fees)
        {
            var l = new StatementLine { Date = d, Type = type, Title = title, Info = info, Amount = amount, FeesAndTaxes = fees, Net = amount + fees };
            StatementIds.Fill(l);
            return l;
        }
        var lines = new List<StatementLine>
        {
            L("Sale", "Payment for Order #500", "", 46.00m, 0),
            L("Tax", "Sales tax paid by buyer", "Order #500", 0, -3.40m),
            L("Fee", "Transaction fee: Sign", "Order #500", 0, -2.34m),
            L("Fee", "Transaction fee: Shipping", "Order #500", 0, -0.43m),
            L("Fee", "Processing fee", "Order #500", 0, -1.63m),
            L("Marketing", "Fee for sale made through Offsite Ads", "Order #500", 0, -6.39m),
            L("Fee", "Listing fee", "Listing #9", 0, -0.20m),
            L("Fee", "Listing fee", "Listing #9", 0, -0.20m),
            L("Shipping", "USPS shipping label", "Label #1", 0, -6.60m),
            L("Deposit", "$20.00 sent to your bank account", "", -20m, 0),
        };
        lines.AddRange(extra);
        return new ShopData
        {
            Statement = lines,
            Orders = [new Order { OrderId = "500", SaleDate = d, DateShipped = d, Shipping = 6.60m, SalesTax = 3.40m, CardProcessingFees = 1.63m }],
            Items = [new OrderItem { TransactionId = "t1", OrderId = "500", ListingId = "L2", SaleDate = d, Quantity = 2, Price = 18m }],
            Costs = new CostModel { Rules = [new MappingRule { ListingId = "L2", FixedCost = 3m }] },
        };
    }

    [Fact]
    public void Self_test_passes_and_profit_adds_up()
    {
        var m = Assert.Single(PnLBuilder.Build(Month()));
        Assert.True(m.SelfTestPassed, string.Join("\n", m.Issues));
        Assert.Equal(42.60m, m.NetSales);
        Assert.Equal(-11.19m, m.EtsyFees);
        Assert.Equal(-6m, m.OtherCosts);
        Assert.Equal(42.60m - 11.19m - 6.60m - 6m, m.NetProfit);
        // Statement total (excluding the deposit) = Net Profit − material cost.
        Assert.Equal(m.StatementNet, m.NetProfit - m.OtherCosts);
    }

    [Fact]
    public void Shipping_insurance_counts_with_its_label_and_the_month_still_adds_up()
    {
        var d = new DateOnly(2026, 10, 5);
        var insurance = new StatementLine { Date = d, Type = "Shipping", Title = "Shipsurance Package Insurance", Info = "Label #1", FeesAndTaxes = -2.15m, Net = -2.15m };
        StatementIds.Fill(insurance);
        var data = Month(insurance);
        var m = Assert.Single(PnLBuilder.Build(data));
        Assert.True(m.SelfTestPassed, string.Join("\n", m.Issues));
        Assert.Equal(-6.60m - 2.15m, m.Shipping);
        Assert.Equal(-8.75m, OrderReport.Build(data).Single().Label);     // on the same order as its label
    }

    [Fact]
    public void An_unshipped_order_without_a_card_fee_from_etsy_yet_is_not_flagged()
    {
        var data = Month();
        data.Orders[0].DateShipped = null;
        data.Orders[0].CardProcessingFees = 0;
        Assert.Empty(Assert.Single(PnLBuilder.Build(data)).Issues);
        data.Orders[0].DateShipped = new DateOnly(2026, 10, 7);              // once shipped, a missing fee is worth a look
        Assert.Contains(Assert.Single(PnLBuilder.Build(data)).Issues, i => i.Message.Contains("processing fee"));
    }

    [Fact]
    public void Unknown_line_fails_the_self_test()
    {
        var odd = new StatementLine { Date = new(2026, 10, 9), Type = "Fee", Title = "Mystery fee", Info = "", FeesAndTaxes = -1m, Net = -1m };
        var m = Assert.Single(PnLBuilder.Build(Month(odd)));
        Assert.False(m.SelfTestPassed);
        Assert.Contains(m.Issues, i => i.Message.Contains("Mystery fee"));
    }

    [Fact]
    public void Cancelled_order_missing_from_export_is_not_flagged()
    {
        var d = new DateOnly(2026, 10, 7);
        StatementLine L(string type, string title, string info, decimal net)
        {
            var l = new StatementLine { Date = d, Type = type, Title = title, Info = info, Amount = net, Net = net };
            StatementIds.Fill(l);
            return l;
        }
        var data = Month(
            L("Sale", "Payment for Order #900", "", 21.40m),
            L("Refund", "Refund for Order #900", "", -21.40m));
        Assert.DoesNotContain(Assert.Single(PnLBuilder.Build(data)).Issues, i => i.Message.Contains("#900"));

        var notCancelled = Month(L("Sale", "Payment for Order #901", "", 10m));
        Assert.Contains(Assert.Single(PnLBuilder.Build(notCancelled)).Issues, i => i.Message.Contains("#901"));
    }

    [Fact]
    public void Order_profit_uses_statement_values_and_matches_label()
    {
        var p = Assert.Single(OrderReport.Build(Month()));
        Assert.True(p.AdAttributed);
        Assert.Equal(-6.60m, p.Label);
        Assert.False(p.LabelShared);
        Assert.Equal(-0.40m, p.ListingFees);
        Assert.Equal(46.00m - 3.40m - 2.34m - 0.43m - 1.63m - 6.39m - 0.40m - 6.60m - 6m, p.Profit);
    }

    [Fact]
    public void Labels_shared_evenly_when_two_orders_ship_the_same_day()
    {
        var d = new DateOnly(2026, 10, 5);
        var data = new ShopData
        {
            Statement =
            [
                new StatementLine { Date = d, Type = "Shipping", Title = "USPS shipping label", LabelId = "1", Net = -5.00m },
                new StatementLine { Date = d, Type = "Shipping", Title = "USPS shipping label", LabelId = "2", Net = -6.01m },
            ],
            Orders = [new Order { OrderId = "1", DateShipped = d }, new Order { OrderId = "2", DateShipped = d }],
        };
        var a = OrderReport.AllocateLabels(data);
        Assert.Equal(-11.01m, a["1"].Amount + a["2"].Amount);
        Assert.True(a["1"].Shared);
    }
}
