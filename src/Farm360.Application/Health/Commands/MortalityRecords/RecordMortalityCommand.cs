using Farm360.Application.Common.Exceptions;
using Farm360.Application.Common.Interfaces;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Health.Interfaces.Repositories;
using Farm360.Domain.Livestock;
using Farm360.Domain.Livestock.Repositories;
using FluentValidation;
using MediatR;

namespace Farm360.Application.Health.Commands.MortalityRecords;

public sealed record RecordMortalityCommand(
    Guid AnimalId,
    DateOnly DeathDate,
    CauseOfDeath CauseOfDeath,
    string? DiseaseName,
    string? PostMortemNotes,
    decimal? EstimatedEconomicLossBdt,
    Guid? DiseaseIncidentId,
    // Slaughter inside a medicine's meat withdrawal period: the user saw the warning and confirmed.
    bool AllowDuringMeatWithdrawal = false
) : IRequest<Guid>, Farm360.Application.Common.Behaviors.ITransactionalCommand;

public sealed class RecordMortalityCommandValidator : AbstractValidator<RecordMortalityCommand>
{
    public RecordMortalityCommandValidator(IFarmClock? clock = null)
    {
        clock ??= Farm360.Application.Common.Time.FarmClock.System;
        RuleFor(x => x.AnimalId).NotEmpty();
        RuleFor(x => x.DeathDate).NotEmpty()
            .LessThanOrEqualTo(_ => clock.Today)
            .WithMessage("Death date cannot be in the future.");
        RuleFor(x => x.CauseOfDeath).IsInEnum();
        
        RuleFor(x => x.DiseaseName)
            .NotEmpty()
            .When(x => x.CauseOfDeath == CauseOfDeath.Disease)
            .WithMessage("DiseaseName is required when CauseOfDeath is Disease.");
    }
}

internal sealed class RecordMortalityCommandHandler : IRequestHandler<RecordMortalityCommand, Guid>
{
    private readonly IMortalityRecordRepository _repository;
    private readonly IAnimalRepository _animalRepository;
    private readonly ITenantService _tenantService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public RecordMortalityCommandHandler(
        IMortalityRecordRepository repository,
        IAnimalRepository animalRepository,
        ITenantService tenantService,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        MediatR.IPublisher publisher,
        Farm360.Application.Health.Withdrawals.IWithdrawalStatusService? withdrawals = null)
    {
        _withdrawals = withdrawals;
        _repository = repository;
        _animalRepository = animalRepository;
        _tenantService = tenantService;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _publisher = publisher;
    }

    private readonly MediatR.IPublisher _publisher;
    private readonly Farm360.Application.Health.Withdrawals.IWithdrawalStatusService? _withdrawals;

    public async Task<Guid> Handle(RecordMortalityCommand request, CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId ?? Guid.Empty;

        var animal = await _animalRepository.GetByIdAsync(request.AnimalId, cancellationToken)
            ?? throw new NotFoundException(nameof(Animal), request.AnimalId);

        if (animal.Status == Farm360.Domain.Livestock.Enums.AnimalStatus.Dead ||
            await _repository.ExistsByAnimalIdAsync(request.AnimalId, cancellationToken))
        {
            throw new InvalidOperationException($"A mortality record already exists for animal '{animal.Tag.TagId}'.");
        }

        // Food safety: slaughtered for meat while a medicine's meat withdrawal still runs needs confirming.
        if (request.CauseOfDeath == CauseOfDeath.Slaughter && _withdrawals is not null)
        {
            await _withdrawals.EnsureMeatSafeOrConfirmedAsync(animal.Id, animal.Tag.TagId, request.DeathDate,
                request.AllowDuringMeatWithdrawal, cancellationToken);
        }

        var disposalReason = request.CauseOfDeath switch
        {
            CauseOfDeath.Disease => Farm360.Domain.Livestock.Enums.DisposalReason.Disease,
            CauseOfDeath.Accident => Farm360.Domain.Livestock.Enums.DisposalReason.Accident,
            CauseOfDeath.NaturalCauses => Farm360.Domain.Livestock.Enums.DisposalReason.NaturalDeath,
            CauseOfDeath.Slaughter => Farm360.Domain.Livestock.Enums.DisposalReason.Slaughter,
            _ => Farm360.Domain.Livestock.Enums.DisposalReason.Unknown
        };

        // Closes the pen/shed movement at the death date; the mortality record below is kept as history.
        animal.RecordDeath(disposalReason, request.DeathDate, request.PostMortemNotes, currentUserId);

        var record = MortalityRecord.Record(
            _tenantService.TenantId,
            request.AnimalId,
            request.DeathDate,
            request.CauseOfDeath,
            request.DiseaseName,
            request.PostMortemNotes,
            request.EstimatedEconomicLossBdt,
            request.DiseaseIncidentId,
            currentUserId);

        _repository.Add(record);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Finance writes the animal off the livestock asset; Feeding stops its plans.
        var died = animal.DomainEvents.OfType<Farm360.Domain.Livestock.Events.AnimalDiedEvent>().FirstOrDefault();
        if (died != null)
        {
            await _publisher.Publish(died, cancellationToken);
        }

        return record.Id;
    }
}
