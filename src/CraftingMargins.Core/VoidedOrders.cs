// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 ADY Designs, LLC. Part of Crafting Margins; see LICENSE and NOTICE.md.
namespace CraftingMargins.Core;

/// <summary>What a cancelled or fully refunded order still costs.</summary>
/// <param name="Cancelled">Cancelled on Etsy (otherwise: refunded in full, but not cancelled).</param>
/// <param name="WentOut">The package was sent, as far as the data shows.</param>
/// <param name="ItemLost">The item is gone, so what it cost to make counts.</param>
/// <param name="PackagingUsed">The box and the rest were used, so packaging counts.</param>
public sealed record VoidedOrder(bool Cancelled, bool WentOut, bool ItemLost, bool PackagingUsed);

/// <summary>
/// Orders that earned nothing because the buyer got all their money back.  They aren't sales
/// (no order count, units, averages or prices come from them), but what was spent on them is
/// still a loss: the label, the packaging, and the item if it's gone.
/// </summary>
public static class VoidedOrders
{
    /// <summary>
    /// The voided orders by order number.  Etsy doesn't say what became of the item, so unless
    /// the user has (<see cref="Order.ItemOutcome"/>) it's worked out: a label that was paid for
    /// and not refunded means the package went out and the item is gone; no label means it never left.
    /// An order refunded without being cancelled also counts as sent when Etsy has a ship date for it.
    /// </summary>
    public static Dictionary<string, VoidedOrder> Find(ShopData data, IReadOnlyDictionary<string, (decimal Amount, bool Shared)>? labels = null)
    {
        var result = new Dictionary<string, VoidedOrder>();
        var refunded = FullyRefunded(data);
        var voided = data.Orders.Where(o => o.IsCancelled || (!o.IsOther && refunded.Contains(o.OrderId))).ToList();
        if (voided.Count == 0) return result;

        labels ??= OrderReport.AllocateLabels(data);
        foreach (var o in voided)
        {
            var wentOut = (labels.TryGetValue(o.OrderId, out var label) && label.Amount != 0) || o.ExtraShippingCost != 0
                || (!o.IsCancelled && o.DateShipped is not null);
            var lost = o.ItemOutcome switch { Order.ItemGone => true, Order.ItemKept => false, _ => wentOut };
            result[o.OrderId] = new VoidedOrder(o.IsCancelled, wentOut, lost, wentOut || lost);
        }
        return result;
    }

    /// <summary>Orders whose statement lines show the whole payment going back to the buyer.</summary>
    private static HashSet<string> FullyRefunded(ShopData data)
    {
        var result = new HashSet<string>();
        foreach (var g in data.Statement.Where(s => s.OrderId is not null).GroupBy(s => s.OrderId!))
        {
            decimal paid = 0, tax = 0, back = 0;
            foreach (var s in g)
                switch (data.Categorizer.Categorize(s))
                {
                    case Category.GrossSales: paid += s.Net; break;
                    case Category.SalesTax: tax += s.Net; break;
                    case Category.Refunds: back += s.Net; break;
                }
            // Tax is counted with it: Etsy may give it back in the refund or as its own line.
            if (paid > 0 && back < 0 && paid + tax + back <= 0) result.Add(g.Key);
        }
        return result;
    }

    /// <summary>The day each order's money went back (the first refund line on the statement).</summary>
    public static Dictionary<string, DateOnly> RefundDays(ShopData data) =>
        data.Statement.Where(s => s.OrderId is not null && data.Categorizer.Categorize(s) == Category.Refunds)
            .GroupBy(s => s.OrderId!).ToDictionary(g => g.Key, g => g.Min(s => s.Date));
}
