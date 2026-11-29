using Farm360.Application.Common.Interfaces;
using FluentValidation;
using MediatR;

namespace Farm360.Application.Health.Withdrawals;

/// <summary>Where a withdrawal comes from: a treatment logged by hand, or a protocol / deworming task that was given.</summary>
public enum WithdrawalSource
{
    Treatment = 1,
    HealthTask = 2,
}

/// <summary>
/// One medicine given to an animal with a withdrawal period (read model).
/// </summary>
/// <param name="GivenOn">The day it was given (a treatment's start date).</param>
/// <param name="LastDoseDate">The last dose; null while a treatment course runs with no end date.</param>
/// <param name="Ongoing">A course still running with no end date: withheld until it ends.</param>
/// <param name="MeatSafeFrom">First day the meat is safe; null = no meat withdrawal (or still ongoing).</param>
/// <param name="MilkSafeFrom">First day the milk is safe; null = no milk withdrawal (or still ongoing).</param>
public sealed record WithdrawalRecord(
    Guid AnimalId,
    string AnimalTag,
    WithdrawalSource Source,
    Guid RecordId,
    string Medicine,
    DateOnly GivenOn,
    DateOnly? LastDoseDate,
    bool Ongoing,
    int MeatDays,
    int MilkDays,
    DateOnly? MeatSafeFrom,
    DateOnly? MilkSafeFrom,
    decimal? Dose = null,
    string? DoseUnit = null);

/// <summary>Reads medicine records with a withdrawal period. Implemented in Persistence.</summary>
public interface IWithdrawalRecordSource
{
    /// <summary>
    /// Records given on or before <paramref name="asOf"/> whose meat or milk is not safe yet on that
    /// day (or whose course is still running), for the given animals.
    /// </summary>
    Task<IReadOnlyList<WithdrawalRecord>> GetActiveForAnimalsAsync(IReadOnlyCollection<Guid> animalIds, DateOnly asOf, CancellationToken cancellationToken = default);

    /// <summary>As <see cref="GetActiveForAnimalsAsync"/>, for every animal still on the farm.</summary>
    Task<IReadOnlyList<WithdrawalRecord>> GetActiveForFarmAsync(Guid farmId, DateOnly asOf, CancellationToken cancellationToken = default);

    /// <summary>Doses given by protocol / deworming tasks on the farm's animals between the dates (inclusive) that carry a withdrawal.</summary>
    Task<IReadOnlyList<WithdrawalRecord>> GetTaskDosesGivenBetweenAsync(Guid farmId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

/// <summary>
/// An animal's medicine withdrawal on a day: the first day its meat and its milk are safe again,
/// the latest over every medicine it is still withheld for.
/// </summary>
/// <param name="MeatSafeFrom">Meat is not safe before this day; null with <see cref="MeatUntilTreatmentEnds"/> = until the course ends.</param>
/// <param name="MeatUntilTreatmentEnds">A treatment course with a meat withdrawal is still running.</param>
public sealed record AnimalWithdrawalStatus(
    Guid AnimalId,
    string AnimalTag,
    DateOnly? MeatSafeFrom,
    string? MeatMedicine,
    bool MeatUntilTreatmentEnds,
    DateOnly? MilkSafeFrom,
    string? MilkMedicine,
    bool MilkUntilTreatmentEnds,
    IReadOnlyList<WithdrawalRecord> Records)
{
    public bool MeatWithheld => MeatUntilTreatmentEnds || MeatSafeFrom is not null;
    public bool MilkWithheld => MilkUntilTreatmentEnds || MilkSafeFrom is not null;

    /// <summary>
    /// Folds an animal's records into its status on <paramref name="asOf"/>: for meat and for milk,
    /// the latest safe date over every record still running that day. Null when nothing is withheld.
    /// </summary>
    public static AnimalWithdrawalStatus? Evaluate(Guid animalId, string animalTag, IEnumerable<WithdrawalRecord> records, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(records);
        DateOnly? meat = null, milk = null;
        string? meatMedicine = null, milkMedicine = null;
        bool meatOngoing = false, milkOngoing = false;
        var counted = new List<WithdrawalRecord>();

        foreach (var r in records.Where(r => r.AnimalId == animalId && r.GivenOn <= asOf))
        {
            var used = false;
            if (r.MeatDays > 0)
            {
                if (r.Ongoing)
                {
                    meatOngoing = true;
                    meatMedicine ??= r.Medicine;
                    used = true;
                }
                else if (r.MeatSafeFrom is { } m && m > asOf)
                {
                    if (meat is null || m > meat) { meat = m; if (!meatOngoing) meatMedicine = r.Medicine; }
                    used = true;
                }
            }

            if (r.MilkDays > 0)
            {
                if (r.Ongoing)
                {
                    milkOngoing = true;
                    milkMedicine ??= r.Medicine;
                    used = true;
                }
                else if (r.MilkSafeFrom is { } k && k > asOf)
                {
                    if (milk is null || k > milk) { milk = k; if (!milkOngoing) milkMedicine = r.Medicine; }
                    used = true;
                }
            }

            if (used) counted.Add(r);
        }

        if (counted.Count == 0)
            return null;

        return new AnimalWithdrawalStatus(animalId, animalTag, meat, meatMedicine, meatOngoing, milk, milkMedicine, milkOngoing,
            counted.OrderByDescending(r => r.MeatSafeFrom ?? r.MilkSafeFrom ?? DateOnly.MaxValue).ToList());
    }
}

/// <summary>Withdrawal status of animals, from treatments and given health tasks alike.</summary>
public interface IWithdrawalStatusService
{
    /// <summary>The status of each animal that is withheld on <paramref name="asOf"/>; animals that are clear are left out.</summary>
    Task<IReadOnlyDictionary<Guid, AnimalWithdrawalStatus>> ForAnimalsAsync(IReadOnlyCollection<Guid> animalIds, DateOnly asOf, CancellationToken cancellationToken = default);

    /// <summary>Every on-farm animal withheld on <paramref name="asOf"/>.</summary>
    Task<IReadOnlyList<AnimalWithdrawalStatus>> ForFarmAsync(Guid farmId, DateOnly asOf, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refuses selling or slaughtering for meat on <paramref name="date"/> while the animal's meat is not
    /// safe yet, unless the user confirmed it (<paramref name="confirmed"/>). Not a hard block: the
    /// owner may go ahead after being told (e.g. sold live to another farm).
    /// </summary>
    Task EnsureMeatSafeOrConfirmedAsync(Guid animalId, string animalTag, DateOnly date, bool confirmed, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IWithdrawalStatusService"/>
public sealed class WithdrawalStatusService(IWithdrawalRecordSource source) : IWithdrawalStatusService
{
    public async Task<IReadOnlyDictionary<Guid, AnimalWithdrawalStatus>> ForAnimalsAsync(IReadOnlyCollection<Guid> animalIds, DateOnly asOf, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(animalIds);
        if (animalIds.Count == 0)
            return new Dictionary<Guid, AnimalWithdrawalStatus>();

        var records = await source.GetActiveForAnimalsAsync(animalIds, asOf, cancellationToken).ConfigureAwait(false);
        return Fold(records, asOf).ToDictionary(s => s.AnimalId);
    }

    public async Task<IReadOnlyList<AnimalWithdrawalStatus>> ForFarmAsync(Guid farmId, DateOnly asOf, CancellationToken cancellationToken = default)
    {
        var records = await source.GetActiveForFarmAsync(farmId, asOf, cancellationToken).ConfigureAwait(false);
        return Fold(records, asOf)
            .OrderBy(s => s.MeatUntilTreatmentEnds ? DateOnly.MaxValue : s.MeatSafeFrom ?? s.MilkSafeFrom ?? DateOnly.MaxValue)
            .ThenBy(s => s.AnimalTag, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task EnsureMeatSafeOrConfirmedAsync(Guid animalId, string animalTag, DateOnly date, bool confirmed, CancellationToken cancellationToken = default)
    {
        if (confirmed)
            return;

        var status = (await ForAnimalsAsync([animalId], date, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(animalId);
        if (status is null || !status.MeatWithheld)
            return;

        throw new Farm360.Domain.Exceptions.ConfirmationRequiredException(
            Farm360.Domain.Exceptions.ConfirmationRequiredException.MeatWithdrawal,
            status.MeatUntilTreatmentEnds
                ? $"{animalTag} is still on {status.MeatMedicine}, so its meat is not safe yet. Finish the treatment first, or confirm the sale anyway."
                : $"{animalTag} is in the meat withdrawal period of {status.MeatMedicine} until {status.MeatSafeFrom!.Value.AddDays(-1):dd MMM yyyy}. Sell on or after {status.MeatSafeFrom.Value:dd MMM yyyy}, or confirm the sale anyway.");
    }

    private static IEnumerable<AnimalWithdrawalStatus> Fold(IReadOnlyList<WithdrawalRecord> records, DateOnly asOf) =>
        records.GroupBy(r => r.AnimalId)
            .Select(g => AnimalWithdrawalStatus.Evaluate(g.Key, g.First().AnimalTag, g, asOf))
            .Where(s => s is not null)
            .Select(s => s!);
}

// ── Queries ──────────────────────────────────────────────────────────────────

public sealed record WithdrawalRecordDto(
    string Source,
    Guid RecordId,
    string Medicine,
    DateOnly GivenOn,
    DateOnly? LastDoseDate,
    bool Ongoing,
    int MeatDays,
    int MilkDays,
    DateOnly? MeatSafeFrom,
    DateOnly? MilkSafeFrom);

/// <summary>An animal's withdrawal for the badge: "safe for meat from …", "safe for milk from …".</summary>
public sealed record AnimalWithdrawalDto(
    Guid AnimalId,
    string AnimalTag,
    DateOnly AsOf,
    bool MeatWithheld,
    DateOnly? MeatSafeFrom,
    string? MeatMedicine,
    bool MeatUntilTreatmentEnds,
    bool MilkWithheld,
    DateOnly? MilkSafeFrom,
    string? MilkMedicine,
    bool MilkUntilTreatmentEnds,
    IReadOnlyList<WithdrawalRecordDto> Records)
{
    public static AnimalWithdrawalDto From(AnimalWithdrawalStatus s, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new AnimalWithdrawalDto(s.AnimalId, s.AnimalTag, asOf, s.MeatWithheld, s.MeatSafeFrom, s.MeatMedicine, s.MeatUntilTreatmentEnds,
            s.MilkWithheld, s.MilkSafeFrom, s.MilkMedicine, s.MilkUntilTreatmentEnds,
            s.Records.Select(r => new WithdrawalRecordDto(r.Source == WithdrawalSource.Treatment ? "treatment" : "task", r.RecordId, r.Medicine,
                r.GivenOn, r.LastDoseDate, r.Ongoing, r.MeatDays, r.MilkDays, r.MeatSafeFrom, r.MilkSafeFrom)).ToList());
    }

    public static AnimalWithdrawalDto Clear(Guid animalId, string tag, DateOnly asOf) =>
        new(animalId, tag, asOf, false, null, null, false, false, null, null, false, []);
}

/// <summary>
/// One animal's withdrawal on <paramref name="AsOf"/> (default: the farm's today). Always returns a
/// row; a clear animal has nothing withheld.
/// </summary>
public sealed record GetAnimalWithdrawalQuery(Guid AnimalId, DateOnly? AsOf = null) : IRequest<AnimalWithdrawalDto>;

public sealed class GetAnimalWithdrawalQueryValidator : AbstractValidator<GetAnimalWithdrawalQuery>
{
    public GetAnimalWithdrawalQueryValidator()
    {
        RuleFor(q => q.AnimalId).NotEmpty();
    }
}

internal sealed class GetAnimalWithdrawalQueryHandler(
    IWithdrawalStatusService withdrawals,
    Farm360.Domain.Livestock.Repositories.IAnimalRepository animals,
    IFarmAccessService farmAccess,
    IFarmClock? clock = null) : IRequestHandler<GetAnimalWithdrawalQuery, AnimalWithdrawalDto>
{
    private readonly IFarmClock _clock = clock ?? Farm360.Application.Common.Time.FarmClock.System;

    public async Task<AnimalWithdrawalDto> Handle(GetAnimalWithdrawalQuery request, CancellationToken cancellationToken)
    {
        if (!await farmAccess.CanAccessAnimalAsync(request.AnimalId, cancellationToken).ConfigureAwait(false))
            throw new Farm360.Application.Common.Exceptions.ForbiddenAccessException("You do not have access to this animal.");

        var animal = await animals.GetByIdAsync(request.AnimalId, cancellationToken).ConfigureAwait(false)
            ?? throw new Farm360.Application.Common.Exceptions.NotFoundException(nameof(Farm360.Domain.Livestock.Animal), request.AnimalId);
        var asOf = request.AsOf ?? _clock.TodayForFarm(animal.TenantId, animal.FarmId);

        var status = (await withdrawals.ForAnimalsAsync([animal.Id], asOf, cancellationToken).ConfigureAwait(false)).GetValueOrDefault(animal.Id);
        return status is null ? AnimalWithdrawalDto.Clear(animal.Id, animal.Tag.TagId, asOf) : AnimalWithdrawalDto.From(status, asOf);
    }
}

/// <summary>Every animal on the farm whose meat or milk is not safe today (animal list badges, sell-or-keep).</summary>
public sealed record GetFarmWithdrawalsQuery(Guid FarmId) : IRequest<IReadOnlyList<AnimalWithdrawalDto>>;

public sealed class GetFarmWithdrawalsQueryValidator : AbstractValidator<GetFarmWithdrawalsQuery>
{
    public GetFarmWithdrawalsQueryValidator()
    {
        RuleFor(q => q.FarmId).NotEmpty();
    }
}

internal sealed class GetFarmWithdrawalsQueryHandler(
    IWithdrawalStatusService withdrawals,
    ITenantService tenantService,
    IFarmClock? clock = null) : IRequestHandler<GetFarmWithdrawalsQuery, IReadOnlyList<AnimalWithdrawalDto>>
{
    private readonly IFarmClock _clock = clock ?? Farm360.Application.Common.Time.FarmClock.System;

    public async Task<IReadOnlyList<AnimalWithdrawalDto>> Handle(GetFarmWithdrawalsQuery request, CancellationToken cancellationToken)
    {
        var today = _clock.TodayForFarm(tenantService.TenantId, request.FarmId);
        var list = await withdrawals.ForFarmAsync(request.FarmId, today, cancellationToken).ConfigureAwait(false);
        return list.Select(s => AnimalWithdrawalDto.From(s, today)).ToList();
    }
}
