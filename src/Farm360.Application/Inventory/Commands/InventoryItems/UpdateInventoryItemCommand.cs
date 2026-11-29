using Farm360.Application.Common.Interfaces;
using Farm360.Domain.Common;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Inventory.Interfaces.Repositories;
using Farm360.Application.Health.Dosing;
using FluentValidation;
using MediatR;

namespace Farm360.Application.Inventory.Commands.InventoryItems;

public sealed record UpdateInventoryItemCommand(
    Guid Id,
    string Name,
    InventoryCategory Category,
    string UnitOfMeasure,
    decimal ReorderThreshold,
    string? StorageLocation = null,
    bool IsActive = true,
    Guid? DefaultUnitId = null,
    Guid? BaseUnitId = null,
    // Medicine information from the leaflet (medicine / vaccine only; all optional).
    int? MeatWithdrawalDays = null,
    int? MilkWithdrawalDays = null,
    Farm360.Domain.Health.Enums.DoseMethod? DoseMethod = null,
    decimal? DoseFixedAmount = null,
    decimal? DoseAmount = null,
    decimal? DosePerKg = null,
    Farm360.Domain.Health.Enums.DoseRounding DoseRounding = Farm360.Domain.Health.Enums.DoseRounding.None,
    decimal? DoseMin = null,
    decimal? DoseMax = null,
    IReadOnlyList<Farm360.Application.Health.Dosing.DoseBandDto>? DoseBands = null,
    string? DoseUnitLabel = null) : IRequest;

public sealed class UpdateInventoryItemCommandValidator : AbstractValidator<UpdateInventoryItemCommand>
{
    public UpdateInventoryItemCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.UnitOfMeasure).NotEmpty().MaximumLength(30);
        RuleFor(x => x.ReorderThreshold).GreaterThanOrEqualTo(0);
        // The leaflet's dose plan and withdrawal (medicine / vaccine).
        RuleFor(x => x.MeatWithdrawalDays).InclusiveBetween(0, 3650).When(x => x.MeatWithdrawalDays.HasValue);
        RuleFor(x => x.MilkWithdrawalDays).InclusiveBetween(0, 3650).When(x => x.MilkWithdrawalDays.HasValue);
        RuleFor(x => x.DoseMethod).Must(m => m is null or Farm360.Domain.Health.Enums.DoseMethod.Fixed or Farm360.Domain.Health.Enums.DoseMethod.Linear or Farm360.Domain.Health.Enums.DoseMethod.WeightBands)
            .WithMessage("A medicine's dose is a fixed amount, by weight, or a weight table.");
        RuleFor(x => x.DoseFixedAmount).GreaterThan(0).When(x => x.DoseMethod == Farm360.Domain.Health.Enums.DoseMethod.Fixed)
            .WithMessage("Give the dose per animal.");
        RuleFor(x => x.DoseAmount).GreaterThan(0).When(x => x.DoseMethod == Farm360.Domain.Health.Enums.DoseMethod.Linear)
            .WithMessage("Give the dose for that body weight.");
        RuleFor(x => x.DosePerKg).GreaterThan(0).When(x => x.DoseMethod == Farm360.Domain.Health.Enums.DoseMethod.Linear)
            .WithMessage("Give the body weight (kg) the dose is for.");
        RuleFor(x => x.DoseBands).NotEmpty().When(x => x.DoseMethod == Farm360.Domain.Health.Enums.DoseMethod.WeightBands)
            .WithMessage("Add at least one row to the dose table.");
        RuleFor(x => x.DoseBands).ValidBands();
        RuleFor(x => x.DoseUnitLabel).MaximumLength(30);
        RuleFor(x => x.DoseRounding).IsInEnum();
    }
}

public sealed class UpdateInventoryItemCommandHandler : IRequestHandler<UpdateInventoryItemCommand>
{
    private readonly IInventoryItemRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly Farm360.Application.Inventory.Units.IUnitService? _units;

    public UpdateInventoryItemCommandHandler(IInventoryItemRepository repository, IUnitOfWork unitOfWork, Farm360.Application.Inventory.Units.IUnitService? units = null)
    {
        _units = units;
        _repository = repository;
        _unitOfWork = unitOfWork;
    }

    public async Task Handle(UpdateInventoryItemCommand request, CancellationToken cancellationToken)
    {
        var item = await _repository.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new KeyNotFoundException($"Inventory item with ID '{request.Id}' was not found.");

        item.UpdateDetails(request.Name, request.Category, request.UnitOfMeasure, request.ReorderThreshold, request.StorageLocation);
        item.SetActiveStatus(request.IsActive);
        ApplyMedicineInfo(item, request.MeatWithdrawalDays, request.MilkWithdrawalDays, request.DoseMethod,
            request.DoseFixedAmount, request.DoseAmount, request.DosePerKg, request.DoseRounding, request.DoseMin, request.DoseMax,
            request.DoseBands, request.DoseUnitLabel);
        if (_units is not null)
            await Farm360.Application.Inventory.Units.ItemUnitLinker.ApplyAsync(_units, item, request.BaseUnitId ?? item.BaseUnitId, request.UnitOfMeasure, request.DefaultUnitId, cancellationToken);
        else
            item.SetDefaultUnit(request.DefaultUnitId);

        _repository.Update(item);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    internal static void ApplyMedicineInfo(Farm360.Domain.Inventory.InventoryItem item, int? meat, int? milk,
        Farm360.Domain.Health.Enums.DoseMethod? method, decimal? fixedAmount, decimal? amount, decimal? perKg,
        Farm360.Domain.Health.Enums.DoseRounding rounding, decimal? min, decimal? max,
        IReadOnlyList<Farm360.Application.Health.Dosing.DoseBandDto>? bands, string? unitLabel) =>
        item.SetMedicineInfo(
            Farm360.Application.Health.Dosing.DosePlanFields.MedicinePlan(method, fixedAmount, amount, perKg, rounding, min, max, bands, unitLabel),
            meat, milk, unitLabel);
}
