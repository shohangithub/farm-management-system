using Farm360.Application.Health.Withdrawals;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Livestock;
using Farm360.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Farm360.Persistence.Queries;

/// <inheritdoc cref="IWithdrawalRecordSource"/>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by DI")]
internal sealed class WithdrawalRecordSource(ApplicationDbContext context) : IWithdrawalRecordSource
{
    public Task<IReadOnlyList<WithdrawalRecord>> GetActiveForAnimalsAsync(IReadOnlyCollection<Guid> animalIds, DateOnly asOf, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(animalIds);
        var ids = animalIds.Distinct().ToList();
        return LoadActiveAsync(context.Animals.Where(a => ids.Contains(a.Id)), asOf, cancellationToken);
    }

    public Task<IReadOnlyList<WithdrawalRecord>> GetActiveForFarmAsync(Guid farmId, DateOnly asOf, CancellationToken cancellationToken = default) =>
        LoadActiveAsync(context.Animals.Where(a => a.FarmId == farmId && AnimalStatusGroups.OnFarm.Contains(a.Status)), asOf, cancellationToken);

    public async Task<IReadOnlyList<WithdrawalRecord>> GetTaskDosesGivenBetweenAsync(Guid farmId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var rows = await context.VaccinationEvents.AsNoTracking()
            .Join(context.Animals.Where(a => a.FarmId == farmId), e => e.AnimalId, a => a.Id, (e, a) => new { Event = e, Tag = a.Tag.TagId })
            .Where(x => x.Event.Status == VaccinationStatus.Completed &&
                        x.Event.AdministeredDate >= from && x.Event.AdministeredDate <= to &&
                        (x.Event.MeatSafeFrom != null || x.Event.MilkSafeFrom != null))
            .Select(x => new
            {
                x.Event.AnimalId, x.Tag, x.Event.Id, x.Event.VaccineName, Given = x.Event.AdministeredDate!.Value,
                x.Event.MeatSafeFrom, x.Event.MilkSafeFrom, x.Event.DosageQuantity, x.Event.DoseUnit, x.Event.InventoryItemId,
            })
            .ToListAsync(cancellationToken);

        // The dose's unit: the task's own label, else the linked medicine's stock unit.
        var itemIds = rows.Where(r => r.InventoryItemId != null).Select(r => r.InventoryItemId!.Value).Distinct().ToList();
        var itemUnits = itemIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await context.InventoryItems.AsNoTracking().Where(i => itemIds.Contains(i.Id))
                .Select(i => new { i.Id, Label = i.DoseUnitLabel ?? i.UnitOfMeasure })
                .ToDictionaryAsync(i => i.Id, i => i.Label, cancellationToken);

        return rows.Select(r => TaskRecord(r.AnimalId, r.Tag, r.Id, r.VaccineName, r.Given, r.MeatSafeFrom, r.MilkSafeFrom) with
        {
            Dose = r.DosageQuantity,
            DoseUnit = r.DoseUnit ?? (r.InventoryItemId is { } itemId ? itemUnits.GetValueOrDefault(itemId) : null),
        }).ToList();
    }

    private async Task<IReadOnlyList<WithdrawalRecord>> LoadActiveAsync(IQueryable<Animal> animals, DateOnly asOf, CancellationToken cancellationToken)
    {
        var scope = animals.Select(a => new { a.Id, Tag = a.Tag.TagId });

        // Treatments: a course still running (no end date) withholds until it ends; otherwise the stored safe dates.
        var treatments = await context.MedicalTreatments.AsNoTracking()
            .Join(scope, t => t.AnimalId, a => a.Id, (t, a) => new { Treatment = t, a.Tag })
            .Where(x => x.Treatment.StartDate <= asOf &&
                        (x.Treatment.WithdrawalPeriod.MeatDays > 0 || x.Treatment.WithdrawalPeriod.MilkDays > 0) &&
                        ((x.Treatment.Status == TreatmentStatus.Ongoing && x.Treatment.EndDate == null) ||
                         x.Treatment.MeatSafeFrom > asOf || x.Treatment.MilkSafeFrom > asOf))
            .Select(x => new
            {
                x.Treatment.AnimalId, x.Tag, x.Treatment.Id, x.Treatment.MedicationName, x.Treatment.StartDate, x.Treatment.EndDate,
                x.Treatment.Status, Meat = x.Treatment.WithdrawalPeriod.MeatDays, Milk = x.Treatment.WithdrawalPeriod.MilkDays,
                x.Treatment.MeatSafeFrom, x.Treatment.MilkSafeFrom,
            })
            .ToListAsync(cancellationToken);

        var events = await context.VaccinationEvents.AsNoTracking()
            .Join(scope, e => e.AnimalId, a => a.Id, (e, a) => new { Event = e, a.Tag })
            .Where(x => x.Event.Status == VaccinationStatus.Completed && x.Event.AdministeredDate <= asOf &&
                        (x.Event.MeatSafeFrom > asOf || x.Event.MilkSafeFrom > asOf))
            .Select(x => new
            {
                x.Event.AnimalId, x.Tag, x.Event.Id, x.Event.VaccineName, Given = x.Event.AdministeredDate!.Value,
                x.Event.MeatSafeFrom, x.Event.MilkSafeFrom,
            })
            .ToListAsync(cancellationToken);

        var records = new List<WithdrawalRecord>(treatments.Count + events.Count);
        foreach (var t in treatments)
        {
            var ongoing = t.Status == TreatmentStatus.Ongoing && t.EndDate is null;
            DateOnly? lastDose = t.EndDate ?? (t.Status == TreatmentStatus.Ongoing ? null : t.StartDate);
            records.Add(new WithdrawalRecord(t.AnimalId, t.Tag, WithdrawalSource.Treatment, t.Id, t.MedicationName, t.StartDate, lastDose,
                ongoing, t.Meat, t.Milk, t.MeatSafeFrom, t.MilkSafeFrom));
        }

        records.AddRange(events.Select(e => TaskRecord(e.AnimalId, e.Tag, e.Id, e.VaccineName, e.Given, e.MeatSafeFrom, e.MilkSafeFrom)));
        return records;
    }

    private static WithdrawalRecord TaskRecord(Guid animalId, string tag, Guid id, string medicine, DateOnly given, DateOnly? meatSafe, DateOnly? milkSafe) =>
        new(animalId, tag, WithdrawalSource.HealthTask, id, medicine, given, given, false,
            meatSafe is { } m ? m.DayNumber - given.DayNumber : 0,
            milkSafe is { } k ? k.DayNumber - given.DayNumber : 0,
            meatSafe, milkSafe);
}
