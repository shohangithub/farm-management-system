using Farm360.Application.Health.DTOs;
using Farm360.Application.Health.Mappings;
using Farm360.Application.Livestock.Queries;
using Farm360.Domain.Health.Interfaces.Repositories;
using FluentValidation;
using MediatR;

namespace Farm360.Application.Health.Queries.AnimalHealth;

public sealed record AnimalHealthHistoryDto(
    IReadOnlyList<VaccinationEventDto> Vaccinations,
    IReadOnlyList<MedicalTreatmentDto> Treatments
);

public sealed record GetAnimalHealthHistoryQuery(Guid AnimalId) : IRequest<AnimalHealthHistoryDto>;

public sealed class GetAnimalHealthHistoryQueryValidator : AbstractValidator<GetAnimalHealthHistoryQuery>
{
    public GetAnimalHealthHistoryQueryValidator()
    {
        RuleFor(q => q.AnimalId).NotEmpty();
    }
}

internal sealed class GetAnimalHealthHistoryQueryHandler(
    IVaccinationRepository vaccinationRepository,
    IMedicalTreatmentRepository medicalTreatmentRepository,
    IAnimalTagNames? tags = null,
    Farm360.Application.Health.Tasks.IHealthDoseLookup? doses = null) : IRequestHandler<GetAnimalHealthHistoryQuery, AnimalHealthHistoryDto>
{
    public async Task<AnimalHealthHistoryDto> Handle(GetAnimalHealthHistoryQuery request, CancellationToken cancellationToken)
    {
        var vaccinations = await vaccinationRepository.GetEventsByAnimalIdAsync(request.AnimalId, cancellationToken);
        var treatments = await medicalTreatmentRepository.GetByAnimalIdAsync(request.AnimalId, cancellationToken);
        var tag = (await tags.TagsForAsync([request.AnimalId], cancellationToken)).GetValueOrDefault(request.AnimalId);

        var doseInfo = doses is null
            ? new Dictionary<Guid, Farm360.Application.Health.Tasks.TaskDoseInfo>()
            : await doses.ForEventsAsync(vaccinations.ToList(), cancellationToken);

        return new AnimalHealthHistoryDto(
            vaccinations.Select(v => v.ToDto(tag, doseInfo.GetValueOrDefault(v.Id))).ToList(),
            treatments.Select(t => t.ToDto(tag)).ToList()
        );
    }
}
