using Farm360.Application.Common.Interfaces;
using Farm360.Application.Health.DTOs;
using Farm360.Application.Health.Withdrawals;
using MediatR;

namespace Farm360.Application.Health.Queries.SpecializedReports;

/// <summary>
/// Animals on the farm whose milk must not be used today: treatments logged by hand and protocol /
/// deworming doses given from Today's tasks alike, each with the first day the milk is safe again.
/// </summary>
public sealed record GetMilkWithdrawalAnimalsQuery(Guid FarmId) : IRequest<IReadOnlyList<MilkWithdrawalDto>>;

internal sealed class GetMilkWithdrawalAnimalsQueryHandler(
    IWithdrawalRecordSource source,
    ITenantService tenantService,
    IFarmClock? clock = null)
    : IRequestHandler<GetMilkWithdrawalAnimalsQuery, IReadOnlyList<MilkWithdrawalDto>>
{
    private readonly IFarmClock _clock = clock ?? Farm360.Application.Common.Time.FarmClock.System;

    public async Task<IReadOnlyList<MilkWithdrawalDto>> Handle(GetMilkWithdrawalAnimalsQuery request, CancellationToken cancellationToken)
    {
        var today = _clock.TodayForFarm(tenantService.TenantId, request.FarmId);
        var records = await source.GetActiveForFarmAsync(request.FarmId, today, cancellationToken);

        return records
            .Where(r => r.MilkDays > 0 && (r.Ongoing || r.MilkSafeFrom > today))
            .Select(r => new MilkWithdrawalDto(
                r.AnimalId,
                r.AnimalTag,
                r.RecordId,
                r.Medicine,
                r.GivenOn,
                r.MilkDays,
                // A course still running: counted from today until it is finished.
                r.MilkSafeFrom ?? today.AddDays(r.MilkDays),
                r.Source == WithdrawalSource.Treatment ? "treatment" : "task",
                r.Ongoing))
            .OrderBy(d => d.SafeToMilkDate)
            .ThenBy(d => d.AnimalTag, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
