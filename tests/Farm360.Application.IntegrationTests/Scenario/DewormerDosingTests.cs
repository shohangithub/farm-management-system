using System.Text.Json;
using Farm360.Application.Health.Commands.VaccinationProtocols;
using Farm360.Application.Health.Dosing;
using Farm360.Application.Health.Queries.SpecializedReports;
using Farm360.Application.Health.Tasks;
using Farm360.Application.Health.Withdrawals;
using Farm360.Application.IntegrationTests.Infrastructure;
using Farm360.Application.Inventory.Commands.InventoryItems;
using Farm360.Application.Inventory.Commands.StockTransactions;
using Farm360.Application.Livestock.Commands;
using Farm360.Application.Reporting.Model;
using Farm360.Application.Reporting.Services;
using Farm360.Domain.Exceptions;
using Farm360.Domain.Finance;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Inventory;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Livestock.Enums;
using Farm360.Persistence.Context;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Farm360.Application.IntegrationTests.Scenario;

/// <summary>
/// The owner's Renadex-DS bolus end to end on SQL Server: the leaflet's dose table and withdrawal on
/// the stock item, a deworming protocol that takes its dose from the medicine, Today's tasks, giving
/// it (stock and animal cost), the withdrawal badge, the sale confirmation and the H6 report.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DewormerDosingTests(SqlServerFixture fixture)
{
    private static readonly DateOnly Today = ScenarioHost.Today;

    [SqlServerFact]
    public async Task RenadexBolusFromLeafletToSale()
    {
        await using var host = await ScenarioHost.CreateAsync(fixture.ConnectionString);
        var s = new FarmYearScenario(host);
        await s.SetupAsync();

        // The leaflet, entered once on the stock item.
        var renadex = await host.SendAsync(new CreateInventoryItemCommand(s.FarmId, "Renadex-DS", InventoryCategory.Medicine, "bolus", 2m,
            MeatWithdrawalDays: 28, MilkWithdrawalDays: 10, DoseMethod: DoseMethod.WeightBands, DoseUnitLabel: "bolus",
            DoseBands:
            [
                new DoseBandDto(21, 40, 0.25m), new DoseBandDto(41, 75, 0.5m), new DoseBandDto(76, 150, 1m),
                new DoseBandDto(151, 300, 2m), new DoseBandDto(301, 450, 3m),
            ]));
        await host.SendAsync(new RecordStockInCommand(s.FarmId, renadex, 10m, 60m, Today.AddDays(-20), InvoiceNumber: "RN-1",
            MoneyAccountId: s.CashAccountId));

        var breed = await host.InScopeAsync(async sp => await sp.GetRequiredService<ApplicationDbContext>().Breeds.Select(b => b.Id).FirstAsync());
        var bull = (await host.SendAsync(new RegisterAnimalCommand(s.FarmId, "RN-200", TagType.EarTag, AnimalSpecies.CattleBeef, breed, AnimalSex.Male,
            Today.AddYears(-2), AcquisitionType.Purchased, Today.AddDays(-60), 70_000m, null, null, null, SkipHealthProgramme: true,
            MoneyAccountId: s.CashAccountId))).Id;
        await host.SendAsync(new RecordWeightCommand(bull, 200m, Today.AddDays(-2), null));

        // Deworming every 90 days, dose and withdrawal from the medicine.
        var protocol = await host.SendAsync(new CreateVaccinationProtocolCommand("Deworming", AnimalSpecies.CattleBeef, null, true,
        [
            new CreateVaccinationProtocolStepDto("Deworm", 0, "Renadex-DS", "by mouth", renadex, null,
                RepeatEveryDays: 90, DoseMethod: DoseMethod.FromMedicine),
        ]));
        await host.SendAsync(new AssignProtocolToAnimalsCommand(protocol, [bull], Today));

        // Today's tasks: "2 bolus (weight 200 kg)".
        var task = (await host.SendAsync(new GetHealthTasksQuery(s.FarmId))).Items.Single(t => t.AnimalId == bull);
        task.Dose.Should().Be(2m);
        task.DoseUnit.Should().Be("bolus");
        task.DoseWeightKg.Should().Be(200m);
        task.DoseStatus.Should().Be(DoseStatus.ByWeight);
        task.MeatWithdrawalDays.Should().Be(28);

        await host.SendAsync(new CompleteHealthTasksCommand([task.EventId], Today, null));

        // Stock: 10 − 2 bolus; the animal carries 2 × 60 BDT.
        await host.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            (await db.Set<InventoryItem>().AsNoTracking().SingleAsync(i => i.Id == renadex)).CurrentStock.Should().Be(8m);
            (await db.Set<AnimalCostLedger>().AsNoTracking().SingleAsync(l => l.AnimalId == bull)).TotalVetCostBdt.Should().Be(120m);
            var given = await db.Set<VaccinationEvent>().AsNoTracking().SingleAsync(e => e.Id == task.EventId);
            given.MeatSafeFrom.Should().Be(Today.AddDays(28));
            given.MilkSafeFrom.Should().Be(Today.AddDays(10));
            (await db.Set<VaccinationEvent>().AsNoTracking().CountAsync(e => e.PreviousEventId == task.EventId))
                .Should().Be(1, "the next deworming is due in 90 days");
        });

        // The badge: safe for meat from +28 days, milk from +10.
        var status = await host.SendAsync(new GetAnimalWithdrawalQuery(bull));
        status.MeatWithheld.Should().BeTrue();
        status.MeatSafeFrom.Should().Be(Today.AddDays(28));
        status.MilkSafeFrom.Should().Be(Today.AddDays(10));
        (await host.SendAsync(new GetFarmWithdrawalsQuery(s.FarmId))).Should().ContainSingle(w => w.AnimalId == bull);
        (await host.SendAsync(new GetMilkWithdrawalAnimalsQuery(s.FarmId))).Should()
            .ContainSingle(m => m.AnimalId == bull && m.Source == "task" && m.SafeToMilkDate == Today.AddDays(10));

        // H6: the dose given from the protocol is listed among animals still withheld.
        var report = await host.InScopeAsync(sp => sp.GetRequiredService<IReportExecutionService>().RunAsync(
            new ReportRequest("health.treatment-withdrawal",
                new Dictionary<string, string?> { ["farmId"] = s.FarmId.ToString(), ["period"] = $"{Today.AddDays(-30):yyyy-MM-dd}..{Today:yyyy-MM-dd}" },
                ReportLanguage.En)));
        JsonSerializer.Serialize(report.Rows).Should().Contain("Renadex-DS").And.Contain("RN-200");

        // Sale before the meat-safe day: the server asks for the confirmation, then accepts it.
        var refused = await FluentActions.Awaiting(() => host.SendAsync(new SellAnimalCommand(bull, 95_000m, Today, "Hat", 200m,
            MoneyAccountId: s.CashAccountId))).Should().ThrowAsync<ConfirmationRequiredException>();
        refused.Which.Code.Should().Be(ConfirmationRequiredException.MeatWithdrawal);

        await host.SendAsync(new SellAnimalCommand(bull, 95_000m, Today, "Hat", 200m, AllowDuringMeatWithdrawal: true,
            MoneyAccountId: s.CashAccountId));
    }

    [SqlServerFact]
    public async Task StockShortBatchAsksFirstThenRecordsWithoutStock()
    {
        await using var host = await ScenarioHost.CreateAsync(fixture.ConnectionString);
        var s = new FarmYearScenario(host);
        await s.SetupAsync();

        var renadex = await host.SendAsync(new CreateInventoryItemCommand(s.FarmId, "Renadex-DS", InventoryCategory.Medicine, "bolus", 0m,
            MeatWithdrawalDays: 28, MilkWithdrawalDays: 10, DoseMethod: DoseMethod.WeightBands,
            DoseBands: [new DoseBandDto(76, 150, 1m), new DoseBandDto(151, 300, 2m)]));
        await host.SendAsync(new RecordStockInCommand(s.FarmId, renadex, 3m, 60m, Today.AddDays(-20), InvoiceNumber: "RN-2",
            MoneyAccountId: s.CashAccountId));

        var breed = await host.InScopeAsync(async sp => await sp.GetRequiredService<ApplicationDbContext>().Breeds.Select(b => b.Id).FirstAsync());
        var ids = new List<Guid>();
        foreach (var tag in new[] { "RS-1", "RS-2" })
        {
            var id = (await host.SendAsync(new RegisterAnimalCommand(s.FarmId, tag, TagType.EarTag, AnimalSpecies.CattleBeef, breed, AnimalSex.Male,
                Today.AddYears(-2), AcquisitionType.Purchased, Today.AddDays(-60), 70_000m, null, null, null, SkipHealthProgramme: true,
                MoneyAccountId: s.CashAccountId))).Id;
            await host.SendAsync(new RecordWeightCommand(id, 220m, Today.AddDays(-1), null));
            ids.Add(id);
        }

        var protocol = await host.SendAsync(new CreateVaccinationProtocolCommand("Deworming", AnimalSpecies.CattleBeef, null, true,
            [new CreateVaccinationProtocolStepDto("Deworm", 0, "Renadex-DS", "", renadex, null, DoseMethod: DoseMethod.FromMedicine)]));
        await host.SendAsync(new AssignProtocolToAnimalsCommand(protocol, ids, Today));
        var tasks = (await host.SendAsync(new GetHealthTasksQuery(s.FarmId))).Items.Select(t => t.EventId).ToList();
        tasks.Should().HaveCount(2);

        // 2 + 2 bolus needed, 3 in stock: nothing is recorded until the user confirms.
        await FluentActions.Awaiting(() => host.SendAsync(new CompleteHealthTasksCommand(tasks, Today, null)))
            .Should().ThrowAsync<ConfirmationRequiredException>().Where(e => e.Code == ConfirmationRequiredException.StockShort);

        await host.SendAsync(new CompleteHealthTasksCommand(tasks, Today, null, AllowWithoutStock: true));

        await host.InScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            (await db.Set<InventoryItem>().AsNoTracking().SingleAsync(i => i.Id == renadex)).CurrentStock
                .Should().Be(1m, "the first dose came from stock; the second was booked as bought directly");
            (await db.Set<VaccinationEvent>().AsNoTracking().CountAsync(e => tasks.Contains(e.Id) && e.Status == VaccinationStatus.Completed))
                .Should().Be(2);
        });
    }
}
