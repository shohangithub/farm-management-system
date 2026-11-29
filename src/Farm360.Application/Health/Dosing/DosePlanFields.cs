using Farm360.Domain.Exceptions;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using FluentValidation;

namespace Farm360.Application.Health.Dosing;

/// <summary>One row of a dose table in requests and responses: <see cref="FromKg"/>–<see cref="ToKg"/> kg gets <see cref="Amount"/>.</summary>
public sealed record DoseBandDto(decimal FromKg, decimal ToKg, decimal Amount);

/// <summary>Turns the flat dose fields of a request (protocol step, medicine) into a <see cref="DosePlan"/> and back.</summary>
public static class DosePlanFields
{
    /// <summary>The band table of a request; null when it has no rows. Throws <see cref="DomainException"/> when rows overlap.</summary>
    public static DoseBandTable? Table(IReadOnlyList<DoseBandDto>? bands) =>
        bands is null || bands.Count == 0 ? null : DoseBandTable.Create(bands.Select(b => new DoseBand(b.FromKg, b.ToKg, b.Amount)));

    /// <summary>What is wrong with the rows (overlap, from &gt; to, no dose), or null when they are fine.</summary>
    public static string? BandsProblem(IReadOnlyList<DoseBandDto>? bands)
    {
        if (bands is null || bands.Count == 0)
            return null;
        try
        {
            _ = Table(bands);
            return null;
        }
        catch (DomainException ex)
        {
            return ex.Message;
        }
    }

    public static IReadOnlyList<DoseBandDto>? ToDtos(string? stored) =>
        DoseBandTable.Parse(stored)?.Bands.Select(b => new DoseBandDto(b.FromKg, b.ToKg, b.Amount)).ToList();

    /// <summary>
    /// A medicine's dose plan from its form: null method = no plan. A weight-based method whose
    /// numbers are missing is refused, so a half-filled plan is never saved as "no dose".
    /// </summary>
    public static DosePlan? MedicinePlan(DoseMethod? method, decimal? fixedAmount, decimal? amount, decimal? perKg, DoseRounding rounding,
        decimal? min, decimal? max, IReadOnlyList<DoseBandDto>? bands, string? unit) =>
        method switch
        {
            null => null,
            DoseMethod.Fixed => fixedAmount is > 0 ? DosePlan.Fixed(fixedAmount, unit) : null,
            DoseMethod.Linear => DosePlan.ByLinear(new WeightDoseRule(amount ?? 0, perKg ?? 0, rounding, min, max, unit)),
            DoseMethod.WeightBands => DosePlan.ByBands(Table(bands) ?? throw new DomainException("Add at least one row to the dose table."), unit),
            _ => throw new DomainException("A medicine's dose is a fixed amount, by weight, or a weight table."),
        };

    /// <summary>The band-table rules for a request's <c>DoseBands</c>: no overlap, from ≤ to, a dose above zero.</summary>
    public static IRuleBuilderOptionsConditions<T, IReadOnlyList<DoseBandDto>?> ValidBands<T>(this IRuleBuilder<T, IReadOnlyList<DoseBandDto>?> rule) =>
        rule.Custom((bands, context) =>
        {
            if (BandsProblem(bands) is { } problem)
                context.AddFailure(problem);
        });
}
