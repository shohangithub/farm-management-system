using Farm360.Application.Common.Behaviors;
using Farm360.Application.Common.Interfaces;
using Farm360.Domain.Health.Interfaces.Repositories;
using Farm360.Domain.Livestock.Repositories;
using FluentValidation;
using MediatR;

namespace Farm360.Application.Health.Tasks;

/// <summary>Marks one or more health tasks as given (medicine/vaccine) or done (care task).</summary>
public sealed record CompleteHealthTasksCommand(
    IReadOnlyList<Guid> EventIds,
    DateOnly Date,
    string? Notes,
    // The dose actually given, per task, when it was changed by hand (in the task's dose unit).
    IReadOnlyList<HealthTaskDoseGiven>? Doses = null,
    // The user saw that stock does not cover the doses and records them anyway.
    bool AllowWithoutStock = false
) : IRequest, ITransactionalCommand;

/// <summary>The dose given for one task, set by hand at completion.</summary>
public sealed record HealthTaskDoseGiven(Guid EventId, decimal Dose);

public sealed class CompleteHealthTasksCommandValidator : AbstractValidator<CompleteHealthTasksCommand>
{
    public CompleteHealthTasksCommandValidator(IFarmClock? clock = null)
    {
        clock ??= Farm360.Application.Common.Time.FarmClock.System;
        RuleFor(c => c.EventIds)
            .NotEmpty().WithMessage("Choose at least one task.")
            .Must(ids => ids.Count <= 500).WithMessage("Up to 500 tasks can be marked at once.");
        RuleFor(c => c.Notes).MaximumLength(1000);
        RuleFor(c => c.Date)
            .LessThanOrEqualTo(_ => clock.Today)
            .WithMessage("The date cannot be in the future.");
        RuleForEach(c => c.Doses).ChildRules(d =>
        {
            d.RuleFor(x => x.Dose).GreaterThan(0).LessThanOrEqualTo(100_000).WithMessage("The dose given must be more than 0.");
        });
    }
}

internal sealed class CompleteHealthTasksCommandHandler(IHealthTaskCompletionService completion)
    : IRequestHandler<CompleteHealthTasksCommand>
{
    public Task Handle(CompleteHealthTasksCommand request, CancellationToken cancellationToken) =>
        completion.CompleteAsync(request.EventIds, request.Date, request.Notes,
            new HealthTaskCompletionOptions(
                request.Doses?.GroupBy(d => d.EventId).ToDictionary(g => g.Key, g => g.Last().Dose),
                request.AllowWithoutStock),
            cancellationToken);
}

/// <summary>Skips a health task with a reason; a repeating task is scheduled again from the skip date.</summary>
public sealed record SkipHealthTaskCommand(Guid EventId, DateOnly Date, string Reason) : IRequest, ITransactionalCommand;

public sealed class SkipHealthTaskCommandValidator : AbstractValidator<SkipHealthTaskCommand>
{
    public SkipHealthTaskCommandValidator(IFarmClock? clock = null)
    {
        clock ??= Farm360.Application.Common.Time.FarmClock.System;
        RuleFor(c => c.EventId).NotEmpty();
        RuleFor(c => c.Reason)
            .NotEmpty().WithMessage("Please give a reason for skipping.")
            .MaximumLength(500);
        RuleFor(c => c.Date)
            .LessThanOrEqualTo(_ => clock.Today)
            .WithMessage("The date cannot be in the future.");
    }
}

internal sealed class SkipHealthTaskCommandHandler(IHealthTaskCompletionService completion)
    : IRequestHandler<SkipHealthTaskCommand>
{
    public Task Handle(SkipHealthTaskCommand request, CancellationToken cancellationToken) =>
        completion.SkipAsync(request.EventId, request.Date, request.Reason, cancellationToken);
}

/// <summary>Moves a health task that is still due to another day.</summary>
public sealed record RescheduleHealthTaskCommand(Guid EventId, DateOnly NewDate) : IRequest;

public sealed class RescheduleHealthTaskCommandValidator : AbstractValidator<RescheduleHealthTaskCommand>
{
    public RescheduleHealthTaskCommandValidator()
    {
        RuleFor(c => c.EventId).NotEmpty();
        RuleFor(c => c.NewDate).NotEmpty();
    }
}

internal sealed class RescheduleHealthTaskCommandHandler(
    IVaccinationRepository vaccinations,
    IAnimalRepository animals,
    IUnitOfWork unitOfWork,
    IFarmClock? clock = null) : IRequestHandler<RescheduleHealthTaskCommand>
{
    private readonly IFarmClock _clock = clock ?? Farm360.Application.Common.Time.FarmClock.System;

    public async Task Handle(RescheduleHealthTaskCommand request, CancellationToken cancellationToken)
    {
        var task = await vaccinations.GetEventByIdAsync(request.EventId, cancellationToken)
            ?? throw new KeyNotFoundException($"Health task '{request.EventId}' was not found.");
        var animal = await animals.GetByIdAsync(task.AnimalId, cancellationToken)
            ?? throw new KeyNotFoundException($"The animal for this health task ({task.AnimalId}) was not found.");
        animal.EnsureOnFarm("a health task");

        task.Reschedule(request.NewDate, _clock.TodayForFarm(task.TenantId, animal.FarmId));
        vaccinations.UpdateEvent(task);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
