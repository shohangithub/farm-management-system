using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Farm360.Application.Finance.Queries;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Contracts.Finance;

namespace Farm360.Application.Reporting.Definitions.Finance;

/// <summary>One line of a money account's book: the opening balance, or one amount in or out.</summary>
public sealed record CashBookReportRow(
    string GroupKey,
    string GroupLabel,
    DateTime Date,
    string VoucherNo,
    string Particulars,
    string Head,
    decimal? InBdt,
    decimal? OutBdt,
    decimal BalanceBdt);

/// <summary>
/// Cash Book — every taka that came into or went out of the farm's money accounts (cash in hand,
/// bank, mobile wallet): opening balance, each receipt and payment with its running balance, and
/// the closing balance. One account, or all of them with a book per account and a summary by
/// account. Replaces Cash In &amp; Cash Out and the Money Account Cash Book (their old codes open
/// this one). The Cash Flow Statement stays, for the accountant.
/// </summary>
/// <remarks>
/// Each book is <see cref="GetMoneyAccountStatementQuery"/> — the Money Accounts page's own
/// statement — so the balances here are the page's balances.
/// </remarks>
public sealed class CashBookReportDefinition : ReportDefinition<CashBookReportRow>
{
    public override string Key => "finance.cash-book";

    public override LocalizedText Title => new("Cash Book", "নগদান বই");

    public override LocalizedText Question => new("Where did our money come from, and where did it go?", "টাকা কোথা থেকে এল, কোথায় গেল?");

    public override LocalizedText WhenToUse => new(
        "To check the cash box or the bank against the book, day by day, and see what is left.",
        "ক্যাশ বাক্স বা ব্যাংকের টাকা খাতার সাথে মেলাতে, দিনভিত্তিক, আর কত বাকি থাকল দেখতে।");

    public override LocalizedText Description => new(
        "Opening balance, every amount in and out with the running balance, and the closing balance — for one money account, or for all of them with a summary by account.",
        "শুরুর জের, প্রতিটি জমা ও খরচ চলতি জেরসহ, এবং শেষের জের — একটি টাকার খাতার, অথবা সব খাতার, খাতাভিত্তিক সারসংক্ষেপসহ।");

    public override ReportCategory Category => ReportCategory.Finance;

    public override int Order => 20;

    public override PageSetup Page => PageSetup.A4PortraitSigned;

    public override LocalizedText? EmptyMessage => new(
        "No money account has any money in or out in this period. Add a money account, or record a payment first.",
        "এই সময়ে কোনো টাকার খাতায় জমা বা খরচ নেই। টাকার খাতা যোগ করুন, অথবা আগে একটি লেনদেন লিখুন।");

    public override IReadOnlyList<ReportParameter> Parameters =>
    [
        ReportParameter.Farm(required: true),
        ReportParameter.MoneyAccount("accountId", new LocalizedText("Money account (blank = all accounts)", "টাকার খাতা (খালি = সব খাতা)")),
        ReportParameter.DateRange("period", "current-month"),
    ];

    // In and out add up to the period's movement; the balance column is a running figure, never summed.
    public override IReadOnlyList<ReportColumn<CashBookReportRow>> Columns =>
    [
        ReportColumn<CashBookReportRow>.Date("date", new LocalizedText("Date", "তারিখ"), r => DateOnly.FromDateTime(r.Date)),
        ReportColumn<CashBookReportRow>.Text("particulars", new LocalizedText("Particulars", "বিবরণ"), r => r.Particulars, width: 3f),
        ReportColumn<CashBookReportRow>.Money("in", new LocalizedText("In (BDT)", "জমা (টাকা)"), r => r.InBdt, widthMm: 24f, aggregate: ReportAggregate.Sum),
        ReportColumn<CashBookReportRow>.Money("out", new LocalizedText("Out (BDT)", "খরচ (টাকা)"), r => r.OutBdt, widthMm: 24f, aggregate: ReportAggregate.Sum),
        ReportColumn<CashBookReportRow>.Money("balance", new LocalizedText("Balance (BDT)", "জের (টাকা)"), r => r.BalanceBdt, widthMm: 26f),
        ReportColumn<CashBookReportRow>.Text("head", new LocalizedText("Head", "খাত"), r => r.Head, width: 2f).More(),
        ReportColumn<CashBookReportRow>.Text("voucher", new LocalizedText("Voucher", "ভাউচার"), r => r.VoucherNo, width: 22f, relative: false).More(),
    ];

    public override ReportGroup<CashBookReportRow>? Group =>
        ReportGroup<CashBookReportRow>.By(r => r.GroupKey, r => r.GroupLabel);

    public override LocalizedText? GrandTotalLabel => new("Movement in the period", "এই সময়ের লেনদেন");

    public override IReadOnlyList<LocalizedText> Notes =>
    [
        new("Opening balance + in − out = closing balance, for each account.",
            "প্রতিটি খাতায়: শুরুর জের + জমা − খরচ = শেষের জের।"),
        new("With all accounts, each account has its own book; a transfer between the farm's own accounts shows in both and does not change the farm's total cash.",
            "সব খাতা বাছলে প্রতিটি খাতার আলাদা হিসাব; খামারের নিজের খাতাগুলোর মধ্যে স্থানান্তর দুই খাতাতেই দেখায়, খামারের মোট নগদ বদলায় না।"),
        new("This is a cash view: a credit sale shows only when the buyer pays, and a credit purchase only when the supplier is paid. For profit, see Profit & Loss.",
            "এটি নগদ হিসাব: বাকিতে বিক্রি তখনই দেখায় যখন ক্রেতা টাকা দেয়, আর বাকিতে কেনা তখনই দেখায় যখন সরবরাহকারীকে টাকা দেওয়া হয়। লাভের জন্য লাভ-ক্ষতির হিসাব দেখুন।"),
    ];

    public override async Task<string?> ResolveSubjectAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var books = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        string M(decimal v) => StatementWording.Money(context, v);
        var range = context.Range("period");
        var period = $"{StatementWording.Day(context, range.From)} – {StatementWording.Day(context, range.To)}";
        var name = books.Count == 1 && context.IdOrNull("accountId") is not null
            ? AccountName(books[0].Account, context)
            : StatementWording.Pick(context, "All money accounts", "সব টাকার খাতা");
        return StatementWording.Pick(context,
            $"{name} · {period} · Opening {M(books.Sum(b => b.OpeningBdt))} · Closing {M(books.Sum(b => b.ClosingBdt))} BDT",
            $"{name} · {period} · শুরুর জের {M(books.Sum(b => b.OpeningBdt))} · শেষের জের {M(books.Sum(b => b.ClosingBdt))} টাকা");
    }

    protected override async Task<IReadOnlyList<CashBookReportRow>> FetchAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var books = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var bn = context.Language == ReportLanguage.Bn;
        var rows = new List<CashBookReportRow>();
        var number = 0;

        foreach (var s in books)
        {
            // An idle account (nothing at the start, nothing moving) would be a page of blanks.
            if (s.OpeningBdt == 0m && s.Lines.Count == 0 && books.Count > 1)
            {
                continue;
            }

            number++;
            var key = number.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
            var label = AccountName(s.Account, context);
            rows.Add(new(key, label, s.FromDate.ToDateTime(TimeOnly.MinValue), "—", bn ? "শুরুর জের" : "Opening balance", string.Empty, null, null, s.OpeningBdt));
            rows.AddRange(s.Lines.Select(l => new CashBookReportRow(
                key,
                label,
                l.Date,
                l.VoucherNo,
                l.IsTransfer && l.CounterAccountName is { } other
                    ? (l.InBdt > 0 ? (bn ? $"স্থানান্তর: {other} থেকে" : $"Transfer from {other}") : (bn ? $"স্থানান্তর: {other}-এ" : $"Transfer to {other}"))
                    : l.Description,
                bn ? l.CategoryNameBn : l.CategoryName,
                l.InBdt == 0m ? null : l.InBdt,
                l.OutBdt == 0m ? null : l.OutBdt,
                l.BalanceBdt)));
        }

        return rows;
    }

    /// <summary>Opening, in, out and closing over the books shown, and one line per account.</summary>
    protected override async Task<ReportSummary?> SummarizeAsync(ReportContext context, IReadOnlyList<CashBookReportRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var books = await LoadAsync(context, cancellationToken).ConfigureAwait(false);
        var bn = context.Language == ReportLanguage.Bn;
        string T(string en, string b) => bn ? b : en;
        string Bdt(decimal v) => ReportKpi<CashBookReportRow>.FormatMoney(v, context);
        var closing = books.Sum(b => b.ClosingBdt);
        var opening = books.Sum(b => b.OpeningBdt);

        var figures = new List<ReportSummaryFigure>
        {
            new(T("Money at the end", "শেষে হাতে টাকা"), Bdt(closing), closing < 0m ? ReportTone.Bad : ReportTone.Neutral),
            new(T("Money in", "জমা"), Bdt(books.Sum(b => b.TotalInBdt))),
            new(T("Money out", "খরচ"), Bdt(books.Sum(b => b.TotalOutBdt))),
            new(T("Money at the start", "শুরুতে টাকা"), Bdt(opening)),
            new(T("Change", "পরিবর্তন"), Bdt(closing - opening), closing > opening ? ReportTone.Good : closing < opening ? ReportTone.Bad : ReportTone.Neutral),
        };

        var insights = books.Count > 1
            ? books
                .Where(b => b.OpeningBdt != 0m || b.Lines.Count > 0)
                .Select(b => T(
                    $"{AccountName(b.Account, context)}: start {Bdt(b.OpeningBdt)} · in {Bdt(b.TotalInBdt)} · out {Bdt(b.TotalOutBdt)} · end {Bdt(b.ClosingBdt)}",
                    $"{AccountName(b.Account, context)}: শুরু {Bdt(b.OpeningBdt)} · জমা {Bdt(b.TotalInBdt)} · খরচ {Bdt(b.TotalOutBdt)} · শেষ {Bdt(b.ClosingBdt)}"))
                .ToList()
            : [];

        return new ReportSummary(T("At a glance", "এক নজরে"), figures, insights.Count > 0 ? T("By account", "খাতা অনুযায়ী") : null, insights);
    }

    private static string AccountName(MoneyAccountDto account, ReportContext context) =>
        account.Name == Farm360.Domain.Finance.MoneyAccount.DefaultName && context.Language == ReportLanguage.Bn ? "হাতে নগদ" : account.Name;

    /// <summary>The chosen account's book, or every account's book (default account first).</summary>
    private static Task<IReadOnlyList<MoneyAccountStatementDto>> LoadAsync(ReportContext context, CancellationToken cancellationToken) =>
        context.MemoAsync<IReadOnlyList<MoneyAccountStatementDto>>("cash-book", async () =>
        {
            var farmId = context.FarmId();
            var range = context.Range("period");
            if (context.IdOrNull("accountId") is { } accountId)
            {
                return [await context.Send(new GetMoneyAccountStatementQuery(farmId, accountId, range.From, range.To), cancellationToken).ConfigureAwait(false)];
            }

            var accounts = await context.Send(new GetMoneyAccountsQuery(context.TenantId, farmId), cancellationToken).ConfigureAwait(false);
            if (accounts.Count == 0)
            {
                // No accounts set up yet: the farm's cash in hand still has a book.
                return [await context.Send(new GetMoneyAccountStatementQuery(farmId, null, range.From, range.To), cancellationToken).ConfigureAwait(false)];
            }

            var books = new List<MoneyAccountStatementDto>(accounts.Count);
            foreach (var account in accounts.OrderByDescending(a => a.IsDefault).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
            {
                books.Add(await context.Send(new GetMoneyAccountStatementQuery(farmId, account.Id, range.From, range.To), cancellationToken).ConfigureAwait(false));
            }

            return books;
        });
}
