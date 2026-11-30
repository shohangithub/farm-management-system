using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Farm360.Application.Finance.Queries;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Contracts.Finance;

namespace Farm360.Application.Reporting.Definitions.Finance;

/// <summary>
/// One statement line. Income is positive and costs negative, so each section sub-totals to its
/// effect on profit. <paramref name="Months"/> holds the month-by-month amounts when that option is on.
/// </summary>
public sealed record ProfitLossReportRow(
    string Section,
    string Code,
    string Account,
    decimal AmountBdt,
    decimal? PriorAmountBdt,
    IReadOnlyList<decimal>? Months = null);

/// <summary>
/// Profit &amp; Loss — money earned minus the cost of the animals sold and of running the farm, for a
/// period, with the same period last year; or, with "Show month by month", a column for every month
/// and a total. Replaces the Profit &amp; Loss Statement and the Monthly Profit or Loss reports (their
/// old codes open this one).
/// </summary>
/// <remarks>
/// Every figure comes from <see cref="GetIncomeStatementQuery"/> — the finance pages' own statement —
/// so nothing here can disagree with them. The month columns are the same query run for each month;
/// the ledger is additive by date, so the months add up to the total column, which is the whole
/// period's statement.
/// </remarks>
public sealed class ProfitLossReportDefinition : ReportDefinition<ProfitLossReportRow>
{
    private const int MaxMonths = 24;

    private static readonly string[] MonthsBn =
        ["জানু", "ফেব্রু", "মার্চ", "এপ্রিল", "মে", "জুন", "জুলাই", "আগস্ট", "সেপ্টে", "অক্টো", "নভে", "ডিসে"];

    public override string Key => "finance.profit-loss";

    public override LocalizedText Title => new("Profit & Loss", "লাভ-ক্ষতির হিসাব");

    public override LocalizedText Question => new("Did we make a profit?", "এই সময়ে লাভ হল কত?");

    public override LocalizedText WhenToUse => new(
        "At the end of a month or the year, to see what the farm earned, what it spent and what is left.",
        "মাস বা বছর শেষে — খামার কত আয় করল, কত খরচ হল আর কত থাকল দেখতে।");

    public override LocalizedText Description => new(
        "Money earned, minus the cost of the animals sold and of running the farm, for a period — compared with the same period last year, or month by month with a total.",
        "নির্দিষ্ট সময়ে আয় থেকে বিক্রিত পশুর খরচ ও খামার চালানোর খরচ বাদ দিয়ে লাভ — গত বছরের একই সময়ের সাথে তুলনাসহ, অথবা মাসভিত্তিক কলাম ও মোটসহ।");

    public override ReportCategory Category => ReportCategory.Finance;

    public override int Order => 10;

    public override PageSetup Page => PageSetup.A4PortraitSigned;

    protected override PageSetup PageFor(ReportContext context) =>
        Monthly(context) ? PageSetup.A4LandscapeSigned : Page;

    public override LocalizedText? EmptyMessage => new(
        "No income or costs were recorded in this period. Try \"This financial year\", or record sales and expenses first.",
        "এই সময়ে কোনো আয় বা খরচ লেখা নেই। \"চলতি অর্থবছর\" বেছে দেখুন, অথবা আগে বিক্রয় ও খরচ লিখুন।");

    public override IReadOnlyList<ReportParameter> Parameters =>
    [
        ReportParameter.Farm(required: true),
        ReportParameter.DateRange("period", @default: "fiscal-year-to-date"),
        ReportParameter.Bool("monthly", new LocalizedText("Show month by month", "মাসভিত্তিক দেখান")),
    ];

    public override IReadOnlyList<ReportColumn<ProfitLossReportRow>> Columns =>
    [
        ReportColumn<ProfitLossReportRow>.Text("account", new LocalizedText("Item", "বিবরণ"), r => r.Account, width: 4f),
        ReportColumn<ProfitLossReportRow>.Money("amount", new LocalizedText("This period (BDT)", "এই সময়ে (টাকা)"), r => r.AmountBdt, decimals: 2, widthMm: 32f, aggregate: ReportAggregate.Sum),
        ReportColumn<ProfitLossReportRow>.Money("prior", new LocalizedText("Same period last year (BDT)", "গত বছর একই সময়ে (টাকা)"), r => r.PriorAmountBdt, decimals: 2, widthMm: 32f, aggregate: ReportAggregate.Sum).More(),
        ReportColumn<ProfitLossReportRow>.Text("code", new LocalizedText("Account code", "হিসাব কোড"), r => r.Code, width: 16f, relative: false).More(),
    ];

    /// <summary>Month by month: the item, one column per month, then the total for the period.</summary>
    protected override IReadOnlyList<ReportColumn<ProfitLossReportRow>> ColumnsFor(ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!Monthly(context))
        {
            return Columns;
        }

        var months = MonthWindows(context.Range("period"));
        var columns = new List<ReportColumn<ProfitLossReportRow>>
        {
            ReportColumn<ProfitLossReportRow>.Text("account", new LocalizedText("Item", "বিবরণ"), r => r.Account, width: 3f),
        };
        for (var i = 0; i < months.Count; i++)
        {
            var index = i;
            var m = months[i].From;
            columns.Add(ReportColumn<ProfitLossReportRow>.Money(
                "m" + m.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                new LocalizedText(m.ToString("MMM yy", CultureInfo.InvariantCulture), $"{MonthsBn[m.Month - 1]} {m.ToString("yy", CultureInfo.InvariantCulture)}"),
                r => r.Months is { } values && index < values.Count ? values[index] : 0m,
                decimals: 0, widthMm: 17f, aggregate: ReportAggregate.Sum));
        }

        columns.Add(ReportColumn<ProfitLossReportRow>.Money("amount", new LocalizedText("Total (BDT)", "মোট (টাকা)"), r => r.AmountBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum));
        columns.Add(ReportColumn<ProfitLossReportRow>.Text("code", new LocalizedText("Account code", "হিসাব কোড"), r => r.Code, width: 14f, relative: false).More());
        return columns;
    }

    public override ReportGroup<ProfitLossReportRow>? Group =>
        ReportGroup<ProfitLossReportRow>.By(r => r.Section, r => r.Section);

    public override LocalizedText? GrandTotalLabel => new("Net profit / (loss) for the period", "এই সময়ের নিট মুনাফা / (ক্ষতি)");

    public override IReadOnlyList<LocalizedText> Notes =>
    [
        new(
            "Income is shown as a plus and every cost as a minus, so each section's sub-total is how much it added to or took from profit.",
            "আয় যোগ (+) এবং প্রতিটি খরচ বিয়োগ (−) হিসেবে দেখানো হয়েছে, তাই প্রতিটি অংশের উপ-মোট দেখায় সেটি মুনাফায় কত যোগ বা বিয়োগ করেছে।"),
        new(
            "The bottom line is net profit: all income minus all costs. A minus figure there is a loss.",
            "শেষ লাইনটি নিট মুনাফা: মোট আয় বাদ মোট খরচ। সেখানে ঋণাত্মক অঙ্ক মানে ক্ষতি।"),
        new(
            "Gross profit is income minus the direct cost of the animals sold — the purchase price plus the feed, medicine and labour that raised them.",
            "মোট মুনাফা হলো আয় বাদ বিক্রিত পশুর সরাসরি খরচ — ক্রয়মূল্য এবং তাদের লালনপালনের খাদ্য, ঔষধ ও শ্রম।"),
        new(
            "Buying animals or stock is not a cost on its own: an animal's purchase price becomes a cost only when it is sold or dies, and feed only when it is used.",
            "পশু বা মালামাল কেনা নিজে খরচ নয়: পশুর ক্রয়মূল্য খরচ হয় যখন পশুটি বিক্রি হয় বা মারা যায়, আর খাদ্য খরচ হয় যখন তা ব্যবহার হয়।"),
        new(
            "Feed, health, labour and overhead spent on animals still on the farm are carried as part of their value (the \"Feed & care of animals still on the farm\" line) and become a cost when the animal is sold or dies.",
            "খামারে থাকা পশুর খাদ্য, চিকিৎসা, শ্রম ও অন্যান্য খরচ তাদের মূল্যের অংশ হিসেবে পরবর্তী সময়ে নেওয়া হয় (\"খামারে থাকা পশুর খাদ্য ও যত্নের খরচ\" লাইন) এবং পশু বিক্রি বা মারা গেলে তা খরচ হয়।"),
        new(
            "Loans received and owner or investor money are not income, and loan repayments are not costs — only the interest is.",
            "গৃহীত ঋণ এবং মালিক বা বিনিয়োগকারীর অর্থ আয় নয়, আর ঋণের আসল পরিশোধ খরচ নয় — শুধু সুদ খরচ।"),
        new(
            "Month by month: each month's column is that month's own statement; the months add up to the total column.",
            "মাসভিত্তিক: প্রতিটি মাসের কলাম সেই মাসের নিজস্ব হিসাব; মাসগুলো যোগ করলে মোট কলাম হয়।"),
    ];

    public override async Task<string?> ResolveSubjectAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var data = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var t = data.Statement.Totals;
        string M(decimal v) => StatementWording.Money(context, v);
        var margin = StatementWording.Number(context, t.GrossMarginPercent.ToString("0.#", CultureInfo.InvariantCulture));
        var period = $"{StatementWording.Day(context, data.Statement.FromDate)} – {StatementWording.Day(context, data.Statement.ToDate)}";

        if (context.Language == ReportLanguage.Bn)
        {
            var resultBn = t.NetProfitBdt >= 0 ? "নিট মুনাফা" : "নিট ক্ষতি";
            return $"{period} · আয় {M(t.RevenueBdt)} · মোট মুনাফা {M(t.GrossProfitBdt)} (আয়ের {margin}%) · {resultBn} {M(Math.Abs(t.NetProfitBdt))} টাকা";
        }

        var result = t.NetProfitBdt >= 0 ? "Net profit" : "Net loss";
        return $"{period} · Income {M(t.RevenueBdt)} · Gross profit {M(t.GrossProfitBdt)} ({margin}% of income) · {result} {M(Math.Abs(t.NetProfitBdt))} BDT";
    }

    protected override async Task<IReadOnlyList<ProfitLossReportRow>> FetchAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var data = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var bn = context.Language == ReportLanguage.Bn;

        // Every line seen in the period or in any month, in the statement's order.
        var lines = new List<(IncomeStatementSectionDto Section, IncomeStatementLineDto Line)>();
        var seen = new HashSet<(string, string)>();
        foreach (var statement in data.Months.Prepend(data.Statement))
        {
            foreach (var section in statement.Sections)
            {
                foreach (var line in section.Lines)
                {
                    if (seen.Add((section.Key, line.AccountCode)))
                        lines.Add((section, line));
                }
            }
        }

        var sectionOrder = data.Statement.Sections.Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var rows = new List<ProfitLossReportRow>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var group in lines.GroupBy(l => l.Section.Key).OrderBy(g => sectionOrder.GetValueOrDefault(g.Key, int.MaxValue)))
        {
            var section = group.First().Section;
            var number = numbers.Count + 1;
            numbers[group.Key] = number;
            var sign = section.Key == "revenue" ? 1m : -1m;
            var prefix = bn ? ReportValueFormatter.ToBengaliNumerals(number.ToString(CultureInfo.InvariantCulture)) : number.ToString(CultureInfo.InvariantCulture);
            var label = $"{prefix}. {SectionLabel(section, bn)}";

            foreach (var (_, line) in group)
            {
                var total = Amount(data.Statement, section.Key, line.AccountCode);
                rows.Add(new ProfitLossReportRow(
                    label,
                    line.AccountCode,
                    bn && !string.IsNullOrWhiteSpace(line.AccountNameBn) ? line.AccountNameBn : line.AccountName,
                    sign * total,
                    data.Monthly ? null : PriorAmount(data.Statement, section.Key, line.AccountCode) is { } p ? sign * p : null,
                    data.Monthly ? data.Months.Select(m => sign * Amount(m, section.Key, line.AccountCode)).ToList() : null));
            }
        }

        return rows;
    }

    protected override async Task<ReportSummary?> SummarizeAsync(ReportContext context, IReadOnlyList<ProfitLossReportRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        var data = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var t = data.Statement.Totals;
        var bn = context.Language == ReportLanguage.Bn;
        string T(string en, string b) => bn ? b : en;
        string Bdt(decimal v) => ReportKpi<ProfitLossReportRow>.FormatMoney(v, context);
        string P(decimal ratio) => ReportValueFormatter.Format(ratio, ReportColumnType.Percent, 1, context.BengaliNumerals, context.Language) + "%";
        string Tone(decimal v) => v > 0m ? ReportTone.Good : v < 0m ? ReportTone.Bad : ReportTone.Neutral;

        var costs = t.RevenueBdt - t.NetProfitBdt;
        var figures = new List<ReportSummaryFigure>
        {
            new(t.NetProfitBdt >= 0m ? T("Net profit", "নিট লাভ") : T("Net loss", "নিট ক্ষতি"), Bdt(t.NetProfitBdt), Tone(t.NetProfitBdt)),
            new(T("Income", "আয়"), Bdt(t.RevenueBdt)),
            new(T("Costs", "খরচ"), Bdt(costs)),
            new(T("Profit margin", "লাভের হার"), t.RevenueBdt != 0m ? P(t.NetProfitBdt / t.RevenueBdt) : "—", Tone(t.NetProfitBdt)),
            new(T("Gross profit", "মোট মুনাফা"), Bdt(t.GrossProfitBdt), Tone(t.GrossProfitBdt)),
        };

        var insights = new List<string>();
        var biggest = rows.Where(r => r.AmountBdt < 0m).OrderBy(r => r.AmountBdt).FirstOrDefault();
        if (biggest is not null && costs > 0m)
        {
            insights.Add(T($"The biggest cost was {biggest.Account}: {Bdt(-biggest.AmountBdt)} ({P(-biggest.AmountBdt / costs)} of all costs).",
                $"সবচেয়ে বড় খরচ {biggest.Account}: {Bdt(-biggest.AmountBdt)} (মোট খরচের {P(-biggest.AmountBdt / costs)})।"));
        }

        if (data.Monthly && data.Months.Count > 1)
        {
            var nets = data.Months.Select((m, i) => (m.FromDate, Net: m.Totals.NetProfitBdt)).ToList();
            var best = nets.MaxBy(x => x.Net);
            var worst = nets.MinBy(x => x.Net);
            insights.Add(T($"Best month: {MonthName(best.FromDate, false)} ({Bdt(best.Net)}). Weakest month: {MonthName(worst.FromDate, false)} ({Bdt(worst.Net)}).",
                $"সেরা মাস: {MonthName(best.FromDate, true)} ({Bdt(best.Net)})। দুর্বল মাস: {MonthName(worst.FromDate, true)} ({Bdt(worst.Net)})।"));
        }
        else if (data.Statement.PriorTotals is { } prior && (prior.RevenueBdt != 0m || prior.NetProfitBdt != 0m))
        {
            var change = t.NetProfitBdt - prior.NetProfitBdt;
            insights.Add(T($"Same period last year: net {Bdt(prior.NetProfitBdt)} — this year is {(change >= 0m ? "up" : "down")} {Bdt(Math.Abs(change))}.",
                $"গত বছর একই সময়ে নিট {Bdt(prior.NetProfitBdt)} — এ বছর {Bdt(Math.Abs(change))} {(change >= 0m ? "বেশি" : "কম")}।"));
        }

        return new ReportSummary(T("At a glance", "এক নজরে"), figures, insights.Count > 0 ? T("What it tells us", "যা বোঝা যাচ্ছে") : null, insights);

        string MonthName(DateTime d, bool bangla) => bangla
            ? $"{MonthsBn[d.Month - 1]} {d.Year.ToString(CultureInfo.InvariantCulture)}"
            : d.ToString("MMM yyyy", CultureInfo.InvariantCulture);
    }

    private static decimal Amount(IncomeStatementDto statement, string section, string code) =>
        statement.Sections.Where(s => s.Key == section).SelectMany(s => s.Lines).Where(l => l.AccountCode == code).Sum(l => l.AmountBdt);

    private static decimal? PriorAmount(IncomeStatementDto statement, string section, string code)
    {
        var line = statement.Sections.Where(s => s.Key == section).SelectMany(s => s.Lines).FirstOrDefault(l => l.AccountCode == code);
        return line?.PriorAmountBdt;
    }

    private static string SectionLabel(IncomeStatementSectionDto section, bool bn) => section.Key switch
    {
        "revenue" => bn ? "আয় (বিক্রয় ও অন্যান্য আয়)" : "Income (sales and other income)",
        "cost-of-sales" => bn ? "বিক্রিত পশুর সরাসরি খরচ (বিক্রিত পণ্যের ব্যয়)" : "Direct cost of animals sold (cost of sales)",
        "operating-expenses" => bn ? "খামার চালানোর অন্যান্য খরচ (পরিচালন ব্যয়)" : "Other running costs (operating expenses)",
        "finance-costs" => bn ? "ঋণের সুদ (আর্থিক ব্যয়)" : "Loan interest (finance costs)",
        _ => bn ? section.NameBn : section.Name,
    };

    private static bool Monthly(ReportContext context) => context.Bool("monthly");

    /// <summary>The calendar months the period touches, each clipped to the period.</summary>
    public static IReadOnlyList<DateRange> MonthWindows(DateRange period)
    {
        var windows = new List<DateRange>();
        for (var m = new DateOnly(period.From.Year, period.From.Month, 1); m <= period.To; m = m.AddMonths(1))
        {
            var from = m < period.From ? period.From : m;
            var end = m.AddMonths(1).AddDays(-1);
            windows.Add(new DateRange(from, end > period.To ? period.To : end));
        }

        return windows;
    }

    private sealed record Loaded(IncomeStatementDto Statement, IReadOnlyList<IncomeStatementDto> Months, bool Monthly);

    // The subject line, the cards and the body all need the statement; load it once per run.
    private static Task<Loaded> LoadAsync(ReportContext context, CancellationToken cancellationToken) =>
        context.MemoAsync("profit-loss", async () =>
        {
            var farmId = context.FarmId();
            var period = context.Range("period");
            var monthly = Monthly(context);
            static DateTime Day(DateOnly d) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

            var statement = await context.Send(new GetIncomeStatementQuery(farmId, Day(period.From), Day(period.To), IncludeComparative: !monthly), cancellationToken).ConfigureAwait(false);
            var months = new List<IncomeStatementDto>();
            if (monthly)
            {
                var windows = MonthWindows(period);
                if (windows.Count > MaxMonths)
                {
                    throw new ReportParameterException("period", context.Language == ReportLanguage.Bn
                        ? $"মাসভিত্তিক দেখাতে সময়কাল সর্বোচ্চ {MaxMonths} মাস হতে পারে।"
                        : $"Month by month can show at most {MaxMonths} months; choose a shorter period.");
                }

                foreach (var w in windows)
                {
                    months.Add(await context.Send(new GetIncomeStatementQuery(farmId, Day(w.From), Day(w.To), IncludeComparative: false), cancellationToken).ConfigureAwait(false));
                }
            }

            return new Loaded(statement, months, monthly);
        });
}
