// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
namespace CraftingMargins.Core;

/// <summary>One option name and the values of it that are covered.</summary>
public sealed record IgnoredOption(string Name, List<string> Values);

/// <summary>
/// Options of a listing the user said not to check against the profit goal (sold at a loss on
/// purpose, say).  An option name that isn't listed here = any value of it.  Only the goal is
/// ignored: costs, profit, reports and taxes count as always.
/// </summary>
public sealed record IgnoredGoal(string ListingId, List<IgnoredOption> Options)
{
    public bool Covers(string listingId, IReadOnlyList<KeyValuePair<string, string>> variations) =>
        listingId == ListingId && Options.All(o => variations.Any(v =>
            string.Equals(v.Key, o.Name, StringComparison.OrdinalIgnoreCase) && o.Values.Contains(v.Value.Trim(), StringComparer.OrdinalIgnoreCase)));
}

public static class IgnoredGoals
{
    /// <summary>
    /// What a pricing row stands for, as an entry.  An option whose every value is in the row is
    /// left out, so a color added later is covered too; otherwise only the listed values are.
    /// </summary>
    public static IgnoredGoal For(PriceRow row) =>
        new(row.ListingId, [.. row.OptionValues.Where(o => !o.Every).Select(o => new IgnoredOption(o.Name, [.. o.Values]))]);

    /// <summary>Turns "ignore profit goal" on or off for one row, leaving every other row as it is.</summary>
    public static List<IgnoredGoal> Set(IReadOnlyList<IgnoredGoal> current, PriceRow row, bool ignore, IEnumerable<PriceRow> allRows)
    {
        if (ignore) return [.. current, For(row)];
        // An entry that covers this row may cover others too (they were one row when it was made):
        // take it out, and put back an entry of their own for the others.
        var mine = row.AllCombinations();
        var removed = current.Where(g => mine.Any(m => g.Covers(row.ListingId, m))).ToList();
        var others = allRows.Where(r => !ReferenceEquals(r, row) && r.GoalIgnored && r.ListingId == row.ListingId &&
                                        r.AllCombinations().Any(m => removed.Any(g => g.Covers(r.ListingId, m))));
        return [.. current.Except(removed), .. others.Select(For)];
    }
}