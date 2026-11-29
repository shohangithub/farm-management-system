using Farm360.Application.Common.Interfaces;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;

namespace Farm360.Application.Health.Tasks;

/// <summary>
/// A health task's dose for its animal, as shown on Today's tasks, the calendars and the animal page.
/// </summary>
/// <param name="Resolution">The dose and how it was worked out (or why it could not be).</param>
/// <param name="Unit">What the dose is counted in ("bolus", "ml", a stock unit's name).</param>
/// <param name="StockFactor">Base (stock) units in one dose unit: the dose × this is taken from stock.</param>
/// <param name="Withdrawal">The withdrawal giving this dose starts (the step's days, else the medicine's).</param>
public sealed record TaskDoseInfo(DoseResolution Resolution, string? Unit, decimal StockFactor, WithdrawalDays Withdrawal)
{
    public decimal? Quantity => Resolution.Quantity;
}

/// <summary>Works out a task's dose: the task's own plan or its medicine's, from the animal's latest weight.</summary>
public static class TaskDose
{
    public static TaskDoseInfo Resolve(VaccinationEvent task, HealthTaskStockItem? item, HealthTaskUnit? unit, DoseWeight? weight)
    {
        ArgumentNullException.ThrowIfNull(task);
        var withdrawal = task.EffectiveWithdrawal(item?.MeatWithdrawalDays, item?.MilkWithdrawalDays);
        var fromMedicine = task.DoseMethod == DoseMethod.FromMedicine;
        var plan = task.EffectiveDosePlan(item?.DosePlan);

        // The medicine's plan is counted in its stock unit; the task's own in its chosen stock unit.
        var factor = fromMedicine || unit is null || unit.Factor <= 0 ? 1m : unit.Factor;
        var label = plan.Unit ?? (fromMedicine ? null : unit?.Name) ?? item?.Unit;

        if (!task.IsPending)
        {
            // Given (or closed): the dose that was recorded.
            var given = new DoseResolution(
                task.DoseWeightKg is not null ? DoseStatus.ByWeight : task.DosageQuantity is not null ? DoseStatus.Fixed : DoseStatus.NotSet,
                task.DosageQuantity, label, task.DoseWeightKg, task.DoseWeightEstimated);
            return new TaskDoseInfo(given, label, factor, withdrawal);
        }

        var resolution = plan.Resolve(weight is { WeightKg: > 0 } w ? w.WeightKg : null, weight?.Estimated ?? false);
        return new TaskDoseInfo(resolution, label, factor, withdrawal);
    }
}

/// <summary>Doses for a list of tasks (calendars, the animal page), read in a few set-based look-ups.</summary>
public interface IHealthDoseLookup
{
    Task<IReadOnlyDictionary<Guid, TaskDoseInfo>> ForEventsAsync(IReadOnlyCollection<VaccinationEvent> events, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IHealthDoseLookup"/>
public sealed class HealthDoseLookup(IHealthTaskSource source) : IHealthDoseLookup
{
    public async Task<IReadOnlyDictionary<Guid, TaskDoseInfo>> ForEventsAsync(IReadOnlyCollection<VaccinationEvent> events, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(events);
        var result = new Dictionary<Guid, TaskDoseInfo>();
        if (events.Count == 0)
            return result;

        var items = await source.GetStockItemsAsync(
            events.Where(e => e.InventoryItemId is not null).Select(e => e.InventoryItemId!.Value).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var units = await source.GetUnitsAsync(
            events.Where(e => e.DoseUnitId is not null).Select(e => e.DoseUnitId!.Value).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var animals = await source.GetAnimalWeightsAsync(
            events.Where(e => e.IsPending).Select(e => e.AnimalId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);

        foreach (var e in events)
        {
            HealthTaskStockItem? item = null;
            if (e.InventoryItemId is { } itemId) items.TryGetValue(itemId, out item);
            HealthTaskUnit? unit = null;
            if (e.DoseUnitId is { } unitId) units.TryGetValue(unitId, out unit);

            DoseWeight? weight = null;
            if (animals.TryGetValue(e.AnimalId, out var animal))
                weight = DoseWeight.For(animal.LatestWeightKg);

            result[e.Id] = TaskDose.Resolve(e, item, unit, weight);
        }

        return result;
    }
}
