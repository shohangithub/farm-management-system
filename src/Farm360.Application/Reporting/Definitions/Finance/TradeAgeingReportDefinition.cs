using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Farm360.Application.Finance.Services;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Domain.Finance;
using Farm360.Domain.Finance.Enums;
using Farm360.Domain.Finance.Interfaces;

namespace Farm360.Application.Reporting.Definitions.Finance;

/// <summary>How long an open bill has been overdue.</summary>
public enum AgeingBucket
{
    Current = 0,
    Days1To30 = 1,
    Days31To60 = 2,
    Days61To90 = 3,
    Over90 = 4,
}

/// <summary>One party's open credit, split by how overdue it is.</summary>
public sealed record TradeAgeingReportRow(
    string Section,
    string Party,
    int Bills,
    decimal CurrentBdt,
    decimal Days1To30Bdt,
    decimal Days31To60Bdt,
    decimal Days61To90Bdt,
    decimal Over90Bdt,
    DateOnly? OldestDueDate,
    int MaxDaysOverdue)
{
    public decimal TotalBdt => CurrentBdt + Days1To30Bdt + Days31To60Bdt + Days61To90Bdt + Over90Bdt;
}

/// <summary>The ageing rules, public so the bucket boundaries are tested rather than described.</summary>
public static class TradeAgeing
{
    /// <summary>
    /// Days past due on <paramref name="asAt"/>. A bill without a due date is due on its bill date
    /// (cash-on-delivery terms), so it starts ageing the day after.
    /// </summary>
    public static int DaysOverdue(DateOnly billDate, DateOnly? dueDate, DateOnly asAt) =>
        asAt.DayNumber - (dueDate ?? billDate).DayNumber;

    /// <summary>Not yet due (or due today) is Current; then 1–30, 31–60, 61–90 and over 90 days overdue.</summary>
    public static AgeingBucket Bucket(int daysOverdue) => daysOverdue switch
    {
        <= 0 => AgeingBucket.Current,
        <= 30 => AgeingBucket.Days1To30,
        <= 60 => AgeingBucket.Days31To60,
        <= 90 => AgeingBucket.Days61To90,
        _ => AgeingBucket.Over90,
    };

    /// <summary>
    /// What was still owed on a bill at the end of <paramref name="asAt"/>: the bill less the payments
    /// dated on or before that day, less adjustments (returns, waivers, write-offs). Adjustments carry
    /// no date of their own, so they are taken as already made — an as-at date in the past can
    /// therefore understate a balance that was later written off, never overstate one.
    /// </summary>
    public static decimal OutstandingAsAt(TradeBill bill, IEnumerable<TradeBillPayment> payments, DateOnly asAt)
    {
        ArgumentNullException.ThrowIfNull(bill);
        ArgumentNullException.ThrowIfNull(payments);

        if (bill.IsCancelled || bill.BillDate > asAt)
        {
            return 0m;
        }

        var paid = payments.Where(p => p.BillId == bill.Id && p.PaymentDate <= asAt).Sum(p => p.AmountBdt);
        return bill.AmountBdt - paid - bill.AdjustedBdt;
    }
}

/// <summary>
/// Report FN10 — receivables and payables ageing: every credit bill still open on a date, by
/// customer or supplier, in Current / 1–30 / 31–60 / 61–90 / 90+ days overdue buckets.
/// </summary>
/// <remarks>
/// Receivables (owed to the farm) and payables (owed by it) are separate sections with their own
/// sub-totals per bucket; adding the two together means nothing, so there is no grand total.
/// The subject line compares each section with the Accounts Receivable / Payable ledger balance on
/// the same date, so a difference is visible on the page rather than discovered at audit.
/// </remarks>
public sealed class TradeAgeingReportDefinition : ReportDefinition<TradeAgeingReportRow>
{
    private readonly ITradeBillRepository _bills;
    private readonly IFinancialStatementEngine _engine;

    public TradeAgeingReportDefinition(ITradeBillRepository bills, IFinancialStatementEngine engine)
    {
        _bills = bills;
        _engine = engine;
    }

    public override string Key => "finance.trade-ageing";

    public override LocalizedText Title => new(
        "Who Owes Us & Whom We Owe (Receivables & Payables Ageing)",
        "কার কাছে পাওনা ও কাকে দেনা (প্রাপ্য ও প্রদেয় বয়সভিত্তিক বিশ্লেষণ)");

    public override LocalizedText Question => new("Who owes us money, and whom do we owe?", "কে আমাদের কাছে টাকা পাবে, আর আমরা কার কাছে পাব?");

    public override LocalizedText WhenToUse => new(
        "Every week: chase the buyers who have not paid, and plan payments to suppliers.",
        "প্রতি সপ্তাহে: যে ক্রেতারা টাকা দেননি তাদের তাগাদা দিন, আর সরবরাহকারীর পাওনা পরিশোধের পরিকল্পনা করুন।");

    public override int Order => 40;

    public override LocalizedText? EmptyMessage => new(
        "Nobody owes the farm and the farm owes nobody — all bills are settled.",
        "খামারের কোনো পাওনা বা দেনা নেই — সব বিল মিটে গেছে।");

    protected override IReadOnlyList<ReportKpi<TradeAgeingReportRow>> Kpis =>
    [
        ReportKpi<TradeAgeingReportRow>.Money("Owed to us", "আমাদের পাওনা", rows => rows.Where(r => r.Section.StartsWith("A.", StringComparison.Ordinal) || r.Section.StartsWith("ক.", StringComparison.Ordinal)).Sum(r => r.TotalBdt)),
        ReportKpi<TradeAgeingReportRow>.Money("We owe", "আমাদের দেনা", rows => rows.Where(r => r.Section.StartsWith("B.", StringComparison.Ordinal) || r.Section.StartsWith("খ.", StringComparison.Ordinal)).Sum(r => r.TotalBdt)),
        ReportKpi<TradeAgeingReportRow>.Money("Over 90 days late", "৯০ দিনের বেশি দেরি", rows => rows.Sum(r => r.Over90Bdt)),
        ReportKpi<TradeAgeingReportRow>.Count("People and businesses", "ব্যক্তি ও প্রতিষ্ঠান"),
    ];

    public override LocalizedText Description => new(
        "Unpaid customer invoices and supplier bills on a date, by customer or supplier, split by how many days late they are — checked against the books.",
        "নির্দিষ্ট তারিখে ক্রেতা ও সরবরাহকারীভিত্তিক অপরিশোধিত বিল, কত দিন দেরি হয়েছে সে অনুযায়ী ভাগ করা — খাতার সাথে মিলিয়ে।");

    public override ReportCategory Category => ReportCategory.Finance;

    public override PageSetup Page => PageSetup.A4LandscapeSigned;

    // Receivables are owed to the farm and payables by it: their sum is not a figure.
    public override bool ShowGrandTotals => false;

    public override IReadOnlyList<ReportParameter> Parameters =>
    [
        ReportParameter.Farm(required: true),
        ReportParameter.Date("asAt", new LocalizedText("As at", "তারিখ অনুযায়ী"), required: true, @default: "today"),
        ReportParameter.Select(
            "kind",
            new LocalizedText("Show", "দেখান"),
            [
                new ReportSelectOption("all", new LocalizedText("Receivables and payables", "প্রাপ্য ও প্রদেয়")),
                new ReportSelectOption("receivables", new LocalizedText("Receivables only", "শুধু প্রাপ্য")),
                new ReportSelectOption("payables", new LocalizedText("Payables only", "শুধু প্রদেয়")),
            ],
            @default: "all"),
    ];

    public override IReadOnlyList<ReportColumn<TradeAgeingReportRow>> Columns =>
    [
        ReportColumn<TradeAgeingReportRow>.Text("party", new LocalizedText("Customer / Supplier", "ক্রেতা / সরবরাহকারী"), r => r.Party, width: 3f),
        ReportColumn<TradeAgeingReportRow>.WholeNumber("bills", new LocalizedText("Unpaid bills", "অপরিশোধিত বিল"), r => r.Bills, widthMm: 16f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("current", new LocalizedText("Not yet due (BDT)", "মেয়াদ বাকি (টাকা)"), r => r.CurrentBdt, widthMm: 26f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("d1_30", new LocalizedText("1–30 days late (BDT)", "১–৩০ দিন দেরি (টাকা)"), r => r.Days1To30Bdt, widthMm: 26f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("d31_60", new LocalizedText("31–60 days late (BDT)", "৩১–৬০ দিন দেরি (টাকা)"), r => r.Days31To60Bdt, widthMm: 26f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("d61_90", new LocalizedText("61–90 days late (BDT)", "৬১–৯০ দিন দেরি (টাকা)"), r => r.Days61To90Bdt, widthMm: 26f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("d90", new LocalizedText("Over 90 days late (BDT)", "৯০ দিনের বেশি দেরি (টাকা)"), r => r.Over90Bdt, widthMm: 26f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Money("total", new LocalizedText("Total owed (BDT)", "মোট বকেয়া (টাকা)"), r => r.TotalBdt, widthMm: 28f, aggregate: ReportAggregate.Sum),
        ReportColumn<TradeAgeingReportRow>.Date("oldestDue", new LocalizedText("Oldest due date", "সবচেয়ে পুরোনো পরিশোধের তারিখ"), r => r.OldestDueDate),
        ReportColumn<TradeAgeingReportRow>.WholeNumber("maxDays", new LocalizedText("Most days late", "সর্বোচ্চ দেরি (দিন)"), r => r.MaxDaysOverdue, widthMm: 20f, aggregate: ReportAggregate.Max),
    ];

    public override ReportGroup<TradeAgeingReportRow>? Group =>
        ReportGroup<TradeAgeingReportRow>.By(r => r.Section, r => r.Section);

    public override IReadOnlyList<LocalizedText> Notes =>
    [
        new(
            "One line per customer or supplier: what they still owe us (section A), or what we still owe them (section B), on the date chosen.",
            "প্রতি ক্রেতা বা সরবরাহকারীর জন্য এক লাইন: নির্বাচিত তারিখে তারা আমাদের কত দেবে (অংশ ক), বা আমরা তাদের কত দেব (অংশ খ)।"),
        new(
            "The amount is placed by how late the bill is: days past its due date (a bill with no due date was due on the day it was raised).",
            "বিলটি কত দেরিতে আছে সে অনুযায়ী অঙ্ক বসানো: পরিশোধের তারিখ পেরিয়ে কত দিন (তারিখ না থাকলে বিলের দিনই পরিশোধযোগ্য)।"),
        new(
            "Total owed = not yet due + all the late columns. The two sections are never added together, because one is owed to the farm and the other by it.",
            "মোট বকেয়া = মেয়াদ বাকি + সব দেরির কলাম। দুই অংশ কখনো যোগ করা হয় না, কারণ একটি খামারের পাওনা আর অন্যটি খামারের দেনা।"),
        new(
            "Chase the right-hand columns first: money over 90 days late is the most likely never to be paid.",
            "ডান দিকের কলামগুলো আগে আদায়ের চেষ্টা করুন: ৯০ দিনের বেশি দেরির টাকা না পাওয়ার ঝুঁকি সবচেয়ে বেশি।"),
        new(
            "The line under the title compares each total with the books; a difference means a credit sale, purchase or payment was not linked to its bill.",
            "শিরোনামের নিচের লাইনে প্রতিটি মোট খাতার সাথে মেলানো হয়েছে; পার্থক্য থাকলে কোনো বাকি বিক্রি, ক্রয় বা পরিশোধ তার বিলের সাথে যুক্ত হয়নি।"),
    ];

    public override async Task<string?> ResolveSubjectAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var data = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var bn = context.Language == ReportLanguage.Bn;
        string M(decimal v) => StatementWording.Money(context, v);

        var parts = new List<string>(3)
        {
            bn
                ? $"{StatementWording.Day(context, context.Date("asAt"))} তারিখে"
                : $"As at {StatementWording.Day(context, context.Date("asAt"))}",
        };
        if (data.ShowReceivables)
        {
            parts.Add(bn
                ? $"ক্রেতাদের কাছে পাওনা {M(data.ReceivablesBdt)} টাকা (খাতায় {M(data.LedgerReceivablesBdt)})"
                : $"Customers owe us {M(data.ReceivablesBdt)} BDT (books {M(data.LedgerReceivablesBdt)})");
        }

        if (data.ShowPayables)
        {
            parts.Add(bn
                ? $"সরবরাহকারীদের দেনা {M(data.PayablesBdt)} টাকা (খাতায় {M(data.LedgerPayablesBdt)})"
                : $"We owe suppliers {M(data.PayablesBdt)} BDT (books {M(data.LedgerPayablesBdt)})");
        }

        return string.Join(" · ", parts);
    }

    protected override async Task<IReadOnlyList<TradeAgeingReportRow>> FetchAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return (await LoadAsync(context, cancellationToken).ConfigureAwait(false)).Rows;
    }

    private sealed record AgeingData(
        IReadOnlyList<TradeAgeingReportRow> Rows,
        bool ShowReceivables,
        bool ShowPayables,
        decimal ReceivablesBdt,
        decimal PayablesBdt,
        decimal LedgerReceivablesBdt,
        decimal LedgerPayablesBdt);

    private Task<AgeingData> LoadAsync(ReportContext context, CancellationToken cancellationToken) =>
        context.MemoAsync("trade-ageing", async () =>
        {
            var farmId = context.FarmId();
            var asAt = context.Date("asAt");
            var kind = context.Text("kind", "all").ToLowerInvariant();
            var showReceivables = kind is "all" or "receivables";
            var showPayables = kind is "all" or "payables";
            var bn = context.Language == ReportLanguage.Bn;

            var bills = await _bills.GetByFarmIdAsync(farmId, null, includeCancelled: false, cancellationToken).ConfigureAwait(false);
            var payments = (await _bills.GetPaymentsByFarmIdAsync(farmId, cancellationToken).ConfigureAwait(false))
                .ToLookup(p => p.BillId);

            var ledger = await _engine.LoadAsync(farmId, asAt, cancellationToken).ConfigureAwait(false);
            var balances = ledger.BalancesAt(asAt);

            var receivables = showReceivables
                ? BuildSection(
                    bills.Where(b => b.Kind == TradeBillKind.Receivable), payments, asAt,
                    bn ? "ক. ক্রেতাদের কাছে খামারের পাওনা (প্রাপ্য)" : "A. Customers owe the farm (receivables)")
                : [];
            var payables = showPayables
                ? BuildSection(
                    bills.Where(b => b.Kind == TradeBillKind.Payable), payments, asAt,
                    bn ? "খ. সরবরাহকারীদের কাছে খামারের দেনা (প্রদেয়)" : "B. The farm owes suppliers (payables)")
                : [];

            return new AgeingData(
                [.. receivables, .. payables],
                showReceivables,
                showPayables,
                receivables.Sum(r => r.TotalBdt),
                payables.Sum(r => r.TotalBdt),
                balances.GetValueOrDefault(AccountChart.ReceivableAccount),
                -balances.GetValueOrDefault(AccountChart.PayableAccount));
        });

    /// <summary>One section's rows, one per party, largest balance first.</summary>
    public static IReadOnlyList<TradeAgeingReportRow> BuildSection(
        IEnumerable<TradeBill> bills,
        ILookup<Guid, TradeBillPayment> payments,
        DateOnly asAt,
        string section)
    {
        ArgumentNullException.ThrowIfNull(bills);
        ArgumentNullException.ThrowIfNull(payments);

        var open = bills
            .Select(b => (Bill: b, Outstanding: TradeAgeing.OutstandingAsAt(b, payments[b.Id], asAt)))
            .Where(x => x.Outstanding > TradeBill.Tolerance)
            .ToList();

        return open
            .GroupBy(x => x.Bill.PartyName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var buckets = new decimal[5];
                var maxDays = 0;
                DateOnly? oldest = null;
                foreach (var (bill, outstanding) in g)
                {
                    var due = bill.DueDate ?? bill.BillDate;
                    var days = TradeAgeing.DaysOverdue(bill.BillDate, bill.DueDate, asAt);
                    buckets[(int)TradeAgeing.Bucket(days)] += outstanding;
                    maxDays = Math.Max(maxDays, days);
                    oldest = oldest is null || due < oldest ? due : oldest;
                }

                return new TradeAgeingReportRow(
                    section, g.First().Bill.PartyName.Trim(), g.Count(),
                    buckets[0], buckets[1], buckets[2], buckets[3], buckets[4],
                    oldest, maxDays);
            })
            .OrderByDescending(r => r.TotalBdt)
            .ThenBy(r => r.Party, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
