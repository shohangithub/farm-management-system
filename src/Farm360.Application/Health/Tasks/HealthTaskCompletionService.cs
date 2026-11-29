using Farm360.Application.Common.Interfaces;
using Farm360.Application.Inventory.Units;
using Farm360.Domain.Exceptions;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Health.Events;
using Farm360.Domain.Health.Interfaces.Repositories;
using Farm360.Domain.Inventory;
using Farm360.Domain.Inventory.Interfaces.Repositories;
using Farm360.Domain.Livestock;
using Farm360.Domain.Livestock.Repositories;
using MediatR;

namespace Farm360.Application.Health.Tasks;

/// <summary>
/// Closing health tasks: giving a dose / marking a care task done, or skipping it with a reason.
/// Both work out a weight-based dose from the animal's latest weight, and both schedule the next
/// dose of a repeating task from the actual day (a late dose moves the next one too) unless the
/// animal has left the farm.
/// </summary>
public interface IHealthTaskCompletionService
{
    /// <summary>Records the tasks as given/done on <paramref name="date"/>. Stock is deducted for linked medicines.</summary>
    Task CompleteAsync(IReadOnlyCollection<Guid> eventIds, DateOnly date, string? notes, CancellationToken cancellationToken = default);

    /// <summary>As above, with doses set by hand and the "go ahead although stock is short" confirmation.</summary>
    Task CompleteAsync(IReadOnlyCollection<Guid> eventIds, DateOnly date, string? notes, HealthTaskCompletionOptions options, CancellationToken cancellationToken = default);

    /// <summary>Skips a task with a reason; a repeating one is scheduled again from <paramref name="date"/>.</summary>
    Task SkipAsync(Guid eventId, DateOnly date, string reason, CancellationToken cancellationToken = default);
}

/// <summary>How tasks are completed.</summary>
/// <param name="Doses">Task id → the dose actually given (in the task's dose unit), overriding the worked-out dose.</param>
/// <param name="AllowWithoutStock">
/// The user saw that stock does not cover the doses and went ahead: what is in stock is taken from it,
/// the rest is booked as bought directly (the same rule as a treatment logged without stock).
/// </param>
public sealed record HealthTaskCompletionOptions(IReadOnlyDictionary<Guid, decimal>? Doses = null, bool AllowWithoutStock = false)
{
    public static readonly HealthTaskCompletionOptions Default = new();
}

/// <inheritdoc cref="IHealthTaskCompletionService"/>
public sealed class HealthTaskCompletionService(
    IVaccinationRepository vaccinations,
    IAnimalRepository animals,
    ICurrentUserService currentUser,
    IUnitOfWork unitOfWork,
    IPublisher publisher,
    IFarmClock? clock = null,
    IInventoryItemRepository? inventoryItems = null,
    IUnitService? units = null) : IHealthTaskCompletionService
{
    private readonly IFarmClock _clock = clock ?? Farm360.Application.Common.Time.FarmClock.System;
    private readonly Dictionary<Guid, InventoryItem?> _items = [];

    public Task CompleteAsync(IReadOnlyCollection<Guid> eventIds, DateOnly date, string? notes, CancellationToken cancellationToken = default) =>
        CompleteAsync(eventIds, date, notes, HealthTaskCompletionOptions.Default, cancellationToken);

    public async Task CompleteAsync(IReadOnlyCollection<Guid> eventIds, DateOnly date, string? notes, HealthTaskCompletionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventIds);
        ArgumentNullException.ThrowIfNull(options);
        var userId = currentUser.UserId ?? Guid.Empty;
        var planned = new List<PlannedDose>();

        // 1. Work every dose out first: a dose that cannot be worked out, or stock that does not cover
        //    them all, stops the whole batch before anything is recorded.
        foreach (var id in eventIds.Distinct())
        {
            var (task, animal) = await LoadAsync(id, cancellationToken);

            // A dose given before the animal left may be entered late; none on/after the exit date.
            animal.EnsureCanRecordOn(date, task.IsCareTask ? "a health task" : "a vaccination");

            var item = await ItemAsync(task.InventoryItemId, cancellationToken);
            var weight = WeightOf(animal);
            var info = TaskDose.Resolve(task, StockView(item), null, weight);

            decimal? manual = options.Doses is not null && options.Doses.TryGetValue(id, out var given) ? given : null;
            if (manual is <= 0)
                throw new DomainException($"Enter the dose given to {animal.Tag.TagId} (more than 0).");

            if (!task.IsCareTask && manual is null && info.Resolution.NeedsManualDose)
                throw new DomainException(ManualDoseMessage(animal.Tag.TagId, task.VaccineName, info.Resolution));

            task.ApplyDose(info.Resolution);
            var dose = manual ?? task.DosageQuantity;
            var stockQuantity = await StockQuantityAsync(task, item, dose, cancellationToken);
            planned.Add(new PlannedDose(task, animal, item, weight, manual, stockQuantity, info.Withdrawal));
        }

        if (!options.AllowWithoutStock)
            EnsureStockCovers(planned);

        // 2. Record them.
        var completed = new List<VaccinationEvent>();
        foreach (var p in planned)
        {
            p.Task.RecordAdministration(date, userId, notes, _clock.TodayForFarm(p.Task.TenantId, p.Animal.FarmId), p.StockQuantity,
                p.ManualDose, p.Withdrawal);
            vaccinations.UpdateEvent(p.Task);
            completed.Add(p.Task);

            await ScheduleNextAsync(p.Task, p.Animal, p.Weight, p.Item?.MedicineDosePlan, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Stock deduction and its cost posting run off this event (each dose its own; a batch takes the sum).
        foreach (var administered in completed.SelectMany(e => e.DomainEvents).OfType<VaccinationAdministeredEvent>().ToList())
        {
            await publisher.Publish(administered, cancellationToken);
        }
    }

    public async Task SkipAsync(Guid eventId, DateOnly date, string reason, CancellationToken cancellationToken = default)
    {
        var (task, animal) = await LoadAsync(eventId, cancellationToken);
        task.Skip(date, reason, _clock.TodayForFarm(task.TenantId, animal.FarmId));
        vaccinations.UpdateEvent(task);

        var item = await ItemAsync(task.InventoryItemId, cancellationToken);
        await ScheduleNextAsync(task, animal, WeightOf(animal), item?.MedicineDosePlan, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private sealed record PlannedDose(
        VaccinationEvent Task, Animal Animal, InventoryItem? Item, DoseWeight Weight, decimal? ManualDose, decimal? StockQuantity, WithdrawalDays Withdrawal);

    /// <summary>"Weigh the animal or set the dose by hand": a dose is never silently zero.</summary>
    internal static string ManualDoseMessage(string tag, string medicine, DoseResolution resolution) =>
        resolution.Status == DoseStatus.OutOfRange
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{tag} weighs {resolution.WeightKg:0.#} kg, which is outside the dose table of {medicine} ({resolution.TableMinKg:0.#}–{resolution.TableMaxKg:0.#} kg). Enter the dose by hand, or weigh the animal again.")
            : $"{tag} has no weight yet, and {medicine} is dosed by weight. Weigh the animal (scale or tape), or enter the dose by hand.";

    /// <summary>The batch's doses, summed per medicine, must be in stock, or the user confirms going ahead.</summary>
    private static void EnsureStockCovers(IReadOnlyList<PlannedDose> planned)
    {
        foreach (var group in planned.Where(p => p.Item is not null && p.StockQuantity is > 0).GroupBy(p => p.Item!.Id))
        {
            var item = group.First().Item!;
            var need = group.Sum(p => p.StockQuantity!.Value);
            if (!item.IsActive)
                throw new ConfirmationRequiredException(ConfirmationRequiredException.StockShort,
                    $"{item.Name} is marked inactive in stock. Record the doses anyway (booked as bought directly), or make the item active and stock it in first.");
            if (need > item.CurrentStock)
                throw new ConfirmationRequiredException(ConfirmationRequiredException.StockShort, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"Not enough {item.Name} in stock: these doses need {need:0.##} {item.UnitOfMeasure}, but only {item.CurrentStock:0.##} {item.UnitOfMeasure} is left. Stock in first, or record anyway (what is missing is booked as bought directly)."));
        }
    }

    private async Task<(VaccinationEvent Task, Animal Animal)> LoadAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var task = await vaccinations.GetEventByIdAsync(eventId, cancellationToken)
            ?? throw new KeyNotFoundException($"Health task '{eventId}' was not found.");
        var animal = await animals.GetByIdAsync(task.AnimalId, cancellationToken)
            ?? throw new KeyNotFoundException($"The animal for this health task ({task.AnimalId}) was not found.");
        return (task, animal);
    }

    private async Task<InventoryItem?> ItemAsync(Guid? itemId, CancellationToken cancellationToken)
    {
        if (itemId is not { } id || inventoryItems is null)
            return null;
        if (!_items.TryGetValue(id, out var item))
        {
            item = await inventoryItems.GetByIdAsync(id, cancellationToken);
            _items[id] = item;
        }

        return item;
    }

    private static HealthTaskStockItem? StockView(InventoryItem? item) =>
        item is null
            ? null
            : new HealthTaskStockItem(item.Id, item.Name, item.UnitOfMeasure, item.CurrentStock, item.IsActive,
                item.MedicineDosePlan, item.MeatWithdrawalDays, item.MilkWithdrawalDays);

    private DoseWeight WeightOf(Animal animal) =>
        DoseWeight.For(animal.LatestWeightKg);

    private async Task ScheduleNextAsync(VaccinationEvent closed, Animal animal, DoseWeight weight, DosePlan? medicinePlan, CancellationToken cancellationToken)
    {
        if (!closed.IsRecurring) return;

        var history = await vaccinations.GetEventsByAnimalIdAsync(closed.AnimalId, cancellationToken);
        var next = HealthTaskScheduling.NextOccurrence(closed, animal, history, weight, medicinePlan: medicinePlan);
        if (next is not null)
            vaccinations.AddEvent(next);
    }

    /// <summary>
    /// The dose in the linked item's base unit. A task's own dose counted in a pack/other unit of the
    /// item (the step's stock unit) is converted with the item's unit conversions; a medicine's own
    /// dose plan is already in its base unit.
    /// </summary>
    private async Task<decimal?> StockQuantityAsync(VaccinationEvent task, InventoryItem? item, decimal? dose, CancellationToken cancellationToken)
    {
        if (task.IsCareTask || task.InventoryItemId is null || dose is not { } amount)
            return null;
        if (task.DoseMethod == DoseMethod.FromMedicine || task.DoseUnitId is not { } unitId || item is null || units is null)
            return amount;

        try
        {
            return (await units.ToBaseAsync(item, unitId, amount, 0m, cancellationToken)).BaseQuantity;
        }
        catch (ArgumentException)
        {
            // The unit no longer belongs to the item: fall back to the dose as entered.
            return amount;
        }
    }
}
