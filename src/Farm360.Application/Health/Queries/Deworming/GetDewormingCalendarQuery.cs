using Farm360.Application.Common.Models;
using Farm360.Application.Health.DTOs;
using Farm360.Domain.Health.Interfaces.Repositories;
using MediatR;

namespace Farm360.Application.Health.Queries.Deworming;

public sealed record GetDewormingCalendarQuery(
    Guid FarmId,
    int PageNumber = 1, 
    int PageSize = 10
) : IRequest<PagedResult<DewormingCalendarEventDto>>;

internal sealed class GetDewormingCalendarQueryHandler(
    IVaccinationRepository repository,
    Farm360.Application.Health.Tasks.IHealthDoseLookup? doses = null)
    : IRequestHandler<GetDewormingCalendarQuery, PagedResult<DewormingCalendarEventDto>>
{
    public async Task<PagedResult<DewormingCalendarEventDto>> Handle(GetDewormingCalendarQuery request, CancellationToken cancellationToken)
    {
        var (items, count) = await repository.GetDewormingEventsAsync(
            request.FarmId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        var doseInfo = doses is null
            ? new Dictionary<Guid, Farm360.Application.Health.Tasks.TaskDoseInfo>()
            : await doses.ForEventsAsync(items.Select(x => x.Event).ToList(), cancellationToken);

        var dtos = items.Select(x =>
        {
            var info = doseInfo.GetValueOrDefault(x.Event.Id);
            var r = info?.Resolution;
            return new DewormingCalendarEventDto(
                x.Event.Id,
                x.Event.AnimalId,
                x.AnimalTag,
                x.Event.VaccineName,
                x.Event.ScheduledDate,
                x.Event.Status,
                r?.Quantity ?? x.Event.DosageQuantity,
                info?.Unit ?? x.Event.DoseUnit,
                r?.IsWeightBased ?? false,
                r?.WeightKg,
                r?.WeightEstimated ?? false,
                r?.Status ?? Farm360.Domain.Health.Enums.DoseStatus.NotSet,
                x.Event.AdministeredDate,
                x.Event.MeatSafeFrom,
                x.Event.MilkSafeFrom);
        }).ToList();

        return new PagedResult<DewormingCalendarEventDto>(dtos, count, request.PageNumber, request.PageSize);
    }
}
