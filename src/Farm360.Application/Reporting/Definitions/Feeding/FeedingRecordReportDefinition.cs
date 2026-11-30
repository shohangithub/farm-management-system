using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Farm360.Application.Reporting.Abstractions;
using Farm360.Application.Reporting.Model;
using Farm360.Domain.Farms;
using Farm360.Domain.Farms.Repositories;
using Farm360.Domain.Feeding;
using Farm360.Domain.Feeding.Enums;
using Farm360.Domain.Feeding.Interfaces.Repositories;
using Farm360.Domain.Livestock.Repositories;

namespace Farm360.Application.Reporting.Definitions.Feeding;

/// <summary>
/// One ration given to one animal on one day, with its feeding status.
/// </summary>
/// <param name="Status">The feeding status in plain words ("Fed (confirmed)").</param>
/// <param name="WeightKg">Weight used for the ration that day; null when none was recorded.</param>
/// <param name="DryMatterKg">Null when the recipe has no dry-matter value.</param>
/// <param name="CrudeProteinGrams">Null when the recipe has no protein value.</param>
/// <param name="Notes">Why the amount was changed, for an adjusted feeding.</param>
public sealed record FeedingRecordReportRow(
    DateOnly Date,
    string AnimalTag,
    string Species,
    string Location,
    string RuleSetName,
    string FormulaName,
    string Status,
    decimal? WeightKg,
    decimal FeedKg,
    decimal DryMatterPercent,
    decimal? DryMatterKg,
    decimal CrudeProteinPercent,
    decimal? CrudeProteinGrams,
    decimal UnitCostBdt,
    decimal TotalCostBdt,
    string Notes,
    string Basis = "",
    int HeadCount = 1,
    string GroupKey = "",
    string GroupLabel = "",
    bool Fed = true);

/// <summary>
/// The Feeding Record — what each animal (or one chosen animal) was given each day, whether that
/// feeding was confirmed or only planned, how it was fed (its own ration or a share of a group's),
/// and the kg, dry matter, protein and cost in it. Replaces the Animal Feeding Report and the Daily
/// Feeding Record by Animal (their old codes open this one).
/// </summary>
/// <remarks>
/// Reads <c>AnimalFeedAllocation</c>, so it works for animals fed on their own plan as well as under a
/// batch, shed or pen plan.
/// </remarks>
public sealed class FeedingRecordReportDefinition : ReportDefinition<FeedingRecordReportRow>
{
    private readonly IAnimalFeedAllocationRepository _allocations;
    private readonly IDailyFeedingEntryRepository _entries;
    private readonly IAnimalRepository _animals;
    private readonly IFeedFormulaRepository _formulas;
    private readonly IFeedingRuleSetRepository _ruleSets;
    private readonly IAnimalFeedingPlanRepository _plans;
    private readonly IShedRepository _sheds;

    public FeedingRecordReportDefinition(
        IAnimalFeedAllocationRepository allocations,
        IDailyFeedingEntryRepository entries,
        IAnimalRepository animals,
        IFeedFormulaRepository formulas,
        IFeedingRuleSetRepository ruleSets,
        IAnimalFeedingPlanRepository plans,
        IShedRepository sheds)
    {
        _allocations = allocations;
        _entries = entries;
        _animals = animals;
        _formulas = formulas;
        _ruleSets = ruleSets;
        _plans = plans;
        _sheds = sheds;
    }

    public override string Key => "feeding.feeding-record";

    public override LocalizedText Title => new("Feeding Record", "খাওয়ানোর রেকর্ড");

    public override LocalizedText Question => new("What did the animals eat, and what did it cost?", "পশুরা কী খেয়েছে, আর তাতে কত খরচ হয়েছে?");

    public override LocalizedText WhenToUse => new(
        "To check that every feeding was given and confirmed, or to see one animal's daily feed and cost.",
        "সব খাওয়ানো দেওয়া ও নিশ্চিত হয়েছে কি না দেখতে, বা একটি পশুর দৈনিক খাদ্য ও খরচ দেখতে।");

    public override LocalizedText Description => new(
        "Day by day, for every animal or one: which recipe, confirmed or only planned, kg fed, dry matter, protein and cost — with a total per animal.",
        "দিনভিত্তিক, সব পশু বা একটি পশুর জন্য: কোন রেসিপি, নিশ্চিত না শুধু পরিকল্পিত, কত কেজি, শুষ্ক পদার্থ, প্রোটিন ও খরচ — প্রতিটি পশুর মোটসহ।");

    public override ReportCategory Category => ReportCategory.Feeding;

    public override int Order => 70;

    public override LocalizedText? EmptyMessage => new(
        "No feeding was recorded for these choices. Check the period, or generate today's feeding from the Feeding page.",
        "এই বাছাইয়ে কোনো খাওয়ানো লেখা নেই। সময়কাল দেখুন, বা খাদ্য পাতা থেকে আজকের খাওয়ানো তৈরি করুন।");

    protected override IReadOnlyList<ReportKpi<FeedingRecordReportRow>> Kpis =>
    [
        ReportKpi<FeedingRecordReportRow>.Number("Feed given", "খাওয়ানো খাদ্য", rows => rows.Where(r => r.Fed).Sum(r => r.FeedKg), 1, " kg", " কেজি"),
        ReportKpi<FeedingRecordReportRow>.Money("Feed cost", "খাদ্য খরচ", rows => rows.Where(r => r.Fed).Sum(r => r.TotalCostBdt)),
        ReportKpi<FeedingRecordReportRow>.Count("Animals fed", "খাওয়ানো পশু", rows => rows.Where(r => r.Fed).Select(r => r.AnimalTag).Distinct().Count()),
        ReportKpi<FeedingRecordReportRow>.Money("Cost per animal per day", "পশুপ্রতি দৈনিক খরচ", rows =>
        {
            var headDays = rows.Where(r => r.Fed).Select(r => (r.AnimalTag, r.Date)).Distinct().Count();
            return headDays == 0 ? null : rows.Where(r => r.Fed).Sum(r => r.TotalCostBdt) / headDays;
        }),
        ReportKpi<FeedingRecordReportRow>.Count("Not yet confirmed", "এখনো নিশ্চিত হয়নি", rows => rows.Count(r => !r.Fed)),
    ];

    public override PageSetup Page => PageSetup.A4Landscape;

    public override IReadOnlyList<ReportParameter> Parameters =>
    [
        ReportParameter.Farm(required: false),
        ReportParameter.DateRange(@default: "current-month"),
        ReportParameter.Select(
            "status",
            new LocalizedText("Feeding status", "খাওয়ানোর অবস্থা"),
            [
                new ReportSelectOption("all", new LocalizedText("All statuses", "সকল অবস্থা")),
                new ReportSelectOption("Confirmed", new LocalizedText("Fed (confirmed)", "খাওয়ানো হয়েছে (নিশ্চিত)")),
                new ReportSelectOption("Pending", new LocalizedText("Not yet confirmed", "এখনো নিশ্চিত হয়নি")),
                new ReportSelectOption("Adjusted", new LocalizedText("Fed (amount changed)", "খাওয়ানো হয়েছে (পরিমাণ পরিবর্তিত)")),
                new ReportSelectOption("Skipped", new LocalizedText("Skipped", "বাদ দেওয়া হয়েছে")),
            ],
            @default: "all"),
        ReportParameter.Animal(required: false),
        ReportParameter.Batch(required: false),
        ReportParameter.Shed(required: false)
    ];

    // Tag, species and shed are in the group band above each animal's rows, so they are not repeated
    // on every line; dry-matter % and protein % belong to the recipe and are folded into the kg/g.
    public override IReadOnlyList<ReportColumn<FeedingRecordReportRow>> Columns =>
    [
        ReportColumn<FeedingRecordReportRow>.Date("date", new LocalizedText("Date", "তারিখ"), r => r.Date, widthMm: 22f),
        ReportColumn<FeedingRecordReportRow>.Text("formula", new LocalizedText("Recipe (feed mix)", "রেসিপি (খাদ্য মিশ্রণ)"), r => r.FormulaName, width: 2.0f),
        ReportColumn<FeedingRecordReportRow>.Text("status", new LocalizedText("Confirmed or planned", "নিশ্চিত না পরিকল্পিত"), r => r.Status, width: 1.6f),
        ReportColumn<FeedingRecordReportRow>.Number("feed", new LocalizedText("Feed (kg)", "খাদ্য (কেজি)"), r => r.FeedKg, decimals: 2, widthMm: 18f, aggregate: ReportAggregate.Sum),
        ReportColumn<FeedingRecordReportRow>.Number("dmKg", new LocalizedText("Dry matter, DM (kg)", "শুষ্ক পদার্থ, DM (কেজি)"), r => r.DryMatterKg, decimals: 2, widthMm: 20f, aggregate: ReportAggregate.Sum),
        ReportColumn<FeedingRecordReportRow>.Number("cpGrams", new LocalizedText("Protein, CP (g)", "প্রোটিন, CP (গ্রাম)"), r => r.CrudeProteinGrams, decimals: 0, widthMm: 18f, aggregate: ReportAggregate.Sum),
        ReportColumn<FeedingRecordReportRow>.Money("cost", new LocalizedText("Cost (BDT)", "খরচ (টাকা)"), r => r.TotalCostBdt, widthMm: 22f, aggregate: ReportAggregate.Sum),
        ReportColumn<FeedingRecordReportRow>.Text("rule", new LocalizedText("Feed chart", "খাদ্য তালিকা"), r => r.RuleSetName, width: 1.8f).More(),
        ReportColumn<FeedingRecordReportRow>.Number("weight", new LocalizedText("Weight (kg)", "ওজন (কেজি)"), r => r.WeightKg, decimals: 1, widthMm: 18f).More(),
        ReportColumn<FeedingRecordReportRow>.Money("rate", new LocalizedText("Rate (BDT/kg)", "দর (টাকা/কেজি)"), r => r.UnitCostBdt, widthMm: 20f).More(),
        ReportColumn<FeedingRecordReportRow>.Text("basis", new LocalizedText("How it was fed", "কীভাবে খাওয়ানো হয়েছে"), r => r.Basis, width: 2.2f).More()
            .Explain("Its own ration, or its share of a shed, batch or pen ration divided among the animals sharing it.", "নিজস্ব রেশন, নাকি শেড, ব্যাচ বা পেনের রেশন থেকে ভাগীদার পশুদের মধ্যে ভাগ করা অংশ।"),
        ReportColumn<FeedingRecordReportRow>.WholeNumber("head", new LocalizedText("Animals sharing (head)", "ভাগীদার পশু (টি)"), r => r.HeadCount, widthMm: 16f).More(),
        ReportColumn<FeedingRecordReportRow>.Text("notes", new LocalizedText("Reason for change", "পরিবর্তনের কারণ"), r => r.Notes, width: 1.6f).More(),
    ];

    /// <summary>All animals: a band per animal. One animal: a band per month.</summary>
    protected override ReportGroup<FeedingRecordReportRow>? GroupFor(ReportContext context) =>
        ReportGroup<FeedingRecordReportRow>.By(r => r.GroupKey, r => r.GroupLabel);

    public override LocalizedText? GrandTotalLabel => new("Total for all animals shown", "দেখানো সব পশুর মোট");

    public override IReadOnlyList<LocalizedText> Notes =>
    [
        new("Rows are grouped by animal (or, for one animal, by month); each row is one ration given on one day, with a sub-total for each group.",
            "সারিগুলো পশু অনুযায়ী (একটি পশু বাছলে মাস অনুযায়ী) সাজানো; প্রতিটি সারি একদিনের একটি রেশন, প্রতিটি দলের নিচে উপ-মোট আছে।"),
        new("\"Not yet confirmed\" means the feeding was planned but nobody has confirmed it was given; only confirmed or changed feedings count as fed.",
            "\"এখনো নিশ্চিত হয়নি\" মানে খাওয়ানোর পরিকল্পনা ছিল কিন্তু কেউ নিশ্চিত করেনি; শুধু নিশ্চিত বা পরিবর্তিত খাওয়ানোই খাওয়ানো হিসেবে ধরা হয়।"),
        new("Dry matter (kg) = feed × the recipe's dry-matter %; Protein (g) = feed × the recipe's protein %. Blank means the recipe has no nutrition values.",
            "শুষ্ক পদার্থ (কেজি) = খাদ্য × রেসিপির শুষ্ক পদার্থ %; প্রোটিন (গ্রাম) = খাদ্য × রেসিপির প্রোটিন %। ফাঁকা মানে রেসিপিতে পুষ্টির তথ্য নেই।"),
        new("Cost (BDT) = Feed (kg) × Rate (BDT/kg).",
            "খরচ (টাকা) = খাদ্য (কেজি) × দর (টাকা/কেজি)।"),
        new("Sold or dead animals show the date they left beside the tag, and appear only for days they were on the farm or were actually fed.",
            "বিক্রি হওয়া বা মৃত পশুর ট্যাগের পাশে খামার ছাড়ার তারিখ থাকে; শুধু খামারে থাকা বা সত্যিই খাওয়ানো দিনগুলো দেখানো হয়।"),
    ];

    public override async Task<string?> ResolveSubjectAsync(ReportContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var language = context.Language;
        var parts = new List<string> { FeedReportText.Period(context.Range("period")) };

        var shedId = context.IdOrNull("shedId");
        if (shedId.HasValue)
        {
            var shed = await _sheds.GetByIdAsync(context.TenantId, shedId.Value, cancellationToken).ConfigureAwait(false);
            if (shed is not null)
            {
                parts.Add(new LocalizedText("Shed: ", "শেড: ").For(language) + ShedLabel(shed));
            }
        }

        var animalId = context.IdOrNull("animalId");
        if (animalId.HasValue)
        {
            var animal = await _animals.GetByIdAsync(animalId.Value, cancellationToken).ConfigureAwait(false);
            if (animal is not null)
            {
                parts.Add(new LocalizedText("Tag ", "ট্যাগ ").For(language) + AnimalLabels.Tag(animal, context));
            }
        }

        var status = context.Text("status", "all");
        if (Enum.TryParse<DailyFeedingEntryStatus>(status, ignoreCase: true, out var parsed))
        {
            parts.Add(FeedReportText.FeedingStatus(parsed).For(language));
        }

        return string.Join(" · ", parts);
    }

    protected override async Task<IReadOnlyList<FeedingRecordReportRow>> FetchAsync(
        ReportContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var animalId = context.IdOrNull("animalId");
        var farmId = await FarmOfAsync(context, animalId, cancellationToken).ConfigureAwait(false);
        var period = context.Range("period");
        var statusFilter = context.Text("status", "all");
        var batchId = context.IdOrNull("batchId");
        var shedId = context.IdOrNull("shedId");
        var language = context.Language;

        var allocations = await _allocations
            .GetByFarmAsync(farmId, period.From, period.To, animalId, batchId, shedId, cancellationToken)
            .ConfigureAwait(false);

        if (allocations.Count == 0)
        {
            return [];
        }

        // Pre-load distinct animals in bulk
        var animalIds = allocations.Select(a => a.AnimalId).Distinct().ToList();
        var animalsList = await _animals.GetByIdsAsync(animalIds, cancellationToken).ConfigureAwait(false);
        var animalsMap = animalsList.ToDictionary(a => a.Id);

        // Pre-load distinct daily feeding entries in bulk to read workflow status
        var entryIds = allocations.Select(a => a.DailyFeedingEntryId).Distinct().ToList();
        var entriesList = await _entries.GetByIdsAsync(entryIds, cancellationToken).ConfigureAwait(false);
        var entriesMap = entriesList.ToDictionary(e => e.Id);

        // Pre-load distinct formulas for nutrition profile
        var formulaIds = allocations.Select(a => a.FormulaId).Distinct().ToList();
        var formulasMap = new Dictionary<Guid, FeedFormula?>();
        foreach (var fid in formulaIds)
        {
            formulasMap[fid] = await _formulas.GetByIdAsync(fid, cancellationToken).ConfigureAwait(false);
        }

        // Pre-load plans & rule sets
        var planIds = allocations.Select(a => a.FeedingPlanId).Distinct().ToList();
        var plansList = await _plans.GetByIdsAsync(planIds, cancellationToken).ConfigureAwait(false);
        var plansMap = plansList.ToDictionary(p => p.Id);

        var ruleSetIds = plansList.Select(p => p.FeedingRuleSetId).Distinct().ToList();
        var ruleSetsMap = new Dictionary<Guid, FeedingRuleSet?>();
        foreach (var rid in ruleSetIds)
        {
            ruleSetsMap[rid] = await _ruleSets.GetByIdAsync(rid, cancellationToken).ConfigureAwait(false);
        }

        // Pre-load sheds for human-readable location
        var shedsList = await _sheds.GetAllByFarmAsync(context.TenantId, farmId, cancellationToken).ConfigureAwait(false);
        var shedsMap = shedsList.ToDictionary(s => s.Id);

        var notRecorded = FeedReportText.NotRecorded.For(language);
        var noShed = new LocalizedText("none", "নেই").For(language);
        var unknownAnimal = new LocalizedText("Unknown animal", "অজানা পশু").For(language);

        var rows = new List<FeedingRecordReportRow>(allocations.Count);

        foreach (var a in allocations)
        {
            if (!entriesMap.TryGetValue(a.DailyFeedingEntryId, out var entry) || entry == null)
            {
                // Skip orphaned allocations that no longer map to an active daily feeding entry
                continue;
            }

            var statusStr = entry.Status.ToString();

            if (!string.Equals(statusFilter, "all", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(statusFilter, statusStr, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            animalsMap.TryGetValue(a.AnimalId, out var animal);

            // Not on the farm that day (sold/died before or on it) and not actually fed: not part
            // of the day's workflow.
            if (animal is not null && !animal.IsOnFarmOn(a.EntryDate)
                && entry.Status is not (DailyFeedingEntryStatus.Confirmed or DailyFeedingEntryStatus.Adjusted))
            {
                continue;
            }

            formulasMap.TryGetValue(a.FormulaId, out var formula);
            plansMap.TryGetValue(a.FeedingPlanId, out var plan);

            FeedingRuleSet? ruleSet = null;
            if (plan != null)
            {
                ruleSetsMap.TryGetValue(plan.FeedingRuleSetId, out ruleSet);
            }

            string tag = animal is null ? unknownAnimal : AnimalLabels.Tag(animal, context);
            string species = animal is null ? notRecorded : FeedReportText.Species(animal.Species).For(language);

            string location = noShed;
            if (a.ShedId is { } targetShedId && shedsMap.TryGetValue(targetShedId, out var shed))
            {
                location = ShedLabel(shed);
            }

            string ruleName = ruleSet?.Name ?? notRecorded;
            string formulaName = formula?.Title ?? notRecorded;

            // Nutrition values from FeedFormula. A recipe without them gives a blank, not a 0 that
            // reads like "no protein in this feed".
            decimal dmPct = formula?.NutritionalProfile.DryMatterPercentage ?? 0m;
            decimal cpPct = formula?.NutritionalProfile.CrudeProteinPercentage ?? 0m;

            decimal feedKg = a.AllocatedKg;
            decimal? dmKg = dmPct > 0 ? Math.Round(feedKg * (dmPct / 100m), 2) : null;
            decimal? cpGrams = cpPct > 0 ? Math.Round(feedKg * (cpPct / 100m) * 1000m, 0) : null;

            decimal? weight = a.WeightAtAllocationKg > 0 ? a.WeightAtAllocationKg : animal?.LatestWeightKg;

            rows.Add(new FeedingRecordReportRow(
                Date: a.EntryDate,
                AnimalTag: tag,
                Species: species,
                Location: location,
                RuleSetName: ruleName,
                FormulaName: formulaName,
                Status: FeedReportText.FeedingStatus(entry.Status).For(language),
                WeightKg: weight is > 0m ? weight : null,
                FeedKg: feedKg,
                DryMatterPercent: dmPct,
                DryMatterKg: dmKg,
                CrudeProteinPercent: cpPct,
                CrudeProteinGrams: cpGrams,
                UnitCostBdt: a.UnitCostBdtPerKg,
                TotalCostBdt: a.AllocatedCostBdt,
                Notes: entry.AdjustmentReason ?? string.Empty,
                Basis: DescribeBasis(a).For(language),
                HeadCount: a.HeadCountAtAllocation,
                GroupKey: animalId is null ? tag : a.EntryDate.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                GroupLabel: animalId is null
                    ? new LocalizedText($"Animal: {tag} · {species} · Shed: {location}", $"পশু: {tag} · {species} · শেড: {location}").For(language)
                    : FeedReportText.Month(a.EntryDate).For(language),
                Fed: entry.Status is DailyFeedingEntryStatus.Confirmed or DailyFeedingEntryStatus.Adjusted));
        }

        return rows
            .OrderBy(r => r.GroupKey, StringComparer.Ordinal)
            .ThenBy(r => r.Date)
            .ThenBy(r => r.FormulaName, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The chosen farm, or the chosen animal's farm when only an animal was given (an old animal-page link).</summary>
    private async Task<Guid> FarmOfAsync(ReportContext context, Guid? animalId, CancellationToken cancellationToken)
    {
        if (context.IdOrNull("farmId") is { } farmId)
        {
            return farmId;
        }

        if (animalId is { } id && await _animals.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } animal)
        {
            return animal.FarmId;
        }

        return context.FarmId();
    }

    /// <summary>
    /// Says plainly whether a figure was this animal's own ration or a share of a group's feed,
    /// and by what rule — an apportioned cost should never look like a measured one.
    /// </summary>
    private static LocalizedText DescribeBasis(AnimalFeedAllocation a)
    {
        if (a.Origin == FeedAllocationOrigin.IndividualPlan)
        {
            return new LocalizedText("Own ration", "নিজস্ব রেশন");
        }

        var method = a.Method switch
        {
            Domain.BusinessRules.FeedAllocationMethod.MetabolicWeight => new LocalizedText("by metabolic weight", "বিপাকীয় ওজন অনুযায়ী"),
            Domain.BusinessRules.FeedAllocationMethod.LiveWeight => new LocalizedText("by body weight", "দেহের ওজন অনুযায়ী"),
            _ => new LocalizedText("equal split", "সমান ভাগে"),
        };

        var later = a.IsBackfilled ? new LocalizedText(", filled in later", ", পরে যোগ করা") : new LocalizedText(string.Empty, string.Empty);

        return new LocalizedText(
            $"Share of group feed ({method.En}{later.En})",
            $"দলের খাদ্যের অংশ ({method.Bn}{later.Bn})");
    }

    /// <summary>"A", or "A – Fattening shed" when the shed has a name as well as a number.</summary>
    private static string ShedLabel(Shed shed) =>
        string.IsNullOrWhiteSpace(shed.ShedName) || string.Equals(shed.ShedName, shed.ShedNumber, StringComparison.OrdinalIgnoreCase)
            ? shed.ShedNumber
            : $"{shed.ShedNumber} – {shed.ShedName}";
}
