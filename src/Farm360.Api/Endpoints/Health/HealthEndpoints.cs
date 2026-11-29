using Farm360.Application.Health.Commands.DiseaseIncidents;
using Farm360.Application.Health.Commands.MedicalTreatments;
using Farm360.Application.Health.Commands.MortalityRecords;
using Farm360.Application.Health.Commands.VaccinationEvents;
using Farm360.Application.Health.Commands.VaccinationProtocols;
using Farm360.Application.Health.Commands.VetVisits;
using Farm360.Application.Health.Queries.AnimalHealth;
using Farm360.Application.Health.Queries.Deworming;
using Farm360.Application.Health.Queries.DiseaseIncidents;
using Farm360.Application.Health.Queries.MedicalTreatments;
using Farm360.Application.Health.Queries.MortalityRecords;
using Farm360.Application.Health.Queries.SpecializedReports;
using Farm360.Application.Health.Queries.VaccinationEvents;
using Farm360.Application.Health.Queries.VaccinationProtocols;
using Farm360.Application.Health.Queries.VetVisits;
using Farm360.Application.Health.Queries.Dashboard;
using Farm360.Application.Health.Programmes;
using Farm360.Application.Health.Tasks;
using Farm360.Domain.Livestock.Enums;
using Farm360.Domain.Health.Enums;
using Farm360.Persistence.Seed;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Farm360.Api.Endpoints.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/health")
            .WithTags("Health & Veterinary")
            .RequireAuthorization();

        // ── Dashboard ────────────────────────────────────────────────────────────

        group.MapGet("/dashboard", async (
            [FromQuery] Guid? farmId,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetHealthDashboardQuery(farmId), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get health dashboard summary stats");

        // ── Vaccination Protocols ────────────────────────────────────────────────

        group.MapPost("/protocols", async (
            [FromBody] CreateVaccinationProtocolCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var id = await sender.Send(command, ct);
            return Results.Ok(new { Id = id });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Create a new vaccination protocol");

        group.MapGet("/protocols", async (
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? farmId = null,
            [FromQuery] string? search = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] bool sortDesc = false,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetVaccinationProtocolsQuery(pageNumber, pageSize, farmId, search, sortBy, sortDesc), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get paginated list of vaccination protocols");

        group.MapGet("/protocols/{id:guid}", async (
            [FromRoute] Guid id,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetVaccinationProtocolDetailQuery(id), ct);
            return result is not null ? Results.Ok(result) : Results.NotFound();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get details of a vaccination protocol");

        group.MapPut("/protocols/{id:guid}", async (
            [FromRoute] Guid id,
            [FromBody] UpdateVaccinationProtocolCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            if (id != command.Id) return Results.BadRequest("Route id must match command id.");
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Update an existing vaccination protocol");

        group.MapPost("/protocols/assign", async (
            [FromBody] AssignProtocolToAnimalsCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(command, ct);
            return Results.Ok();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Assign a vaccination protocol to a list of animals");

        group.MapPost("/protocols/templates/market-cattle-108", async (
            [FromBody] AddMarketCattleProgrammeRequest? request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var id = await sender.Send(new AddMarketCattleProgrammeCommand(
                request?.RepeatEveryDays ?? MarketCattleProgrammeTemplate.DefaultRepeatEveryDays,
                request?.AutoStartForPurchased ?? true), ct);
            return Results.Ok(new { Id = id });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Add the vet's 'Cattle bought at market – 108 days' programme");

        group.MapGet("/protocols/auto-start", async (
            [FromQuery] AnimalSpecies species,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetAutoStartProgrammesQuery(species), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Protocols that start automatically for a newly purchased animal of this species");

        // ── Today's tasks ────────────────────────────────────────────────────────

        group.MapGet("/tasks", async (
            [FromQuery] Guid farmId,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetHealthTasksQuery(farmId), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Overdue, today's and tomorrow's health tasks with weight-based doses and stock warnings");

        group.MapPost("/tasks/complete", async (
            [FromBody] CompleteHealthTasksCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        // Workers do the daily checklist: health.tasks is enough (any of health.edit | health.tasks).
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}|{PermissionConstants.HealthModule.Tasks}")
        .WithSummary("Mark health tasks as given / done (bulk)");

        group.MapPost("/tasks/{id:guid}/skip", async (
            [FromRoute] Guid id,
            [FromBody] SkipHealthTaskRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(new SkipHealthTaskCommand(id, request.Date, request.Reason), ct);
            return Results.NoContent();
        })
        // Workers do the daily checklist: health.tasks is enough (any of health.edit | health.tasks).
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}|{PermissionConstants.HealthModule.Tasks}")
        .WithSummary("Skip a health task with a reason");

        group.MapPost("/tasks/{id:guid}/reschedule", async (
            [FromRoute] Guid id,
            [FromBody] RescheduleHealthTaskRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(new RescheduleHealthTaskCommand(id, request.NewDate), ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Move a health task to another date");

        // ── Vaccinations ─────────────────────────────────────────────────────────

        group.MapPost("/vaccinations/schedule", async (
            [FromBody] ScheduleVaccinationCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var eventId = await sender.Send(command, ct);
            return Results.Ok(new { Id = eventId });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Schedule a single vaccination for an animal");

        group.MapPut("/vaccinations/{id:guid}/administer", async (
            [FromRoute] Guid id,
            [FromBody] AdministerVaccinationRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var command = new RecordVaccinationAdministrationCommand(id, request.AdministeredDate, request.Notes, request.Dose, request.AllowWithoutStock);
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Record administration of a scheduled vaccination");

        group.MapPost("/vaccinations/batch", async (
            [FromBody] BatchRecordVaccinationCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(command, ct);
            return Results.Ok();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Administer a vaccination to multiple animals at once");

        group.MapGet("/vaccinations/upcoming", async (
            [FromQuery] Guid farmId,
            [FromQuery] DateOnly beforeDate,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetUpcomingVaccinationsQuery(farmId, beforeDate), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get upcoming scheduled vaccinations");

        // ── Medical Treatments ───────────────────────────────────────────────────

        group.MapPost("/treatments", async (
            [FromBody] LogMedicalTreatmentCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var treatmentId = await sender.Send(command, ct);
            return Results.Ok(new { Id = treatmentId });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Log a new medical treatment");

        group.MapGet("/treatments", async (
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? farmId = null,
            [FromQuery] Guid? animalId = null,
            [FromQuery] TreatmentStatus? status = null,
            [FromQuery] string? search = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] bool sortDesc = false,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetTreatmentListQuery(pageNumber, pageSize, farmId, animalId, status, search, sortBy, sortDesc), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get paginated list of medical treatments");

        group.MapPut("/treatments/{id:guid}", async (
            [FromRoute] Guid id,
            [FromBody] UpdateMedicalTreatmentRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var command = new UpdateMedicalTreatmentCommand(
                id,
                request.Diagnosis,
                request.MedicationName,
                request.DosageAmount,
                request.DosageUnit,
                request.MilkWithdrawalDays,
                request.MeatWithdrawalDays,
                request.StartDate,
                request.EndDate,
                request.CostBdt,
                request.VeterinarianName,
                request.Notes,
                request.Status,
                request.InventoryItemId,
                request.ConsumptionQuantity);
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Update details of a medical treatment");

        group.MapPut("/treatments/{id:guid}/status", async (
            [FromRoute] Guid id,
            [FromBody] UpdateTreatmentStatusRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(new UpdateTreatmentStatusCommand(id, request.Status, request.Notes), ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Update status of a medical treatment");

        // ── Disease Incidents ────────────────────────────────────────────────────

        group.MapPost("/incidents", async (
            [FromBody] ReportDiseaseIncidentCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var incidentId = await sender.Send(command, ct);
            return Results.Ok(new { Id = incidentId });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Report a new disease incident or outbreak");

        group.MapPut("/incidents/{id:guid}/status", async (
            [FromRoute] Guid id,
            [FromBody] UpdateIncidentStatusRequest request,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            await sender.Send(new UpdateDiseaseIncidentCommand(id, request.Status, request.AffectedAnimalCount, request.Notes), ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Update status and affected count of an incident");

        group.MapGet("/incidents", async (
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? farmId = null,
            [FromQuery] IncidentStatus? status = null,
            [FromQuery] IncidentSeverity? severity = null,
            [FromQuery] string? search = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] bool sortDesc = false,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetDiseaseIncidentListQuery(pageNumber, pageSize, farmId, status, severity, search, sortBy, sortDesc), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get paginated list of disease incidents");

        group.MapGet("/incidents/{id:guid}", async (
            [FromRoute] Guid id,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetDiseaseIncidentDetailQuery(id), ct);
            return result is not null ? Results.Ok(result) : Results.NotFound();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get details of a disease incident");

        // ── Mortality Records ────────────────────────────────────────────────────

        group.MapPost("/mortality", async (
            [FromBody] RecordMortalityCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var id = await sender.Send(command, ct);
            return Results.Ok(new { Id = id });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Record an animal death");

        group.MapGet("/mortality", async (
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? farmId = null,
            [FromQuery] Guid? animalId = null,
            [FromQuery] string? reason = null,
            [FromQuery] string? search = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] bool sortDesc = false,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetMortalityRecordsQuery(pageNumber, pageSize, farmId, animalId, reason, search, sortBy, sortDesc), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get paginated list of mortality records");

        // ── Vet Visits ───────────────────────────────────────────────────────────

        group.MapPost("/vet-visits", async (
            [FromBody] CreateVetVisitCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var id = await sender.Send(command, ct);
            return Results.Ok(new { Id = id });
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Create}")
        .WithSummary("Log a vet visit");

        group.MapGet("/vet-visits", async (
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? farmId = null,
            [FromQuery] string? search = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] bool sortDesc = false,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetVetVisitListQuery(pageNumber, pageSize, farmId, search, sortBy, sortDesc), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get paginated list of vet visits");

        group.MapGet("/vet-visits/{id:guid}", async (
            [FromRoute] Guid id,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetVetVisitDetailQuery(id), ct);
            return result is not null ? Results.Ok(result) : Results.NotFound();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get details of a vet visit");

        group.MapPut("/vet-visits/{id:guid}", async (
            [FromRoute] Guid id,
            [FromBody] UpdateVetVisitCommand command,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            if (id != command.Id) return Results.BadRequest("ID mismatch");
            await sender.Send(command, ct);
            return Results.NoContent();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.Edit}")
        .WithSummary("Update a vet visit");

        // ── Reports ──────────────────────────────────────────────────────────────

        group.MapGet("/reports/deworming", async (
            [FromQuery] Guid farmId,
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10,
            [FromServices] ISender sender = null!,
            CancellationToken ct = default) =>
        {
            var result = await sender.Send(new GetDewormingCalendarQuery(farmId, pageNumber, pageSize), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get deworming report for a farm");

        group.MapGet("/reports/withdrawal", async (
            [FromQuery] Guid farmId,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetMilkWithdrawalAnimalsQuery(farmId), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get active milk/meat withdrawal records for a farm");

        group.MapGet("/withdrawals", async (
            [FromQuery] Guid farmId,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new Farm360.Application.Health.Withdrawals.GetFarmWithdrawalsQuery(farmId), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}|animals.view")
        .WithSummary("Animals on the farm whose meat or milk is not safe today (medicine withdrawal)");

        group.MapGet("/animals/{animalId:guid}/withdrawal", async (
            [FromRoute] Guid animalId,
            [FromQuery] DateOnly? asOf,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new Farm360.Application.Health.Withdrawals.GetAnimalWithdrawalQuery(animalId, asOf), ct);
            return Results.Ok(result);
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}|animals.view")
        .WithSummary("An animal's medicine withdrawal: safe for meat / milk from");

        // ── Animal Specific ──────────────────────────────────────────────────────

        group.MapGet("/animals/{animalId:guid}/summary", async (
            [FromRoute] Guid animalId,
            [FromServices] ISender sender,
            CancellationToken ct) =>
        {
            var result = await sender.Send(new GetAnimalHealthReportQuery(animalId), ct);
            return result is not null ? Results.Ok(result) : Results.NotFound();
        })
        .RequireAuthorization($"Permission:{PermissionConstants.HealthModule.View}")
        .WithSummary("Get complete health summary for a single animal");

        return app;
    }
}

public record AdministerVaccinationRequest(DateOnly AdministeredDate, string? Notes, decimal? Dose = null, bool AllowWithoutStock = false);
public record AddMarketCattleProgrammeRequest(int? RepeatEveryDays, bool? AutoStartForPurchased);
public record SkipHealthTaskRequest(DateOnly Date, string Reason);
public record RescheduleHealthTaskRequest(DateOnly NewDate);
public record UpdateTreatmentStatusRequest(TreatmentStatus Status, string? Notes);
public record UpdateIncidentStatusRequest(IncidentStatus Status, int AffectedAnimalCount, string? Notes);
public record UpdateMedicalTreatmentRequest(
    string Diagnosis,
    string MedicationName,
    decimal DosageAmount,
    string DosageUnit,
    int MilkWithdrawalDays,
    int MeatWithdrawalDays,
    DateOnly StartDate,
    DateOnly? EndDate,
    decimal CostBdt,
    string? VeterinarianName,
    string? Notes,
    TreatmentStatus Status,
    Guid? InventoryItemId = null,
    decimal? ConsumptionQuantity = null);
