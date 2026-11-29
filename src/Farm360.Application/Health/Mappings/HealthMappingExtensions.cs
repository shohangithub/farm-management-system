using Farm360.Application.Health.DTOs;
using Farm360.Domain.Health;

namespace Farm360.Application.Health.Mappings;

public static class HealthMappingExtensions
{
    public static VaccinationProtocolDto ToDto(this VaccinationProtocol protocol)
    {
        return new VaccinationProtocolDto(
            protocol.Id,
            protocol.Title,
            protocol.TargetSpecies,
            protocol.Description,
            protocol.IsActive,
            protocol.IsDeworming,
            protocol.Steps.Select(s => new VaccinationProtocolStepDto(
                s.Id,
                s.StepOrder,
                s.StepName,
                s.TargetAgeDays,
                s.VaccineName,
                s.DosageInstruction,
                s.InventoryItemId,
                s.DosageQuantity,
                s.Kind,
                s.RepeatEveryDays,
                s.DoseAmount,
                s.DosePerKg,
                s.DoseRounding,
                s.DoseMin,
                s.DoseMax,
                s.DoseUnit,
                s.DoseUnitId,
                s.ActionLink,
                s.DoseMethod,
                Farm360.Application.Health.Dosing.DosePlanFields.ToDtos(s.DoseBands),
                s.MeatWithdrawalDays,
                s.MilkWithdrawalDays
            )).ToList(),
            protocol.AutoStartForPurchased,
            protocol.SpanDays
        );
    }

    public static VaccinationEventDto ToDto(this VaccinationEvent @event, string? animalTag = null, Farm360.Application.Health.Tasks.TaskDoseInfo? dose = null)
    {
        var r = dose?.Resolution;
        return new VaccinationEventDto(
            @event.Id,
            @event.AnimalId,
            @event.VaccineName,
            @event.BatchNumber,
            @event.ScheduledDate,
            @event.AdministeredDate,
            @event.Status,
            @event.Notes,
            animalTag,
            @event.Kind,
            @event.StepName,
            @event.IsCareTask ? null : r is not null ? r.Quantity : @event.DosageQuantity,
            dose?.Unit ?? @event.DoseUnit,
            r?.IsWeightBased ?? @event.DoseRule is not null,
            r is not null ? r.WeightKg : @event.DoseWeightKg,
            r?.WeightEstimated ?? @event.DoseWeightEstimated,
            @event.RepeatEveryDays,
            @event.SkippedDate,
            @event.SkipReason,
            @event.IsCareTask ? Farm360.Domain.Health.Enums.DoseStatus.NotSet : r?.Status ?? Farm360.Domain.Health.Enums.DoseStatus.NotSet,
            r?.TableMinKg,
            r?.TableMaxKg,
            @event.InventoryItemId,
            @event.MeatSafeFrom,
            @event.MilkSafeFrom,
            dose?.Withdrawal.MeatDays ?? 0,
            dose?.Withdrawal.MilkDays ?? 0
        );
    }

    public static MedicalTreatmentDto ToDto(this MedicalTreatment treatment, string? animalTag = null)
    {
        return new MedicalTreatmentDto(
            treatment.Id,
            treatment.AnimalId,
            animalTag,
            treatment.Diagnosis,
            treatment.MedicationName,
            treatment.Dosage.Amount,
            treatment.Dosage.Unit,
            treatment.WithdrawalPeriod.MilkDays,
            treatment.WithdrawalPeriod.MeatDays,
            treatment.StartDate,
            treatment.EndDate,
            treatment.CostBdt,
            treatment.VeterinarianName,
            treatment.Status,
            treatment.Notes,
            treatment.InventoryItemId,
            treatment.ConsumptionQuantity
        );
    }

    public static DiseaseIncidentDto ToDto(this DiseaseIncident incident)
    {
        return new DiseaseIncidentDto(
            incident.Id,
            incident.FarmId,
            incident.ShedId,
            incident.DiseaseName,
            incident.Severity,
            incident.IncidentDate,
            incident.Symptoms,
            incident.AffectedAnimalCount,
            incident.Status,
            incident.Notes
        );
    }
    public static MortalityRecordDto ToDto(this MortalityRecord record, string? animalTag = null)
    {
        return new MortalityRecordDto(
            record.Id,
            record.AnimalId,
            record.DeathDate,
            record.CauseOfDeath,
            record.DiseaseName,
            record.PostMortemNotes,
            record.EstimatedEconomicLossBdt,
            record.DiseaseIncidentId,
            record.RecordedByUserId,
            animalTag
        );
    }

    public static VetVisitDto ToDto(this VetVisit visit)
    {
        return new VetVisitDto(
            visit.Id,
            visit.FarmId,
            visit.VetName,
            visit.VisitDate,
            visit.VisitType,
            visit.Purpose,
            visit.Findings,
            visit.Recommendations,
            visit.CostBdt,
            visit.NextVisitDate
        );
    }


}
