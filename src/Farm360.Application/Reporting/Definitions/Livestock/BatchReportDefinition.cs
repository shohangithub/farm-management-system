using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Farm360.Application.Analytics.Services;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Definitions.Health;
using Farm360.Application.Reporting.Model;
using Farm360.Domain.Feeding.Interfaces.Repositories;
using Farm360.Domain.Livestock.Repositories;

namespace Farm360.Application.Reporting.Definitions.Livestock;

/// <summary>One group's growth and feed efficiency over a period. Null means "not measurable", never zero.</summary>
public sealed record BatchPerformanceMetrics(
    int HeadStart,
    int HeadEnd,
    decimal AverageHead,
    long HeadDays,
    int AnimalsPresent,
    int AnimalsWeighed,
    decimal? WeightGainKg,
    decimal? AdgKgPerDay,
    decimal FeedKg,
    decimal FeedCostBdt,
    decimal? Fcr,
    decimal? FeedCostPerKgGainBdt,
    decimal? FeedCostPerHeadDayBdt)
{
    public int AnimalsMissingWeights => AnimalsPresent - AnimalsWeighed;
}

/// <summary>
/// The growth and feed-conversion arithmetic, pure so it is tested rather than described.
/// </summary>
/// <remarks>
/// <para>
/// Gain is measured, never estimated: an animal counts towards gain only when it was weighed at
/// least twice, on different days, inside the period; its gain is last − first weigh-in. Animals
/// without that are reported as missing weights, not given an assumed gain.
/// </para>
/// <para>
/// FCR = feed eaten ÷ weight gained, over the <i>same</i> days: for each weighed animal, the
/// confirmed feed from its first weigh-in up to (not including) its last. Dividing a whole period's
/// feed by a gain measured over part of it would overstate FCR. The feed column itself is the
/// whole period's confirmed feed for every animal present.
/// </para>
/// </remarks>
public static class BatchPerformanceCalculator
{
    public static BatchPerformanceMetrics Compute(
        IReadOnlyDictionary<Guid, HerdMetrics.Residency> animals,
        IEnumerable<HerdMetrics.WeighIn> weighIns,
        IEnumerable<AnimalFeedDay> feedDays,
        DateOnly from,
        DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(animals);
        ArgumentNullException.ThrowIfNull(weighIns);
        ArgumentNullException.ThrowIfNull(feedDays);

        static bool OnFarm(HerdMetrics.Residency r, DateOnly day) => r.Entry <= day && (r.Exit is null || day < r.Exit);

        var days = to.DayNumber - from.DayNumber + 1;
        long headDays = 0;
        var present = new HashSet<Guid>();
        foreach (var (id, r) in animals)
        {
            var start = Math.Max(r.Entry.DayNumber, from.DayNumber);
            var endExclusive = Math.Min(r.Exit?.DayNumber ?? int.MaxValue, to.DayNumber + 1);
            if (endExclusive > start)
            {
                headDays += endExclusive - start;
                present.Add(id);
            }
        }

        var weights = weighIns
            .Where(w => present.Contains(w.AnimalId) && w.Date >= from && w.Date <= to)
            .ToList();
        var feed = feedDays
            .Where(f => present.Contains(f.AnimalId) && f.Date >= from && f.Date <= to)
            .ToList();
        var feedByAnimal = feed.ToLookup(f => f.AnimalId);

        decimal gain = 0m, spanFeedKg = 0m, spanFeedCost = 0m;
        var weighed = 0;
        foreach (var g in weights.GroupBy(w => w.AnimalId))
        {
            var ordered = g.OrderBy(w => w.Date).ToList();
            var first = ordered[0];
            var last = ordered[^1];
            if (last.Date <= first.Date)
            {
                continue;
            }

            weighed++;
            gain += last.WeightKg - first.WeightKg;
            foreach (var f in feedByAnimal[g.Key].Where(f => f.Date >= first.Date && f.Date < last.Date))
            {
                spanFeedKg += f.Kg;
                spanFeedCost += f.CostBdt;
            }
        }

        var feedKg = feed.Sum(f => f.Kg);
        var feedCost = feed.Sum(f => f.CostBdt);
        var adg = HerdMetrics.AverageDailyGain(weights, from, to);
        decimal? measuredGain = weighed > 0 ? gain : null;

        return new BatchPerformanceMetrics(
            animals.Values.Count(r => OnFarm(r, from)),
            animals.Values.Count(r => OnFarm(r, to)),
            days > 0 ? decimal.Round((decimal)headDays / days, 2) : 0m,
            headDays,
            present.Count,
            weighed,
            measuredGain,
            adg is { } a ? (decimal)a : null,
            feedKg,
            feedCost,
            gain > 0m && spanFeedKg > 0m ? decimal.Round(spanFeedKg / gain, 2) : null,
            gain > 0m && spanFeedCost > 0m ? decimal.Round(spanFeedCost / gain, 2) : null,
            headDays > 0 ? decimal.Round(feedCost / headDays, 2) : null);
    }
}

/// <summary>One batch: its money (from the batch P&amp;L) and its growth and feed efficiency over the period.</summary>
public sealed record BatchReportRow(
    string Batch,
    int Head,
    int OnFarm,
    decimal? IncomeBdt,
    decimal? CostBdt,
    decimal? ProfitSoFarBdt,
    decimal? ValueOnFarmBdt,
    decimal? ExpectedProfitBdt,
    decimal? ExpectedReturn,
    decimal? CostPerHeadBdt,
    int HeadStart,
    int HeadEnd,
    string Weighed,
    decimal? WeightGainKg,
    decimal? AdgKgPerDay,
    decimal FeedKg,
    decimal FeedCostBdt,
    decimal? Fcr,
    decimal? FeedCostPerKgGainBdt,
    decimal? FeedCostPerHeadDayBdt,
    string Flags);

/// <summary>
/// Batch Report — per batch (one or all): money earned against everything it cost, profit so far
/// and expected profit with the animals still on the farm, and over the period its weight gained,
/// daily gain, feed eaten, feed conversion (FCR) and feed cost per kg gained. Replaces Batch Profit or
/// Loss and Batch Growth &amp; Feed Efficiency (their old codes open this one).
/// </summary>
/// <remarks>
/// The money is <c>GetBatchPnLReportQuery</c> — the batch page's own figures — and the growth is
/// <see cref="BatchPerformanceCalculator"/>: measured gain only, never estimated.
/// </remarks>
public sealed class BatchReportDefinition : ReportDefinition<BatchReportRow>
{
    private readonly IAnimalRepository _animals;
    private readonly IAnimalBatchRepository _batches;
    private readonly IAnimalFeedAllocationRepository _feed;

    public BatchReportDefinition(IAnimalRepository animals, IAnimalBatchRepository batches, IAnimalFeedAllocationRepository feed)
    {
        _animals = animals;
        _batches = batches;
        _feed = feed;
    }

    public override string Key => "livestock.batch-report";

    public override LocalizedText Title => new("Batch Report", "ব্যাচ প্রতিবেদন");

    public override LocalizedText Question => new("Is each batch making money, and how well is it growing?", "প্রতিটি ব্যাচে লাভ হচ্ছে কি, আর কেমন বাড়ছে?");

    public override LocalizedText WhenToUse => new(
        "To compare batches, or to decide when a batch is ready for market.",
        "ব্যাচগুলো তুলনা করতে, বা কোন ব্যাচ বাজারে তোলার সময় হয়েছে তা ঠিক করতে।");

    public override LocalizedText Description => new(
        "Per batch: money earned against everything it cost, profit so far and expected profit including the animals still on the farm — and, for the period, weight gained, daily gain, feed eaten, feed per kg of gain and feed cost per kg of gain.",
        "ব্যাচভিত্তিক: আয় বনাম মোট খরচ, এ পর্যন্ত লাভ ও খামারে থাকা পশুসহ সম্ভাব্য লাভ — এবং নির্বাচিত সময়ে ওজন বৃদ্ধি, দৈনিক বৃদ্ধি, খাওয়া খাদ্য, প্রতি কেজি বৃদ্ধিতে খাদ্য ও খাদ্য খরচ।");

    public override ReportCategory Category => ReportCategory.Livestock;

    public override int Order => 60;

    public override PageSetup Page => PageSetup.A4LandscapeSigned;

    public override LocalizedText? GrandTotalLabel => new("All batches", "সব ব্যাচ");

    public override LocalizedText? EmptyMessage => new(
        "No batches with animals were found. Create a batch and add animals to it, then run this again.",
        "পশুসহ কোনো ব্যাচ পাওয়া যায়নি। একটি ব্যাচ তৈরি করে তাতে পশু যোগ করুন, তারপর আবার চালান।");

    public override IReadOnlyList<ReportParameter> Parameters =>
    [
        ReportParameter.Farm(required: true),
        ReportParameter.Batch("batchId", required: false),
        ReportParameter.DateRange("period", @default: "last-90-days"),
    ];

    public override IReadOnlyList<ReportColumn<BatchReportRow>> Columns =>
    [
        ReportColumn<BatchReportRow>.Text("batch", new LocalizedText("Batch", "ব্যাচ"), r => r.Batch, width: 2f),
        ReportColumn<BatchReportRow>.WholeNumber("onFarm", new LocalizedText("On the farm (head)", "খামারে আছে (টি)"), r => r.OnFarm, 16f, ReportAggregate.Sum),
        ReportColumn<BatchReportRow>.Money("income", new LocalizedText("Money earned (BDT)", "আয় (টাকা)"), r => r.IncomeBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum),
        ReportColumn<BatchReportRow>.Money("cost", new LocalizedText("Total cost (BDT)", "মোট খরচ (টাকা)"), r => r.CostBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum)
            .Explain("Purchase, feed, vet & medicine, labour and overhead of every animal in the batch, sold or not.", "ব্যাচের প্রতিটি পশুর ক্রয়, খাদ্য, চিকিৎসা, শ্রম ও পরোক্ষ খরচ, বিক্রি হোক বা না হোক।"),
        ReportColumn<BatchReportRow>.Money("profit", new LocalizedText("Profit so far (BDT)", "এ পর্যন্ত লাভ (টাকা)"), r => r.ProfitSoFarBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum)
            .Explain("Money actually received − total cost. Usually a loss until most of the batch is sold.", "আসলে পাওয়া টাকা − মোট খরচ। ব্যাচের বেশিরভাগ বিক্রি না হওয়া পর্যন্ত সাধারণত ক্ষতি দেখায়।"),
        ReportColumn<BatchReportRow>.Money("expectedProfit", new LocalizedText("Expected profit (BDT)", "সম্ভাব্য লাভ (টাকা)"), r => r.ExpectedProfitBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum)
            .Explain("Money earned + today's value of the animals still on the farm − total cost.", "আয় + খামারে থাকা পশুর আজকের মূল্য − মোট খরচ।"),
        ReportColumn<BatchReportRow>.Number("adg", new LocalizedText("Daily gain per animal, ADG (kg)", "পশুপ্রতি দৈনিক ওজন বৃদ্ধি, ADG (কেজি)"), r => r.AdgKgPerDay, 3, 20f),
        ReportColumn<BatchReportRow>.Number("fcr", new LocalizedText("Feed per kg gain, FCR (kg)", "প্রতি কেজি বৃদ্ধিতে খাদ্য, FCR (কেজি)"), r => r.Fcr, 2, 20f),
        ReportColumn<BatchReportRow>.WholeNumber("head", new LocalizedText("Animals in batch (head)", "ব্যাচে মোট পশু (টি)"), r => r.Head, 16f, ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Money("valueOnFarm", new LocalizedText("Value on the farm (BDT)", "খামারে থাকা পশুর মূল্য (টাকা)"), r => r.ValueOnFarmBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Percent("return", new LocalizedText("Expected return on cost (%)", "খরচের ওপর সম্ভাব্য লাভ (%)"), r => r.ExpectedReturn, decimals: 1, widthMm: 16f).More(),
        ReportColumn<BatchReportRow>.Money("costPerHead", new LocalizedText("Cost per animal (BDT)", "পশুপ্রতি খরচ (টাকা)"), r => r.CostPerHeadBdt, decimals: 0, widthMm: 20f).More(),
        ReportColumn<BatchReportRow>.WholeNumber("headStart", new LocalizedText("Animals at start of period (head)", "সময়ের শুরুতে পশু (টি)"), r => r.HeadStart, 18f, ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.WholeNumber("headEnd", new LocalizedText("Animals at end of period (head)", "সময়ের শেষে পশু (টি)"), r => r.HeadEnd, 18f, ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Text("weighed", new LocalizedText("Weighed twice / present", "দুইবার ওজন / উপস্থিত"), r => r.Weighed, width: 22f, relative: false, align: ReportAlign.Right).More(),
        ReportColumn<BatchReportRow>.Number("gain", new LocalizedText("Weight gained (kg)", "ওজন বৃদ্ধি (কেজি)"), r => r.WeightGainKg, 1, 20f, ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Number("feedKg", new LocalizedText("Feed eaten (kg)", "খাওয়া খাদ্য (কেজি)"), r => r.FeedKg, 1, 20f, ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Money("feedCost", new LocalizedText("Feed cost (BDT)", "খাদ্য খরচ (টাকা)"), r => r.FeedCostBdt, decimals: 0, widthMm: 22f, aggregate: ReportAggregate.Sum).More(),
        ReportColumn<BatchReportRow>.Money("costPerKgGain", new LocalizedText("Feed cost per kg gain (BDT)", "প্রতি কেজি বৃদ্ধিতে খাদ্য খরচ (টাকা)"), r => r.FeedCostPerKgGainBdt, widthMm: 22f).More(),
        ReportColumn<BatchReportRow>.Money("costPerHeadDay", new LocalizedText("Feed cost per animal per day (BDT)", "পশুপ্রতি দৈনিক খাদ্য খরচ (টাকা)"), r => r.FeedCostPerHeadDayBdt, widthMm: 22f).More(),
        ReportColumn<BatchReportRow>.Text("flags", new LocalizedText("Data gaps", "তথ্যের ঘাটতি"), r => r.Flags, width: 2.4f).More(),
    ];

    protected override IReadOnlyList<ReportKpi<BatchReportRow>> Kpis =>
    [
        ReportKpi<BatchReportRow>.Money("Expected profit", "সম্ভাব্য লাভ", rows => rows.Sum(r => r.ExpectedProfitBdt ?? 0m), toned: true),
        ReportKpi<BatchReportRow>.Money("Profit so far", "এ পর্যন্ত লাভ", rows => rows.Sum(r => r.ProfitSoFarBdt ?? 0m), toned: true),
        ReportKpi<BatchReportRow>.Money("Money earned", "আয়", rows => rows.Sum(r => r.IncomeBdt ?? 0m)),
        ReportKpi<BatchReportRow>.Money("Total cost", "মোট খরচ", rows => rows.Sum(r => r.CostBdt ?? 0m)),
        ReportKpi<BatchReportRow>.Count("Animals on the farm", "খামারে থাকা পশু", rows => rows.Sum(r => r.OnFarm)),
    ];

    public override IReadOnlyList<LocalizedText> Notes =>
    [
        new("Each row is one batch (as the animals are grouped today); animals in no batch share a line at the bottom, with growth figures only.",
            "প্রতিটি সারি একটি ব্যাচ (পশুরা আজ যেভাবে ভাগ করা আছে); ব্যাচবিহীন পশুরা নিচে এক লাইনে, শুধু বৃদ্ধির হিসাবসহ।"),
        new("Money is for the batch's whole life to today: total cost covers every animal in the batch, sold or not; animals still on the farm are valued with the farm's price (at purchase cost until weighed).",
            "টাকার হিসাব ব্যাচের শুরু থেকে আজ পর্যন্ত: মোট খরচে ব্যাচের সব পশু, বিক্রি হোক বা না হোক; খামারে থাকা পশুর মূল্য খামারের দরে (ওজন না নেওয়া পর্যন্ত ক্রয়মূল্যে)।"),
        new("Growth and feed are for the chosen period only. Weight gained counts animals weighed at least twice in the period; others are listed under Data gaps, never guessed.",
            "বৃদ্ধি ও খাদ্যের হিসাব শুধু নির্বাচিত সময়ের। ওজন বৃদ্ধিতে শুধু এই সময়ে অন্তত দুইবার ওজন নেওয়া পশু ধরা হয়েছে; বাকিরা তথ্যের ঘাটতিতে, অনুমান করা হয়নি।"),
        new("Feed per kg gain (FCR) = confirmed feed eaten between those weigh-ins ÷ weight gained; lower is better.",
            "প্রতি কেজি বৃদ্ধিতে খাদ্য (FCR) = ঐ দুই ওজনের মাঝে খাওয়া নিশ্চিত খাদ্য ÷ ওজন বৃদ্ধি; যত কম তত ভালো।"),
    ];

    public override async Task<string?> ResolveSubjectAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var period = context.Range("period");
        var range = $"{period.From.ToString("d MMM yyyy", CultureInfo.InvariantCulture)} – {period.To.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        var bn = context.Language == ReportLanguage.Bn;
        var name = context.IdOrNull("batchId") is { } id ? (await _batches.GetByIdAsync(id, cancellationToken).ConfigureAwait(false))?.Name : null;
        var who = name is null ? (bn ? "সব ব্যাচ" : "All batches") : (bn ? "ব্যাচ " : "Batch ") + name;
        return bn
            ? $"{who} · টাকা আজ পর্যন্ত · বৃদ্ধি {range}"
            : $"{who} · money to today · growth {range}";
    }

    protected override async Task<IReadOnlyList<BatchReportRow>> FetchAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var farmId = context.FarmId();
        var period = context.Range("period");
        var batchFilter = context.IdOrNull("batchId");
        var bn = context.Language == ReportLanguage.Bn;

        var animals = (await _animals.GetAllByFarmAsync(farmId, cancellationToken).ConfigureAwait(false))
            .Where(a => batchFilter is null || a.BatchId == batchFilter)
            .ToList();
        var weighIns = (await _animals.GetWeighInsByFarmAsync(farmId, period.From, period.To, cancellationToken).ConfigureAwait(false))
            .Select(w => new HerdMetrics.WeighIn(w.AnimalId, w.Date, w.WeightKg))
            .ToList();
        var feed = await _feed.GetDailyEatenByFarmAsync(farmId, period.From, period.To, cancellationToken).ConfigureAwait(false);
        var batches = (await _batches.GetPagedAsync(1, 10_000, farmId, null, cancellationToken).ConfigureAwait(false)).Items
            .Where(b => batchFilter is null || b.Id == batchFilter)
            .ToDictionary(b => b.Id);
        var residency = animals.ToDictionary(a => a.Id, MortalityMath.Residency);

        var rows = new List<BatchReportRow>();
        foreach (var batch in batches.Values.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
        {
            var members = animals.Where(a => a.BatchId == batch.Id).ToDictionary(a => a.Id, a => residency[a.Id]);
            if (members.Count == 0)
            {
                continue;
            }

            var money = await context.Send(new Farm360.Application.Finance.Queries.GetBatchPnLReportQuery(farmId, batch.Id), cancellationToken).ConfigureAwait(false);
            var m = BatchPerformanceCalculator.Compute(members, weighIns, feed, period.From, period.To);
            rows.Add(ToRow(batch.Name, m, money, bn));
        }

        if (batchFilter is null)
        {
            var loose = animals.Where(a => a.BatchId is not { } id || !batches.ContainsKey(id)).ToDictionary(a => a.Id, a => residency[a.Id]);
            if (loose.Count > 0)
            {
                var m = BatchPerformanceCalculator.Compute(loose, weighIns, feed, period.From, period.To);
                if (m.AnimalsPresent > 0)
                {
                    rows.Add(ToRow(bn ? "ব্যাচবিহীন পশু" : "Animals in no batch", m, null, bn));
                }
            }
        }

        return rows;
    }

    /// <summary>One batch's money and growth, spelling out what could not be measured and why.</summary>
    public static BatchReportRow ToRow(string name, BatchPerformanceMetrics m, Farm360.Contracts.Finance.BatchPnLReportDto? money, bool bn)
    {
        ArgumentNullException.ThrowIfNull(m);
        var flags = new List<string>(3);

        if (m.AnimalsMissingWeights > 0)
        {
            flags.Add(bn
                ? $"{m.AnimalsMissingWeights} টি পশুর এই সময়ে দুইবার ওজন নেই — বৃদ্ধি ও FCR থেকে বাদ"
                : $"{m.AnimalsMissingWeights} of {m.AnimalsPresent} not weighed twice — left out of gain and FCR");
        }

        if (m.WeightGainKg is { } g && g <= 0m)
        {
            flags.Add(bn ? "কোনো ধনাত্মক ওজন বৃদ্ধি মাপা যায়নি — FCR নির্ণয় হয়নি" : "No positive gain measured — FCR not calculated");
        }

        if (m.FeedKg == 0m)
        {
            flags.Add(bn ? "এই সময়ে নিশ্চিত খাদ্য নেই" : "No confirmed feed in the period");
        }

        return new BatchReportRow(
            name,
            money?.TotalAnimals ?? m.AnimalsPresent,
            money?.OnHandAnimals ?? m.HeadEnd,
            money?.TotalIncomeBdt,
            money?.TotalCostBdt,
            money?.GrossProfitBdt,
            money?.UnrealisedValueBdt,
            money?.EstimatedTotalProfitBdt,
            money?.EstimatedRoiPercent,
            money is { TotalAnimals: > 0 } ? decimal.Round(money.TotalCostBdt / money.TotalAnimals, 2, MidpointRounding.AwayFromZero) : null,
            m.HeadStart,
            m.HeadEnd,
            $"{m.AnimalsWeighed} / {m.AnimalsPresent}",
            m.WeightGainKg,
            m.AdgKgPerDay,
            m.FeedKg,
            m.FeedCostBdt,
            m.Fcr,
            m.FeedCostPerKgGainBdt,
            m.FeedCostPerHeadDayBdt,
            flags.Count == 0 ? "—" : string.Join("; ", flags));
    }
}
