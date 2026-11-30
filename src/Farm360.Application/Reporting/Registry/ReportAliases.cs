using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Farm360.Application.Reporting.Services;

namespace Farm360.Application.Reporting.Registry;

/// <summary>
/// A retired report code and the report that replaced it. Saved run history, bookmarks and links
/// from older pages keep working: the old code opens the new report with the parameters that make
/// it show what the old one did.
/// </summary>
/// <param name="Parameters">Set on the new report unless the caller already supplied them.</param>
/// <param name="Translate">Turns the old report's own parameters into the new report's (e.g. year + month → period).</param>
public sealed record ReportAlias(
    string OldKey,
    string NewKey,
    IReadOnlyDictionary<string, string> Parameters,
    Func<IReadOnlyDictionary<string, string?>, IDictionary<string, string?>, bool>? Translate = null);

/// <summary>Every retired report code. One place, so the server and the catalogue agree.</summary>
public static class ReportAliases
{
    public const string AnimalReport = "livestock.animal-report";
    public const string SellOrKeep = "livestock.sell-or-keep";
    public const string FeedingRecord = "feeding.feeding-record";
    public const string ProfitLoss = "finance.profit-loss";
    public const string CashBook = "finance.cash-book";
    public const string StockUsage = "inventory.stock-usage";
    public const string SalesProfit = "finance.sales-profit";
    public const string BatchReport = "livestock.batch-report";

    private static readonly Dictionary<string, string> None = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<ReportAlias> All { get; } =
    [
        // One animal, everything about it.
        new("livestock.animal-summary", AnimalReport, None),
        new("finance.animal-cost-ledger", AnimalReport, P(("view", "type"))),
        new("finance.animal-daily-cost", AnimalReport, P(("view", "timeline"))),
        new("livestock.animal-health", AnimalReport, None),
        new("finance.animal-life-history", AnimalReport, None),

        // The herd's money view.
        new("livestock.herd-summary", SellOrKeep, P(("sortBy", "profit"))),
        new("livestock.herd-performance", SellOrKeep, P(("sortBy", "cost-per-kg"))),
        new("finance.animal-daily-cost-all", SellOrKeep, P(("sortBy", "cost-per-kg"))),
        new("feeding.animal-consumption", SellOrKeep, P(("sortBy", "cost-per-kg"))),

        // What was fed.
        new("feeding.animal-feeding", FeedingRecord, None),
        new("feeding.daily-workflow", FeedingRecord, None),

        // Profit and loss, for the period or month by month.
        new("finance.income-statement", ProfitLoss, P(("monthly", "false")), FromToDates),
        new("finance.monthly-pnl", ProfitLoss, P(("monthly", "true")), YearMonth),

        // Money in and out, one account or all.
        new("finance.income-expense", CashBook, None),
        new("finance.money-account-cash-book", CashBook, None),

        // Stock taken out.
        new("inventory.daily-consumption", StockUsage, None),
        new("inventory.item-consumption", StockUsage, None),

        // What was sold and what it made.
        new("finance.sales-register", SalesProfit, None),
        new("finance.sold-animals-profit", SalesProfit, None),

        // Per batch: money and growth.
        new("finance.batch-pnl", BatchReport, None),
        new("livestock.batch-performance", BatchReport, None),
    ];

    private static readonly Dictionary<string, ReportAlias> ByOldKey =
        All.ToDictionary(a => a.OldKey, StringComparer.OrdinalIgnoreCase);

    public static ReportAlias? Find(string? key) =>
        key is not null && ByOldKey.TryGetValue(key, out var alias) ? alias : null;

    /// <summary>
    /// The request as the current report understands it: an old code becomes the new one, its
    /// parameters are translated, and the alias's own parameters fill whatever was not supplied.
    /// A current code passes through untouched.
    /// </summary>
    public static ReportRequest Rewrite(ReportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var alias = Find(request.Key);
        if (alias is null)
        {
            return request;
        }

        var supplied = request.Parameters ?? new Dictionary<string, string?>();
        var parameters = new Dictionary<string, string?>(supplied, StringComparer.OrdinalIgnoreCase);
        alias.Translate?.Invoke(supplied, parameters);
        foreach (var (name, value) in alias.Parameters)
        {
            if (!parameters.TryGetValue(name, out var existing) || string.IsNullOrWhiteSpace(existing))
            {
                parameters[name] = value;
            }
        }

        return request with { Key = alias.NewKey, Parameters = parameters };
    }

    private static Dictionary<string, string> P(params (string Name, string Value)[] values) =>
        values.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>The old statement's from/to dates → one period.</summary>
    private static bool FromToDates(IReadOnlyDictionary<string, string?> old, IDictionary<string, string?> target)
    {
        if (Value(old, "period") is not null)
        {
            return false;
        }

        var from = Value(old, "fromDate");
        var to = Value(old, "toDate");
        if (from is not null && to is not null && !string.Equals(to, "today", StringComparison.OrdinalIgnoreCase))
        {
            target["period"] = $"{from}..{to}";
            return true;
        }

        return false;
    }

    /// <summary>The old monthly statement's year + month → that calendar month as the period.</summary>
    private static bool YearMonth(IReadOnlyDictionary<string, string?> old, IDictionary<string, string?> target)
    {
        if (Value(old, "period") is not null)
        {
            return false;
        }

        if (int.TryParse(Value(old, "year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            && int.TryParse(Value(old, "month"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var month)
            && year is >= 2000 and <= 2100 && month is >= 1 and <= 12)
        {
            var first = new DateOnly(year, month, 1);
            target["period"] = string.Create(CultureInfo.InvariantCulture, $"{first:yyyy-MM-dd}..{first.AddMonths(1).AddDays(-1):yyyy-MM-dd}");
            return true;
        }

        target["period"] = "current-month";
        return true;
    }

    private static string? Value(IReadOnlyDictionary<string, string?> values, string name) =>
        values.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } v ? v : null;
}
