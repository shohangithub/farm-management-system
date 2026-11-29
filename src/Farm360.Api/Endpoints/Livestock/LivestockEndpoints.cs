using Farm360.Application.Intelligence.SellOrKeep;
using Farm360.Application.Livestock.Commands;
using Farm360.Application.Livestock.DTOs;
using Farm360.Application.Livestock.Queries;
using Farm360.Domain.Livestock.Enums;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Farm360.Api.Endpoints.Livestock;

/// <summary>
/// Livestock module — Minimal API endpoints.
/// Constitution §6 (API Standards): Minimal API, no controllers, route groups.
/// F360-AUTH-2026-001 §7.3: All endpoints require permission-based authorization.
///
/// Route prefix: /api/v1/livestock  (registered in Program.cs)
/// All endpoints require JWT authentication (inherited from RequireAuthorization on group).
/// Permissions are checked by PermissionHandler → IPermissionService → Redis-cached.
/// </summary>
public static class LivestockEndpoints
{
    public static RouteGroupBuilder MapLivestockEndpoints(this RouteGroupBuilder group)
    {
        group.WithTags("Livestock");
        group.RequireAuthorization();

        // ── Batch Management ───────────────────────────────────────────────────
        group.MapPost("/batches", CreateBatch)
            .WithName("CreateBatch")
            .WithSummary("Create a new animal batch/group")
            .Produces<Guid>(201)
            .Produces(422)
            .RequireAuthorization("Permission:animals.create");

        group.MapGet("/batches", GetBatches)
            .WithName("GetBatches")
            .WithSummary("Get list of batches")
            .Produces<PagedBatchListDto>()
            .RequireAuthorization("Permission:animals.view");

        group.MapGet("/batches/{id:guid}", GetBatchDetails)
            .WithName("GetBatchDetails")
            .Produces<BatchDto>()
            .Produces(404)
            .RequireAuthorization("Permission:animals.view");

        group.MapPost("/batches/{id:guid}/assign", AssignAnimalsToBatch)
            .WithName("AssignAnimalsToBatch")
            .WithSummary("Bulk assign animals to a batch")
            .Produces(204)
            .Produces(404)
            .RequireAuthorization("Permission:animals.edit");

        // ── Animal CRUD ────────────────────────────────────────────────────────
        group.MapGet("/animals", GetAnimalList)
            .WithName("GetAnimalList")
            .WithSummary("Get paginated list of animals")
            .WithDescription("Supports filtering by farm, shed, species, sex, status, and free-text search. Sorted and paginated.")
            .Produces<PagedAnimalListDto>()
            .RequireAuthorization("Permission:animals.view");

        group.MapGet("/animals/{id:guid}", GetAnimalById)
            .WithName("GetAnimalById")
            .WithSummary("Get full animal detail including weight records, breeding records, and photos")
            .Produces<AnimalDto>()
            .Produces(404)
            .RequireAuthorization("Permission:animals.view");

        group.MapPost("/animals", RegisterAnimal)
            .WithName("RegisterAnimal")
            .WithSummary("Register a new animal")
            .Produces<AnimalDto>(201)
            .Produces(422)
            .RequireAuthorization("Permission:animals.create");

        group.MapPut("/animals/{id:guid}", UpdateAnimal)
            .WithName("UpdateAnimal")
            .WithSummary("Update existing animal details")
            .Produces<AnimalDto>(200)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        group.MapDelete("/animals/{id:guid}", DeleteAnimal)
            .WithName("DeleteAnimal")
            .WithSummary("Soft-delete an animal (IsDeleted = true, data retained)")
            .Produces(204)
            .Produces(404)
            .RequireAuthorization("Permission:animals.delete");

        // ── Weight Records ─────────────────────────────────────────────────────
        group.MapGet("/animals/{id:guid}/weights", GetWeightHistory)
            .WithName("GetAnimalWeightHistory")
            .WithSummary("Get chronological weight history for an animal")
            .Produces<IReadOnlyList<WeightRecordDto>>()
            .Produces(404)
            .RequireAuthorization("Permission:animals.view");

        group.MapPost("/animals/{id:guid}/weights", RecordWeight)
            .WithName("RecordAnimalWeight")
            .WithSummary("Record a new weight for an animal")
            .Produces<WeightRecordDto>(201)
            .Produces(400) // Domain validation error
            .Produces(404)
            .RequireAuthorization("Permission:animals.edit|animals.create");

        // ── Body Condition Score ───────────────────────────────────────────────
        group.MapPost("/animals/{id:guid}/bcs", RecordBcs)
            .WithName("RecordBodyConditionScore")
            .WithSummary("Record a BCS for an animal")
            .Produces<BcsRecordDto>(201)
            .Produces(400)
            .Produces(404)
            .RequireAuthorization("Permission:animals.edit|animals.create");

        // ── Status Transitions ─────────────────────────────────────────────────
        group.MapPost("/animals/{id:guid}/sell", SellAnimal)
            .WithName("SellAnimal")
            .WithSummary("Record animal sale — transitions status to Sold")
            .Produces(204)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.sell");

        group.MapPost("/animals/{id:guid}/quarantine", QuarantineAnimal)
            .WithName("QuarantineAnimal")
            .WithSummary("Place animal under quarantine")
            .Produces(204)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.quarantine");

        group.MapPost("/animals/{id:guid}/release-quarantine", ReleaseFromQuarantine)
            .WithName("ReleaseAnimalFromQuarantine")
            .WithSummary("Release animal from quarantine back to Active")
            .Produces(204)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.quarantine");

        group.MapPost("/animals/{id:guid}/death", RecordDeath)
            .WithName("RecordAnimalDeath")
            .WithSummary("Record animal death with cause")
            .Produces(204)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        group.MapPost("/animals/{id:guid}/reverse-exit", ReverseExit)
            .WithName("ReverseAnimalExit")
            .WithSummary("Undo a sale or death recorded by mistake — the animal is back on the farm and finance, health and feeding are restored")
            .Produces<ReverseAnimalExitResult>(200)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.delete");

        group.MapPost("/animals/{id:guid}/transfer", TransferAnimal)
            .WithName("TransferAnimal")
            .WithSummary("Transfer animal to a different location (Shed/Pen)")
            .Produces(204)
            .Produces(404)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        // ── Photos ─────────────────────────────────────────────────────────────
        group.MapPost("/animals/{id:guid}/photos", AddPhoto)
            .WithName("AddAnimalPhoto")
            .WithSummary("Register an S3 photo URL on the animal after client upload")
            .Produces<AnimalPhotoDto>(201)
            .Produces(422)
            .RequireAuthorization("Permission:animals.create");

        group.MapPost("/animals/{id:guid}/photos/upload", UploadPhoto)
            .WithName("UploadAnimalPhoto")
            .WithSummary("Directly upload a photo file via multipart/form-data")
            .DisableAntiforgery()
            .Produces<AnimalPhotoDto>(201)
            .Produces(400)
            .Produces(422)
            .RequireAuthorization("Permission:animals.create");

        // ── Breeding ───────────────────────────────────────────────────────────
        group.MapPost("/animals/{id:guid}/breeding", RecordMating)
            .WithName("RecordMating")
            .WithSummary("Record a mating event")
            .Produces(204)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        group.MapPut("/animals/{id:guid}/breeding/{recordId:guid}/pregnancy", ConfirmPregnancy)
            .WithName("ConfirmPregnancy")
            .WithSummary("Confirm pregnancy for a breeding record")
            .Produces(204)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        group.MapPut("/animals/{id:guid}/breeding/{recordId:guid}/calving", RecordCalving)
            .WithName("RecordCalving")
            .WithSummary("Record calving outcome")
            .Produces(204)
            .Produces(422)
            .RequireAuthorization("Permission:animals.edit");

        // ── Sell or keep? ──
        group.MapGet("/animals/{id:guid}/sell-or-keep", GetAnimalSellOrKeep)
            .WithName("GetAnimalSellOrKeep")
            .WithSummary("Sell-or-keep advice for one animal on the farm, with its day-by-day profit projection")
            .Produces<SellOrKeepAdvice>()
            .Produces(404)
            .RequireAuthorization("Permission:animals.view");

        group.MapGet("/animals/{id:guid}/fattening-plan", GetAnimalFatteningPlan)
            .WithName("GetAnimalFatteningPlan")
            .WithSummary("The Sell-or-keep projection for one animal with optional what-if overrides (price per kg live, extra per head, gain per day, feed / labour & overhead / health per day, days ahead, growth slowdown %)")
            .Produces<FatteningPlan>()
            .Produces(404)
            .RequireAuthorization("Permission:animals.view");

        group.MapGet("/farms/{farmId:guid}/sell-or-keep", GetFarmSellOrKeep)
            .WithName("GetFarmSellOrKeep")
            .WithSummary("Sell-or-keep advice for every animal on a farm (optionally one batch)")
            .Produces<IReadOnlyList<SellOrKeepAdvice>>()
            .RequireAuthorization("Permission:animals.view");

        return group;
    }

    private static async Task<IResult> GetAnimalSellOrKeep(Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var advice = await sender.Send(new GetAnimalSellOrKeepQuery(id), cancellationToken);
        return advice is null ? Results.NotFound() : Results.Ok(advice);
    }

    private static async Task<IResult> GetAnimalFatteningPlan(
        Guid id,
        ISender sender,
        [FromQuery] decimal? pricePerKg = null,
        [FromQuery] decimal? perHead = null,
        [FromQuery] decimal? adg = null,
        [FromQuery] decimal? feedPerDay = null,
        [FromQuery] decimal? labourPerDay = null,
        [FromQuery] decimal? healthPerDay = null,
        [FromQuery] int? horizonDays = null,
        [FromQuery] decimal? growthSlowdownPercent = null,
        CancellationToken cancellationToken = default)
    {
        var overrides = new SellOrKeepOverrides
        {
            PricePerKgBdt = pricePerKg,
            PerHeadBdt = perHead,
            AdgKgPerDay = adg,
            FeedPerDayBdt = feedPerDay,
            LabourOverheadPerDayBdt = labourPerDay,
            HealthPerDayBdt = healthPerDay,
            HorizonDays = horizonDays,
            GrowthSlowdownPercent = growthSlowdownPercent,
        };
        var plan = await sender.Send(new GetAnimalFatteningPlanQuery(id, overrides), cancellationToken);
        return plan is null ? Results.NotFound() : Results.Ok(plan);
    }

    private static async Task<IResult> GetFarmSellOrKeep(
        Guid farmId, ISender sender, [FromQuery] Guid? batchId = null, CancellationToken cancellationToken = default)
    {
        var advice = await sender.Send(new GetFarmSellOrKeepQuery(farmId, batchId), cancellationToken);
        return Results.Ok(advice);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // HANDLERS
    // ══════════════════════════════════════════════════════════════════════════

    private static async Task<IResult> GetAnimalList(
        ISender sender,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? farmId = null,
        [FromQuery] Guid? batchId = null,
        [FromQuery] Guid? shedId = null,
        [FromQuery] Guid? penId = null,
        [FromQuery] AnimalSpecies? species = null,
        [FromQuery] AnimalSex? sex = null,
        [FromQuery] AnimalStatus? status = null,
        [FromQuery] string? search = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDesc = false,
        [FromQuery] AnimalPresence? presence = null,
        [FromQuery] bool onFarmOnly = false,
        CancellationToken cancellationToken = default)
    {
        // presence=OnFarm|LeftFarm (omitted = all, the history default). onFarmOnly=true is an alias
        // for presence=OnFarm used by pickers for new actions.
        if (onFarmOnly && presence is null) presence = AnimalPresence.OnFarm;

        var result = await sender.Send(
            new GetAnimalListQuery(pageNumber, pageSize, farmId, batchId, shedId, penId, species, sex, status, search, sortBy, sortDesc, presence),
            cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetAnimalById(
        Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var animal = await sender.Send(new GetAnimalByIdQuery(id), cancellationToken);
        return animal is null ? Results.NotFound() : Results.Ok(animal);
    }

    private static async Task<IResult> RegisterAnimal(
        IMediator mediator,
        [FromBody] RegisterAnimalCommand command,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(command, cancellationToken);
        return Results.Created($"/api/v1/livestock/animals/{result.Id}", result);
    }

    private static async Task<IResult> UpdateAnimal(
        IMediator mediator,
        Guid id,
        [FromBody] UpdateAnimalCommand command,
        CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return Results.BadRequest("ID mismatch in URL and body.");
            
        var result = await mediator.Send(command, cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> DeleteAnimal(
        Guid id, ISender sender, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteAnimalCommand(id), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetWeightHistory(
        Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var records = await sender.Send(new GetAnimalWeightHistoryQuery(id), cancellationToken);
        return Results.Ok(records);
    }

    private static async Task<IResult> RecordWeight(
        Guid id,
        [FromBody] RecordWeightRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RecordWeightCommand(id, request.WeightKg, request.RecordedDate, request.Notes, request.Method, request.LengthInch, request.GirthInch),
            cancellationToken);
        return Results.Created($"/api/v1/livestock/animals/{id}/weights/{result.Id}", result);
    }

    private static async Task<IResult> SellAnimal(
        Guid id,
        [FromBody] SellAnimalRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(new SellAnimalCommand(id, request.SalePriceBdt, request.SaleDate, request.BuyerName, request.SaleWeightKg, request.Credit, request.AllowDuringMeatWithdrawal, request.MoneyAccountId), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> QuarantineAnimal(
        Guid id,
        [FromBody] QuarantineAnimalRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(new QuarantineAnimalCommand(id, request.Reason), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ReleaseFromQuarantine(
        Guid id, ISender sender, CancellationToken cancellationToken)
    {
        await sender.Send(new ReleaseFromQuarantineCommand(id), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RecordDeath(
        Guid id,
        [FromBody] RecordDeathRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(
            new RecordAnimalDeathCommand(id, request.Cause, request.DeathDate, request.Notes, request.AllowDuringMeatWithdrawal),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ReverseExit(
        Guid id,
        [FromBody] ReverseExitRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        Results.Ok(await sender.Send(new ReverseAnimalExitCommand(id, request.Reason), cancellationToken));

    private static async Task<IResult> TransferAnimal(
        Guid id,
        [FromBody] TransferAnimalRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(
            new TransferAnimalCommand(id, request.ToShedId, request.ToPenId, request.TransferDate, request.Reason),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> AddPhoto(
        Guid id,
        [FromBody] AddPhotoRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new AddAnimalPhotoCommand(id, request.PhotoUrl, request.Caption),
            cancellationToken);
        return Results.Created($"/api/v1/livestock/animals/{id}/photos/{result.Id}", result);
    }

    private static async Task<IResult> UploadPhoto(
        Guid id,
        [FromForm] IFormFile file,
        [FromForm] string? caption,
        ISender sender,
        CancellationToken cancellationToken)
    {
        using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new UploadAnimalPhotoCommand(id, stream, file.FileName, file.ContentType, caption),
            cancellationToken);
        return Results.Created($"/api/v1/livestock/animals/{id}/photos/{result.Id}", result);
    }

    private static async Task<IResult> RecordMating(
        Guid id,
        [FromBody] RecordMatingRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(new RecordMatingCommand(id, request.MatingDate, request.SireAnimalId, request.SireExternalId, request.IsArtificialInsemination), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ConfirmPregnancy(
        Guid id,
        Guid recordId,
        [FromBody] ConfirmPregnancyRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(new ConfirmPregnancyCommand(id, recordId, request.ConfirmDate, request.ExpectedCalvingDate), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RecordCalving(
        Guid id,
        Guid recordId,
        [FromBody] RecordCalvingRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        await sender.Send(new RecordCalvingCommand(id, recordId, request.CalvingDate, request.Outcome, request.CalvesCount), cancellationToken);
        return Results.NoContent();
    }

    // ── Handlers: Batches & BCS ──────────────────────────────────────────

    private static async Task<IResult> CreateBatch([FromBody] CreateBatchCommand command, IMediator mediator)
    {
        var resultId = await mediator.Send(command);
        return Results.Created($"/api/v1/livestock/batches/{resultId}", resultId);
    }

    private static async Task<IResult> GetBatches([AsParameters] GetBatchesQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetBatchDetails([FromRoute] Guid id, IMediator mediator)
    {
        var result = await mediator.Send(new GetBatchDetailsQuery(id));
        return result is not null ? Results.Ok(result) : Results.NotFound();
    }

    private static async Task<IResult> AssignAnimalsToBatch([FromRoute] Guid id, [FromBody] List<Guid> animalIds, IMediator mediator)
    {
        await mediator.Send(new AssignAnimalsToBatchCommand(id, animalIds));
        return Results.NoContent();
    }

    private static async Task<IResult> RecordBcs([FromRoute] Guid id, [FromBody] RecordBcsRequest request, IMediator mediator)
    {
        var command = new RecordBcsCommand(id, request.Score, request.RecordedDate, request.Notes);
        var result = await mediator.Send(command);
        return Results.Created($"/api/v1/livestock/animals/{id}/bcs", result);
    }
}

// ── Request bodies (simple records — not commands, to decouple route param binding) ──

/// <summary>
/// Weight recording request body: a scale kg, or a tape measure (Method = Tape, LengthInch + GirthInch,
/// inches) whose kg the server computes. A kg sent with Tape is ignored.
/// </summary>
public sealed record RecordWeightRequest(
    decimal? WeightKg,
    DateOnly RecordedDate,
    string? Notes,
    WeightMethod? Method = null,
    decimal? LengthInch = null,
    decimal? GirthInch = null);

/// <summary>Sale request body.</summary>
public sealed record SellAnimalRequest(decimal SalePriceBdt, DateOnly SaleDate, string? BuyerName, decimal? SaleWeightKg, Farm360.Contracts.Finance.CreditTermsRequest? Credit = null, bool AllowDuringMeatWithdrawal = false, Guid? MoneyAccountId = null);

/// <summary>Quarantine request body.</summary>
public sealed record QuarantineAnimalRequest(string Reason);

/// <summary>Death recording request body.</summary>
public sealed record RecordDeathRequest(DisposalReason Cause, DateOnly DeathDate, string? Notes, bool AllowDuringMeatWithdrawal = false);

/// <summary>Undo sale/death request body.</summary>
public sealed record ReverseExitRequest(string Reason);

/// <summary>Location transfer request body.</summary>
public sealed record TransferAnimalRequest(Guid? ToShedId, Guid? ToPenId, DateOnly TransferDate, string? Reason);

/// <summary>Photo registration request body (URL from S3 upload).</summary>
public sealed record AddPhotoRequest(string PhotoUrl, string? Caption);

public sealed record RecordMatingRequest(DateOnly MatingDate, Guid? SireAnimalId, string? SireExternalId, bool IsArtificialInsemination);
public sealed record ConfirmPregnancyRequest(DateOnly ConfirmDate, DateOnly ExpectedCalvingDate);
public sealed record RecordCalvingRequest(DateOnly CalvingDate, string Outcome, int CalvesCount);
public sealed record RecordBcsRequest(decimal Score, DateOnly RecordedDate, string? Notes);
