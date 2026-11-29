using System.Globalization;
using Farm360.Domain.Exceptions;
using Farm360.Domain.Health.Enums;

namespace Farm360.Domain.Health;

/// <summary>One row of a leaflet's dose table: an animal of <see cref="FromKg"/>–<see cref="ToKg"/> kg gets <see cref="Amount"/> (¼ = 0.25).</summary>
public sealed record DoseBand(decimal FromKg, decimal ToKg, decimal Amount);

/// <summary>
/// A dose table by body weight, as printed on a medicine leaflet (21–40 kg ¼ bolus, 41–75 kg ½, …).
/// Rows are kept in weight order and may not overlap. A weight in the 1 kg gap between two printed
/// rows (40.5 kg between "21–40" and "41–75") takes the heavier row, as the leaflet means "up to 40 kg";
/// a weight below the first row or above the last has no dose (enter it by hand).
/// </summary>
public sealed class DoseBandTable : IEquatable<DoseBandTable>
{
    public const int MaxBands = 20;

    /// <summary>Longest stored form (<see cref="Serialize"/>); the database column holds this many characters.</summary>
    public const int MaxStoredLength = 1000;

    private readonly List<DoseBand> _bands;

    private DoseBandTable(List<DoseBand> bands)
    {
        _bands = bands;
    }

    public IReadOnlyList<DoseBand> Bands => _bands;

    public decimal MinKg => _bands[0].FromKg;
    public decimal MaxKg => _bands[^1].ToKg;

    /// <summary>A validated table: at least one row, from ≤ to, a dose above zero and no two rows overlapping.</summary>
    public static DoseBandTable Create(IEnumerable<DoseBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        var rows = bands.ToList();
        if (rows.Count == 0)
            throw new DomainException("Add at least one row to the dose table.");
        if (rows.Count > MaxBands)
            throw new DomainException($"A dose table can have up to {MaxBands} rows.");

        foreach (var row in rows)
        {
            if (row.FromKg < 0 || row.ToKg <= 0)
                throw new DomainException("The weights in the dose table must be above zero.");
            if (row.FromKg > row.ToKg)
                throw new DomainException($"In the dose table, {Kg(row.FromKg)} kg is more than {Kg(row.ToKg)} kg. Put the lighter weight first.");
            if (row.Amount <= 0)
                throw new DomainException($"Give the dose for {Kg(row.FromKg)}–{Kg(row.ToKg)} kg.");
        }

        var ordered = rows.OrderBy(r => r.FromKg).ThenBy(r => r.ToKg).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            var previous = ordered[i - 1];
            var current = ordered[i];
            if (current.FromKg <= previous.ToKg)
                throw new DomainException(
                    $"The dose table rows {Kg(previous.FromKg)}–{Kg(previous.ToKg)} kg and {Kg(current.FromKg)}–{Kg(current.ToKg)} kg overlap.");
        }

        return new DoseBandTable(ordered);
    }

    /// <summary>The row for an animal of <paramref name="weightKg"/> kg; null when the weight is outside the table.</summary>
    public DoseBand? Find(decimal weightKg)
    {
        if (weightKg <= 0)
            return null;

        for (var i = 0; i < _bands.Count; i++)
        {
            var band = _bands[i];
            if (weightKg >= band.FromKg && weightKg <= band.ToKg)
                return band;

            // Between the previous row and this one: a printed 1 kg gap ("…–40", "41–…") belongs to this row.
            if (i > 0 && weightKg > _bands[i - 1].ToKg && weightKg < band.FromKg)
                return band.FromKg - _bands[i - 1].ToKg <= 1m ? band : null;
        }

        return null;
    }

    /// <summary>Compact invariant text for one database column: <c>21-40:0.25;41-75:0.5</c>.</summary>
    public string Serialize() =>
        string.Join(';', _bands.Select(b => string.Create(CultureInfo.InvariantCulture, $"{b.FromKg:0.####}-{b.ToKg:0.####}:{b.Amount:0.####}")));

    /// <summary>The table stored by <see cref="Serialize"/>; null for an empty column.</summary>
    public static DoseBandTable? Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;

        var rows = new List<DoseBand>();
        foreach (var part in stored.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            var dash = part.IndexOf('-', 1);
            if (colon < 0 || dash < 0 || dash > colon)
                throw new FormatException($"Dose table row '{part}' is not in the form from-to:dose.");

            rows.Add(new DoseBand(
                decimal.Parse(part[..dash], NumberStyles.Number, CultureInfo.InvariantCulture),
                decimal.Parse(part[(dash + 1)..colon], NumberStyles.Number, CultureInfo.InvariantCulture),
                decimal.Parse(part[(colon + 1)..], NumberStyles.Number, CultureInfo.InvariantCulture)));
        }

        return rows.Count == 0 ? null : new DoseBandTable(rows.OrderBy(r => r.FromKg).ToList());
    }

    public bool Equals(DoseBandTable? other) => other is not null && Serialize() == other.Serialize();
    public override bool Equals(object? obj) => Equals(obj as DoseBandTable);
    public override int GetHashCode() => Serialize().GetHashCode(StringComparison.Ordinal);

    private static string Kg(decimal kg) => kg.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>The dose one animal gets, and how it was worked out.</summary>
/// <param name="Quantity">The dose in the plan's unit; null when it must be entered by hand.</param>
/// <param name="WeightKg">The weight it was worked out from (weight-based doses only).</param>
/// <param name="WeightEstimated">True when the weight is an estimate (the animal was never weighed).</param>
/// <param name="TableMinKg">Lightest weight of the dose table (out-of-range messages).</param>
/// <param name="TableMaxKg">Heaviest weight of the dose table.</param>
public sealed record DoseResolution(
    DoseStatus Status,
    decimal? Quantity,
    string? Unit,
    decimal? WeightKg = null,
    bool WeightEstimated = false,
    decimal? TableMinKg = null,
    decimal? TableMaxKg = null)
{
    /// <summary>The dose cannot be worked out: weigh the animal or set the dose by hand.</summary>
    public bool NeedsManualDose => Status is DoseStatus.NoWeight or DoseStatus.OutOfRange;

    public bool IsWeightBased => Status is DoseStatus.ByWeight or DoseStatus.NoWeight or DoseStatus.OutOfRange;
}

/// <summary>
/// How much of a medicine one animal gets: a fixed amount, a linear rule by weight
/// (<see cref="WeightDoseRule"/>) or a leaflet's weight-band table (<see cref="DoseBandTable"/>).
/// <see cref="Resolve"/> is the one place a dose is worked out for an animal.
/// </summary>
public sealed record DosePlan
{
    private DosePlan(DoseMethod method, decimal? fixedAmount, WeightDoseRule? linear, DoseBandTable? bands, string? unit)
    {
        Method = method;
        FixedAmount = fixedAmount;
        Linear = linear;
        Bands = bands;
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
    }

    /// <summary><see cref="DoseMethod.Fixed"/>, <see cref="DoseMethod.Linear"/> or <see cref="DoseMethod.WeightBands"/>.</summary>
    public DoseMethod Method { get; }
    public decimal? FixedAmount { get; }
    public WeightDoseRule? Linear { get; }
    public DoseBandTable? Bands { get; }

    /// <summary>A label for the dose ("bolus", "টি", "ml"); null = the stock unit.</summary>
    public string? Unit { get; }

    public bool IsWeightBased => Method is DoseMethod.Linear or DoseMethod.WeightBands;

    public static DosePlan Fixed(decimal? amount, string? unit = null)
    {
        if (amount is < 0)
            throw new DomainException("The dose cannot be negative.");
        return new DosePlan(DoseMethod.Fixed, amount is > 0 ? amount : null, null, null, unit);
    }

    public static DosePlan ByLinear(WeightDoseRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new DosePlan(DoseMethod.Linear, null, rule, null, rule.Unit);
    }

    public static DosePlan ByBands(DoseBandTable table, string? unit)
    {
        ArgumentNullException.ThrowIfNull(table);
        return new DosePlan(DoseMethod.WeightBands, null, null, table, unit);
    }

    /// <summary>
    /// A plan from stored columns (protocol step, scheduled task or medicine). Null when
    /// <paramref name="method"/> is null, or names a weight-based method whose numbers are missing.
    /// </summary>
    public static DosePlan? From(DoseMethod? method, decimal? fixedAmount, WeightDoseRule? linear, string? bands, string? unit) =>
        method switch
        {
            DoseMethod.Fixed => Fixed(fixedAmount, unit),
            DoseMethod.Linear when linear is not null => ByLinear(linear),
            DoseMethod.WeightBands when DoseBandTable.Parse(bands) is { } table => ByBands(table, unit),
            _ => null,
        };

    /// <summary>
    /// The dose for an animal weighing <paramref name="weightKg"/> kg (null = never weighed;
    /// <paramref name="estimated"/> = the weight is a guess and is flagged). A weight-based plan with no
    /// weight, or a weight outside the dose table, gives no quantity and says why — never a silent zero.
    /// </summary>
    public DoseResolution Resolve(decimal? weightKg, bool estimated = false)
    {
        if (Method == DoseMethod.Fixed)
            return FixedAmount is { } amount
                ? new DoseResolution(DoseStatus.Fixed, amount, Unit)
                : new DoseResolution(DoseStatus.NotSet, null, Unit);

        if (weightKg is not > 0)
            return new DoseResolution(DoseStatus.NoWeight, null, Unit, null, false, Bands?.MinKg, Bands?.MaxKg);

        var kg = weightKg.Value;
        if (Method == DoseMethod.Linear)
            return new DoseResolution(DoseStatus.ByWeight, Linear!.DoseFor(kg), Unit, kg, estimated);

        var band = Bands!.Find(kg);
        return band is null
            ? new DoseResolution(DoseStatus.OutOfRange, null, Unit, kg, estimated, Bands.MinKg, Bands.MaxKg)
            : new DoseResolution(DoseStatus.ByWeight, band.Amount, Unit, kg, estimated, Bands.MinKg, Bands.MaxKg);
    }
}

/// <summary>A medicine's withdrawal periods: days after the last dose before its meat / milk may be used or sold.</summary>
public readonly record struct WithdrawalDays(int MeatDays, int MilkDays)
{
    public static WithdrawalDays None => default;

    public bool Any => MeatDays > 0 || MilkDays > 0;

    /// <summary>The days a step or task gives, else the medicine's, else none.</summary>
    public static WithdrawalDays Resolve(int? ownMeat, int? ownMilk, int? medicineMeat, int? medicineMilk) =>
        new(Math.Max(0, ownMeat ?? medicineMeat ?? 0), Math.Max(0, ownMilk ?? medicineMilk ?? 0));

    /// <summary>First day the meat is safe after a dose on <paramref name="lastDose"/>; null when the medicine has no meat withdrawal.</summary>
    public DateOnly? MeatSafeFrom(DateOnly lastDose) => MeatDays > 0 ? lastDose.AddDays(MeatDays) : null;

    public DateOnly? MilkSafeFrom(DateOnly lastDose) => MilkDays > 0 ? lastDose.AddDays(MilkDays) : null;

    public static void Validate(int? meatDays, int? milkDays)
    {
        if (meatDays is < 0 or > 3650 || milkDays is < 0 or > 3650)
            throw new DomainException("Withdrawal days must be between 0 and 3650.");
    }
}
