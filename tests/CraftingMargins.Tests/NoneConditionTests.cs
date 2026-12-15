// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
using CraftingMargins.Core;

namespace CraftingMargins.Tests;

/// <summary>
/// A listing that gained an option later: its old sales have no "Box Size" at all.  A rule for
/// those old sales used to have to be "(any)", which also matched every new sale, so a new
/// two-box sale was costed as three boxes.  "(none)" matches only sales without the option.
/// </summary>
public class NoneConditionTests
{
    private static readonly DateOnly Day = new(2026, 6, 1);

    // Fixed costs stand in for one box ($2) per unit, so the result counts the boxes.
    private static CostModel Rules(string oldSalesCondition) => new()
    {
        Rules =
        [
            new MappingRule { ListingId = "7100099", Name = "Old sales", FixedCost = 2m, Conditions = new() { ["Box Size"] = oldSalesCondition } },
            new MappingRule { ListingId = "7100099", Name = "One box", FixedCost = 2m, Conditions = new() { ["Box Size"] = "One box" } },
            new MappingRule { ListingId = "7100099", Name = "Two boxes", FixedCost = 4m, Conditions = new() { ["Box Size"] = "Two boxes" } },
        ],
    };

    [Theory]
    [InlineData("", 2)]                        // a sale from before the option: one box
    [InlineData("Box Size:One box", 2)]
    [InlineData("Box Size:Two boxes", 4)]      // two boxes, not three
    [InlineData("Box Size:", 2)]               // the option there but left empty counts as not chosen
    public void None_matches_only_the_sales_without_that_option(string variations, decimal cost)
    {
        var line = Rules(MappingRule.None).CostOf("7100099", variations, 1, Day);
        Assert.True(line.Mapped);
        Assert.Equal(cost, line.Fixed);
    }

    [Fact]
    public void Any_still_matches_every_sale()
    {
        // The old way: the old-sales rule adds a box to every new sale too.
        Assert.Equal(6m, Rules(MappingRule.Any).CostOf("7100099", "Box Size:Two boxes", 1, Day).Fixed);
        Assert.Equal(2m, Rules(MappingRule.Any).CostOf("7100099", "", 1, Day).Fixed);
    }

    [Fact]
    public void None_is_written_and_read_back_in_the_cost_files()
    {
        var text = Variations.Format([new("Box Size", MappingRule.None), new("Color", "Oak")]);
        Assert.Equal("Box Size:(none),Color:Oak", text);
        var back = Variations.Parse(text).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(MappingRule.None, back["Box Size"]);
        var rule = new MappingRule { Conditions = new(back, StringComparer.OrdinalIgnoreCase) };
        Assert.True(rule.Matches([new("Color", "Oak")]));
        Assert.False(rule.Matches([new("Color", "Oak"), new("Box Size", "Two boxes")]));
    }
}
