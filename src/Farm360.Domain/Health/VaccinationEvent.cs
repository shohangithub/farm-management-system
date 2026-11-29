using Farm360.Domain.Common;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Health.Events;
using Farm360.Domain.Health.Exceptions;

namespace Farm360.Domain.Health;

/// <summary>
/// VaccinationEvent Aggregate Root — tracking scheduled and administered vaccinations per animal.
/// </summary>
public sealed class VaccinationEvent : AuditableEntity, IAggregateRoot
{
    private VaccinationEvent() { } // EF Core

    private VaccinationEvent(
        Guid id,
        Guid tenantId,
        Guid animalId,
        Guid? protocolStepId,
        string vaccineName,
        string batchNumber,
        DateOnly scheduledDate,
        string? notes,
        Guid? inventoryItemId = null,
        decimal? dosageQuantity = null)
        : base(id, tenantId)
    {
        AnimalId = animalId;
        ProtocolStepId = protocolStepId;
        VaccineName = vaccineName;
        BatchNumber = batchNumber;
        ScheduledDate = scheduledDate;
        Notes = notes;
        InventoryItemId = inventoryItemId;
        DosageQuantity = dosageQuantity;
        Status = VaccinationStatus.Scheduled;
    }

    public Guid AnimalId { get; private set; }
    public Guid? ProtocolStepId { get; private set; }
    public string VaccineName { get; private set; } = string.Empty;
    public string BatchNumber { get; private set; } = string.Empty;
    public DateOnly ScheduledDate { get; private set; }
    public DateOnly? AdministeredDate { get; private set; }
    public Guid? AdministeredBy { get; private set; }
    public VaccinationStatus Status { get; private set; }
    public string? Notes { get; private set; }
    public Guid? InventoryItemId { get; private set; }

    /// <summary>
    /// The dose per animal. Fixed doses are in the linked item's base unit; a weight-based dose is in
    /// <see cref="DoseUnit"/> (or the <see cref="DoseUnitId"/> stock unit) and is recomputed from the
    /// animal's latest weight when it is given.
    /// </summary>
    public decimal? DosageQuantity { get; private set; }

    // ── Task settings copied from the protocol step when scheduled (steps can be edited later) ──
    public HealthTaskKind Kind { get; private set; } = HealthTaskKind.Medicine;
    public Guid? ProtocolId { get; private set; }
    public string? StepName { get; private set; }
    public string? Instruction { get; private set; }
    public int? RepeatEveryDays { get; private set; }
    public decimal? DoseAmount { get; private set; }
    public decimal? DosePerKg { get; private set; }
    public DoseRounding DoseRounding { get; private set; }
    public decimal? DoseMin { get; private set; }
    public decimal? DoseMax { get; private set; }
    public string? DoseUnit { get; private set; }
    public Guid? DoseUnitId { get; private set; }
    public string? ActionLink { get; private set; }

    /// <summary>Fixed, by weight (linear / band table) or the linked medicine's own plan (read when the dose is worked out).</summary>
    public DoseMethod DoseMethod { get; private set; } = DoseMethod.Fixed;

    /// <summary>The task's own weight-band table (<see cref="DoseBandTable.Serialize"/>).</summary>
    public string? DoseBands { get; private set; }

    /// <summary>Withdrawal days set on the protocol step; null = the linked medicine's.</summary>
    public int? MeatWithdrawalDays { get; private set; }
    public int? MilkWithdrawalDays { get; private set; }

    /// <summary>Once given: the first day the animal's meat / milk is safe again (null = no withdrawal).</summary>
    public DateOnly? MeatSafeFrom { get; private set; }
    public DateOnly? MilkSafeFrom { get; private set; }

    /// <summary>The weight the dose was worked out from, and whether it was the farm's fallback weight.</summary>
    public decimal? DoseWeightKg { get; private set; }
    public bool DoseWeightEstimated { get; private set; }

    /// <summary>The dose this one repeats (the previous occurrence of a recurring task).</summary>
    public Guid? PreviousEventId { get; private set; }

    public DateOnly? SkippedDate { get; private set; }
    public string? SkipReason { get; private set; }

    public WeightDoseRule? DoseRule => WeightDoseRule.From(DoseAmount, DosePerKg, DoseRounding, DoseMin, DoseMax, DoseUnit);

    /// <summary>The task's own dose plan; null when it takes the dose from the linked medicine.</summary>
    public DosePlan? OwnDosePlan => DoseMethod == DoseMethod.FromMedicine
        ? null
        : DosePlan.From(DoseMethod, DosageQuantity, DoseRule, DoseBands, DoseUnit) ?? DosePlan.Fixed(DosageQuantity, DoseUnit);

    /// <summary>The plan the dose is worked out by: the task's own, else the medicine's (<paramref name="medicinePlan"/>).</summary>
    public DosePlan EffectiveDosePlan(DosePlan? medicinePlan) =>
        IsCareTask ? DosePlan.Fixed(null) : OwnDosePlan ?? medicinePlan ?? DosePlan.Fixed(null);

    /// <summary>The withdrawal giving this dose starts: the step's days, else the medicine's.</summary>
    public WithdrawalDays EffectiveWithdrawal(int? medicineMeatDays, int? medicineMilkDays) =>
        IsCareTask ? WithdrawalDays.None : WithdrawalDays.Resolve(MeatWithdrawalDays, MilkWithdrawalDays, medicineMeatDays, medicineMilkDays);

    public bool IsRecurring => RepeatEveryDays is > 0;
    public bool IsPending => Status is VaccinationStatus.Scheduled or VaccinationStatus.Overdue;
    public bool IsCareTask => Kind == HealthTaskKind.CareTask;

    /// <summary>The day the task was given or skipped; a repeating task counts its next one from here.</summary>
    public DateOnly? ClosedOn => Status switch
    {
        VaccinationStatus.Completed => AdministeredDate,
        VaccinationStatus.Skipped => SkippedDate,
        _ => null,
    };

    /// <summary>
    /// Schedules a protocol step for one animal: the step's kind, repeat, weight-based dose and
    /// shortcut are copied onto the event, so later edits to the protocol never break a running chain.
    /// </summary>
    public static VaccinationEvent ScheduleFromStep(
        Guid tenantId,
        Guid animalId,
        Guid protocolId,
        VaccinationProtocolStep step,
        DateOnly scheduledDate,
        string? notes)
    {
        ArgumentNullException.ThrowIfNull(step);
        var @event = Schedule(tenantId, animalId, step.Id, step.VaccineName, string.Empty, scheduledDate, notes,
            step.InventoryItemId, step.DosageQuantity);
        @event.ProtocolId = protocolId;
        @event.StepName = step.StepName;
        @event.Instruction = string.IsNullOrWhiteSpace(step.DosageInstruction) ? null : step.DosageInstruction.Trim();
        @event.Kind = step.Kind;
        @event.RepeatEveryDays = step.RepeatEveryDays;
        @event.DoseAmount = step.DoseAmount;
        @event.DosePerKg = step.DosePerKg;
        @event.DoseRounding = step.DoseRounding;
        @event.DoseMin = step.DoseMin;
        @event.DoseMax = step.DoseMax;
        @event.DoseUnit = step.DoseUnit;
        @event.DoseUnitId = step.DoseUnitId;
        @event.ActionLink = step.ActionLink;
        @event.DoseMethod = step.DoseMethod;
        @event.DoseBands = step.DoseBands;
        @event.MeatWithdrawalDays = step.MeatWithdrawalDays;
        @event.MilkWithdrawalDays = step.MilkWithdrawalDays;
        return @event;
    }

    /// <summary>
    /// Works the weight-based dose out for an animal of <paramref name="weightKg"/> kg
    /// (<paramref name="estimated"/> = the farm's fallback weight, the animal was never weighed).
    /// Does nothing for a fixed dose. Returns the dose.
    /// </summary>
    /// <param name="medicinePlan">The linked medicine's dose plan, used when the task takes its dose from the medicine.</param>
    public decimal? ApplyWeight(decimal weightKg, bool estimated, DosePlan? medicinePlan = null) =>
        ApplyDose(EffectiveDosePlan(medicinePlan).Resolve(weightKg > 0 ? weightKg : null, estimated));

    /// <summary>
    /// Stores a worked-out dose. A weight-based dose that could not be worked out (no weight, or outside
    /// the dose table) leaves no quantity, so it is never given as zero by mistake. Returns the dose.
    /// </summary>
    public decimal? ApplyDose(DoseResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (IsCareTask)
            return DosageQuantity;

        if (!resolution.IsWeightBased)
        {
            // A medicine's fixed amount replaces the copied one; a task's own fixed amount is already stored.
            if (DoseMethod == DoseMethod.FromMedicine) DosageQuantity = resolution.Quantity;
            return DosageQuantity;
        }

        DosageQuantity = resolution.Quantity;
        DoseWeightKg = resolution.WeightKg;
        DoseWeightEstimated = resolution.WeightEstimated;
        return DosageQuantity;
    }

    /// <summary>
    /// The next occurrence of a repeating task, <see cref="RepeatEveryDays"/> after the day this one was
    /// actually given or skipped (so a late dose moves the next one too). Null when the task does not
    /// repeat or is not closed yet. <paramref name="notBefore"/> keeps it from landing in the past.
    /// </summary>
    public VaccinationEvent? CreateNextOccurrence(DateOnly? notBefore = null)
    {
        if (!IsRecurring || ClosedOn is not { } closedOn)
            return null;

        var date = closedOn.AddDays(RepeatEveryDays!.Value);
        if (notBefore is { } floor && date < floor) date = floor;

        var next = new VaccinationEvent(Guid.NewGuid(), TenantId, AnimalId, ProtocolStepId, VaccineName, string.Empty,
            date, null, InventoryItemId, DoseMethod == DoseMethod.Fixed ? DosageQuantity : null)
        {
            ProtocolId = ProtocolId,
            StepName = StepName,
            Instruction = Instruction,
            Kind = Kind,
            RepeatEveryDays = RepeatEveryDays,
            DoseAmount = DoseAmount,
            DosePerKg = DosePerKg,
            DoseRounding = DoseRounding,
            DoseMin = DoseMin,
            DoseMax = DoseMax,
            DoseUnit = DoseUnit,
            DoseUnitId = DoseUnitId,
            ActionLink = ActionLink,
            DoseMethod = DoseMethod,
            DoseBands = DoseBands,
            MeatWithdrawalDays = MeatWithdrawalDays,
            MilkWithdrawalDays = MilkWithdrawalDays,
            PreviousEventId = Id,
        };

        next.RaiseDomainEvent(new VaccinationScheduledEvent(
            Guid.NewGuid(), DateTime.UtcNow, next.Id, TenantId, AnimalId, VaccineName, date));
        return next;
    }

    /// <summary>Not giving this dose, with a reason (e.g. "animal sick, vet advised to wait").</summary>
    public void Skip(DateOnly skippedOn, string reason, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new Farm360.Domain.Exceptions.DomainException("Please give a reason for skipping.");
        if (skippedOn > today)
            throw new Farm360.Domain.Exceptions.DomainException("The skip date cannot be in the future.");
        if (!IsPending)
            throw new Farm360.Domain.Exceptions.DomainException($"Only a task that is still due can be skipped ({VaccineName}).");

        var trimmed = reason.Trim();
        Status = VaccinationStatus.Skipped;
        SkippedDate = skippedOn;
        SkipReason = trimmed.Length <= 500 ? trimmed : trimmed[..500];
    }

    /// <summary>Moves a task that is still due to another day (today or later).</summary>
    public void Reschedule(DateOnly newDate, DateOnly today)
    {
        if (newDate < today)
            throw new Farm360.Domain.Exceptions.DomainException("The new date cannot be in the past.");
        if (!IsPending)
            throw new Farm360.Domain.Exceptions.DomainException($"Only a task that is still due can be moved ({VaccineName}).");

        ScheduledDate = newDate;
        Status = VaccinationStatus.Scheduled;
    }

    public static VaccinationEvent Schedule(
        Guid tenantId,
        Guid animalId,
        Guid? protocolStepId,
        string vaccineName,
        string batchNumber,
        DateOnly scheduledDate,
        string? notes,
        Guid? inventoryItemId = null,
        decimal? dosageQuantity = null)
    {
        if (animalId == Guid.Empty)
            throw new ArgumentException("AnimalId is required.", nameof(animalId));

        if (string.IsNullOrWhiteSpace(vaccineName))
            throw new ArgumentException("Vaccine name is required.", nameof(vaccineName));

        var @event = new VaccinationEvent(
            Guid.NewGuid(),
            tenantId,
            animalId,
            protocolStepId,
            vaccineName.Trim(),
            batchNumber?.Trim() ?? string.Empty,
            scheduledDate,
            notes,
            inventoryItemId,
            dosageQuantity);

        @event.RaiseDomainEvent(new VaccinationScheduledEvent(
            Guid.NewGuid(),
            DateTime.UtcNow,
            @event.Id,
            tenantId,
            animalId,
            vaccineName,
            scheduledDate));

        return @event;
    }

    /// <param name="today">The farm's local date (IFarmClock); UTC date when omitted.</param>
    /// <param name="stockQuantity">The quantity to take from stock, in the item's base unit; defaults to <see cref="DosageQuantity"/>.</param>
    /// <param name="dose">The dose actually given (in the task's dose unit), when it was set by hand.</param>
    /// <param name="withdrawal">The medicine's withdrawal: the meat- and milk-safe dates are counted from <paramref name="administeredDate"/>.</param>
    public void RecordAdministration(DateOnly administeredDate, Guid administeredBy, string? notes = null, DateOnly? today = null,
        decimal? stockQuantity = null, decimal? dose = null, WithdrawalDays withdrawal = default)
    {
        if (administeredDate > (today ?? DateOnly.FromDateTime(DateTime.UtcNow)))
            throw new FutureVaccinationDateException(administeredDate);

        // Recording it twice would deduct the vaccine from stock (and cost it) twice.
        if (Status == VaccinationStatus.Completed)
            throw new Farm360.Domain.Exceptions.DomainException($"This {VaccineName} dose was already recorded as given.");
        if (Status == VaccinationStatus.Skipped)
            throw new Farm360.Domain.Exceptions.DomainException($"This {VaccineName} dose was skipped.");

        if (dose is < 0)
            throw new Farm360.Domain.Exceptions.DomainException("The dose given cannot be negative.");

        AdministeredDate = administeredDate;
        AdministeredBy = administeredBy;
        Status = VaccinationStatus.Completed;
        if (!string.IsNullOrWhiteSpace(notes)) Notes = notes;
        if (dose is { } given && !IsCareTask) DosageQuantity = given;
        if (!IsCareTask)
        {
            MeatSafeFrom = withdrawal.MeatSafeFrom(administeredDate);
            MilkSafeFrom = withdrawal.MilkSafeFrom(administeredDate);
        }

        RaiseDomainEvent(new VaccinationAdministeredEvent(
            Guid.NewGuid(),
            DateTime.UtcNow,
            Id,
            TenantId,
            AnimalId,
            VaccineName,
            administeredDate,
            administeredBy,
            // A care task uses no medicine, so nothing is deducted.
            IsCareTask ? null : InventoryItemId,
            IsCareTask ? null : stockQuantity ?? DosageQuantity));
    }

    public void Cancel(string? reason)
    {
        Status = VaccinationStatus.Cancelled;
        if (!string.IsNullOrWhiteSpace(reason)) Notes = reason;
    }

    /// <summary>
    /// The animal left the farm (sold/died) on <paramref name="exitDate"/>: a dose still pending
    /// (Scheduled or Overdue) can never be given, so it is cancelled with a note. Administered and
    /// already-cancelled doses are history and stay untouched. Returns true when it changed.
    /// </summary>
    public bool CancelForAnimalExit(DateOnly exitDate, string reason)
    {
        if (Status is not (VaccinationStatus.Scheduled or VaccinationStatus.Overdue))
            return false;

        Status = VaccinationStatus.Cancelled;
        Notes = AppendExitNote(Notes, reason);
        return true;
    }

    /// <summary>
    /// The animal's sale/death was undone: a dose cancelled because of that exit is due again
    /// (Overdue when its date has passed). <paramref name="reason"/> is the note the exit wrote.
    /// </summary>
    public bool ReopenAfterExitUndone(string reason, DateOnly today)
    {
        if (Status != VaccinationStatus.Cancelled || Notes is null || !Notes.Contains(reason, StringComparison.Ordinal))
            return false;

        Notes = RemoveExitNote(Notes, reason);
        Status = ScheduledDate < today ? VaccinationStatus.Overdue : VaccinationStatus.Scheduled;
        return true;
    }

    private static string? RemoveExitNote(string notes, string reason)
    {
        var cleaned = notes.Replace($" | {reason}", string.Empty, StringComparison.Ordinal)
                           .Replace(reason, string.Empty, StringComparison.Ordinal).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    // Notes column is 1000 chars: keep the exit reason, trim the older text if needed.
    private static string AppendExitNote(string? notes, string reason)
    {
        const int max = 1000;
        if (string.IsNullOrWhiteSpace(notes)) return reason.Length <= max ? reason : reason[..max];
        var combined = $"{notes} | {reason}";
        return combined.Length <= max ? combined : combined[^max..];
    }

    public void MarkOverdue(DateOnly? today = null)
    {
        if (Status == VaccinationStatus.Scheduled && ScheduledDate < (today ?? DateOnly.FromDateTime(DateTime.UtcNow)))
        {
            Status = VaccinationStatus.Overdue;
        }
    }
}
