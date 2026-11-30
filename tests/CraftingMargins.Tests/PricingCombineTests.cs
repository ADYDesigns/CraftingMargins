// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using CraftingMargins.Core;

namespace CraftingMargins.Tests;

/// <summary>The pricing check shows combinations that earn exactly the same as one row.</summary>
public class PricingCombineTests
{
    private static PriceRow Row(string size, string color, decimal price = 13m, decimal cost = 1.20m, decimal worst = 4.40m) => new()
    {
        ListingId = "100", Title = "Desk caddy", Options = Variations.Format([new("Size", size), new("Color", color)]),
        ListPrice = price, Price = price, Shipping = 6.2m, Label = 6.2m, Cost = cost, Organic = worst + 2, WorstCase = worst, MinPrice = 12m,
        BelowFloor = worst < 5, PriceSource = "Etsy",
    };

    [Fact]
    public void Colors_at_one_price_and_cost_become_one_row()
    {
        var rows = PricingCheck.Combine([Row("2 slots", "White"), Row("2 slots", "Silver"), Row("2 slots", "Black"),
                                         Row("4 slots", "White", 18m, 1.20m, 9.10m), Row("4 slots", "Silver", 18m, 1.20m, 9.10m), Row("4 slots", "Black", 18m, 1.20m, 9.10m)]);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Size: 2 slots; Color: White, Silver or Black", rows[0].OptionsText);
        Assert.Equal((3, 4.40m), (rows[0].Combinations, rows[0].WorstCase));
        Assert.Equal("Size: 4 slots; Color: White, Silver or Black", rows[1].OptionsText);
    }

    [Fact]
    public void A_combination_that_earns_differently_keeps_its_own_row()
    {
        var rows = PricingCheck.Combine([Row("2 slots", "White"), Row("2 slots", "Silver"), Row("2 slots", "Gold", 18m, 1.20m, 7.10m)]);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Size: 2 slots; Color: White or Silver", rows[0].OptionsText);
        Assert.Equal(("Size: 2 slots, Color: Gold", 1), (rows[1].OptionsText, rows[1].Combinations));
    }

    [Fact]
    public void A_row_only_ever_stands_for_combinations_that_exist()
    {
        // Same result everywhere, but Black only comes in Small: never shown as "Small or Large; White or Black".
        var rows = PricingCheck.Combine([Row("Small", "White"), Row("Small", "Black"), Row("Large", "White")]);
        Assert.Equal(3, rows.Sum(r => r.Combinations));
        Assert.Equal(2, rows.Count);
        foreach (var r in rows.Where(r => r.Grouped is not null))
            Assert.True(r.OptionsText.Count(c => c == ',') + r.OptionsText.Split(" or ").Length - 1 <= 1, r.OptionsText);   // only one option lists several values
    }

    [Fact]
    public void A_part_for_an_uncosted_option_gets_a_rule_for_just_that_option()
    {
        var row = new PriceRow { ListingId = "300", Title = "Spice Rack Shelf - Stackable Modular Kitchen Storage", Options = "Size:3 x 5 (15 jars)", Price = 45m, Problem = "No rule matches these variations" };
        Assert.True(row.HasNoRule);
        var (part, rules) = PricingCheck.NewPartForOption(row, ["Spice Rack Shelf – 4 x 4"], 3);
        var rule = Assert.Single(rules);
        Assert.Equal("Spice Rack Shelf – 3 x 5 (15 jars)", part.Name);
        Assert.Equal(new DateOnly(2000, 1, 1), part.Versions.Single().EffectiveFrom);   // covers every past sale
        Assert.Equal(("300", "3 x 5 (15 jars)", 3), (rule.ListingId, rule.Name, rule.SortOrder));
        Assert.Equal("3 x 5 (15 jars)", Assert.Single(rule.Conditions, c => c.Key == "Size").Value);
        // The name is never one a part already has.
        Assert.Equal("Spice Rack Shelf – 3 x 5 (15 jars) (2)", PricingCheck.NewPartForOption(row, [part.Name], 4).Part.Name);
    }

    [Fact]
    public void A_grouped_row_gets_a_rule_that_leaves_out_the_merged_option()
    {
        var noRule = PricingCheck.Combine([
            new PriceRow { ListingId = "100", Title = "Desk caddy", Options = Variations.Format([new("Size", "6 slots"), new("Color", "White")]), Price = 19m, Problem = "No rule matches these variations" },
            new PriceRow { ListingId = "100", Title = "Desk caddy", Options = Variations.Format([new("Size", "6 slots"), new("Color", "Black")]), Price = 19m, Problem = "No rule matches these variations" }]);
        var row = Assert.Single(noRule);
        var rule = Assert.Single(PricingCheck.NewPartForOption(row, [], 0).Rules);
        Assert.Equal(["Size"], rule.Conditions.Keys);                      // every color
        Assert.Equal("6 slots", rule.Name);
    }

    [Fact]
    public void A_grouped_row_with_only_some_colors_gets_a_rule_for_each_and_never_touches_the_others()
    {
        // Gold costs more, has its own row and its own rule; White and Black have no rule yet.
        var costs = new CostModel { Rules = [new MappingRule { ListingId = "100", FixedCost = 4m, Conditions = new() { ["Size"] = "6 slots", ["Color"] = "Gold" } }] };
        PriceRow Bare(string color) => new() { ListingId = "100", Title = "Desk caddy", Options = Variations.Format([new("Size", "6 slots"), new("Color", color)]), Price = 19m, Problem = "No rule matches these variations" };
        var rows = PricingCheck.Combine([Bare("White"), Bare("Black"), Row("6 slots", "Gold", 25m, 4m, 9m)]);
        var row = Assert.Single(rows, r => r.HasNoRule);
        var (part, rules) = PricingCheck.NewPartForOption(row, [], 0);
        Assert.Equal("Desk caddy – 6 slots, White or Black", part.Name);
        Assert.Equal(["6 slots, White", "6 slots, Black"], rules.Select(r => r.Name));
        part.Id = 1; part.Versions = [PartVersion.Of(new DateOnly(2000, 1, 1), 1, 10m)];
        foreach (var r in rules) r.Parts.Add(new RulePart(1, 1));
        costs.Rules.AddRange(rules); costs.Parts.Add(part);
        costs.Materials.Add(new Material { Id = 1, Name = "PLA", Prices = [new(new DateOnly(2000, 1, 1), 0.1m)] });
        decimal Cost(string color) => costs.CostOf("100", Variations.Format([new("Size", "6 slots"), new("Color", color)]), 1, new DateOnly(2026, 11, 1)).Total;
        Assert.Equal((1m, 1m, 4m), (Cost("White"), Cost("Black"), Cost("Gold")));       // Gold isn't costed twice
    }

    // ---- Ignore profit goal

    private static (ShopData Data, List<Listing> Listings) Shop(List<IgnoredGoal> ignored, params (string Pack, string Color, decimal Price)[] offers) =>
        (new ShopData { Costs = new CostModel { Rules = [new MappingRule { ListingId = "500", FixedCost = 8m }], IgnoredGoals = ignored } },
         [new Listing { ListingId = "500", Title = "Pen cup", State = "active", Offerings = [.. offers.Select(o => new ListingOffering(new() { ["Pack"] = o.Pack, ["Color"] = o.Color }, o.Price, 5, true))] }]);

    private static List<PriceRow> Check(List<IgnoredGoal> ignored, params (string Pack, string Color, decimal Price)[] offers)
    {
        var (data, listings) = Shop(ignored, offers);
        return PricingCheck.Build(data, listings, [], new PricingOptions { Floor = 5m, Today = new DateOnly(2026, 11, 29) });
    }

    private static string Show(IEnumerable<PriceRow> rows) => string.Join(" / ", rows.Where(r => r.GoalIgnored).Select(r => r.OptionsText).Order());

    [Fact]
    public void Ignoring_the_goal_changes_only_the_warning()
    {
        var before = Assert.Single(Check([], ("Small", "White", 9m), ("Small", "Blue", 9m)));
        Assert.True(before.BelowFloor);
        var list = IgnoredGoals.Set([], before, true, [before]);
        var after = Assert.Single(Check(list, ("Small", "White", 9m), ("Small", "Blue", 9m)));
        Assert.Equal((false, true, false, false), (after.BelowFloor, after.GoalIgnored, after.Ok, after.NeedsAttention));
        Assert.Equal("Profit goal ignored", after.Status);
        Assert.Equal((before.Cost, before.WorstCase, before.Organic, before.MinPrice), (after.Cost, after.WorstCase, after.Organic, after.MinPrice));
        Assert.NotNull(Suggestions.BelowGoal([before], 5m));
        Assert.Null(Suggestions.BelowGoal([after], 5m));
        // Off again.
        Assert.True(Assert.Single(Check(IgnoredGoals.Set(list, after, false, [after]), ("Small", "White", 9m), ("Small", "Blue", 9m))).BelowFloor);
    }

    [Fact]
    public void A_color_added_later_is_covered_but_another_pack_is_not()
    {
        var rows = Check([], ("Small", "White", 9m), ("Small", "Blue", 9m), ("Large", "White", 10m), ("Large", "Blue", 10m));
        var list = IgnoredGoals.Set([], rows.Single(r => r.OptionsText.Contains("Small")), true, rows);
        var later = Check(list, ("Small", "White", 9m), ("Small", "Blue", 9m), ("Small", "Green", 9m), ("Large", "White", 10m), ("Large", "Blue", 10m), ("Large", "Green", 10m));
        Assert.Equal("Pack: Small; Color: White, Blue or Green", Show(later));
    }

    [Fact]
    public void A_color_with_its_own_row_is_not_ignored_along_with_the_others()
    {
        (string, string, decimal)[] offers = [("Small", "White", 9m), ("Small", "Blue", 9m), ("Small", "Gold", 10m)];
        var rows = Check([], offers);
        var list = IgnoredGoals.Set([], rows.Single(r => r.Combinations == 2), true, rows);
        var after = Check(list, offers);
        Assert.Equal("Pack: Small; Color: White or Blue", Show(after));
        Assert.True(after.Single(r => r.OptionsText.Contains("Gold")).BelowFloor);
    }

    [Fact]
    public void Checking_one_again_leaves_the_others_ignored()
    {
        // Ignored as one row; then Blue's price changes, so there are two rows.
        var one = Check([], ("Small", "White", 9m), ("Small", "Blue", 9m));
        var list = IgnoredGoals.Set([], one[0], true, one);
        (string, string, decimal)[] split = [("Small", "White", 9m), ("Small", "Blue", 10m)];
        var two = Check(list, split);
        Assert.Equal(2, two.Count(r => r.GoalIgnored));
        var after = Check(IgnoredGoals.Set(list, two.Single(r => r.OptionsText.Contains("Blue")), false, two), split);
        Assert.Equal("Pack: Small, Color: White", Show(after));
    }

    [Fact]
    public void A_renamed_option_is_checked_again()
    {
        var rows = Check([], ("Small", "White", 9m));
        var list = IgnoredGoals.Set([], rows[0], true, rows);
        Assert.True(Assert.Single(Check(list, ("Tiny", "White", 9m))).BelowFloor);
    }

    [Fact]
    public void Ignored_goals_are_stored_and_follow_a_listing_to_its_real_number()
    {
        var dir = Path.Combine(Path.GetTempPath(), "CraftingMarginsTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var db = new CraftingMargins.Data.Database(Path.Combine(dir, "test.db"));
            Assert.Empty(db.LoadIgnoredGoals());
            var standIn = ListingKey.ForTitle("Pen cup");
            db.SaveIgnoredGoals([new(standIn, [new("Pack", ["Small"])])]);
            db.ReplaceApiListings([new Listing { ListingId = "500", Title = "Pen cup", State = "active" }]);
            var goal = Assert.Single(db.LoadShopData(new CraftingMargins.Data.AppSettings(), []).Costs.IgnoredGoals);
            Assert.Equal("500", goal.ListingId);
            Assert.True(goal.Covers("500", [new("Pack", "Small"), new("Color", "White")]));
            Assert.False(goal.Covers("500", [new("Pack", "Large")]));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Only_an_option_with_no_rule_at_all_can_have_a_part_made()
    {
        Assert.False(Row("2 slots", "White").HasNoRule);                                                   // costed, just below the goal
        Assert.False(new PriceRow { Problem = "\"PLA\" (used by part \"Cup\") has no price" }.HasNoRule);  // a rule with a problem
        Assert.True(new PriceRow { Problem = "No rules for this listing" }.HasNoRule);
    }

    [Fact]
    public void A_listing_without_options_is_left_alone()
    {
        var single = new PriceRow { ListingId = "200", Title = "Shelf", Price = 20m, Cost = 2.10m, WorstCase = 9.50m };
        var row = Assert.Single(PricingCheck.Combine([single]));
        Assert.Equal(("(no options)", 1), (row.OptionsText, row.Combinations));
    }
}
