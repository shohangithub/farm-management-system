using Farm360.Application.Common.Interfaces;
using Farm360.Application.Finance.EventHandlers.Integration;
using Farm360.Application.Finance.Services;
using Farm360.Application.Health.Dosing;
using Farm360.Application.Health.Tasks;
using Farm360.Application.Health.Withdrawals;
using Farm360.Application.Inventory.Commands.InventoryItems;
using Farm360.Application.Inventory.EventHandlers;
using Farm360.Application.Livestock.Commands;
using Farm360.Domain.BusinessRules;
using Farm360.Domain.Exceptions;
using Farm360.Domain.Finance;
using Farm360.Domain.Finance.Enums;
using Farm360.Domain.Finance.Interfaces;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Health.Events;
using Farm360.Domain.Health.Interfaces.Repositories;
using Farm360.Domain.Inventory;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Inventory.Interfaces.Repositories;
using Farm360.Domain.Livestock;
using Farm360.Domain.Livestock.Enums;
using Farm360.Domain.Livestock.Repositories;
using Farm360.Domain.Livestock.ValueObjects;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Farm360.Application.UnitTests.Health;

/// <summary>
/// Completing a weight-band dewormer task (Renadex-DS): the dose from the medicine's leaflet, the
/// stock check for a batch, a dose set by hand, the stock deduction and animal cost, and the
/// withdrawal that follows (badge status and the sale confirmation).
/// </summary>
public sealed class DoseAndWithdrawalTests
{
    private static readonly DateOnly Today = new(2026, 11, 29);
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid FarmId = Guid.NewGuid();

    private static DoseBandTable Renadex() => DoseBandTable.Create(
    [
        new DoseBand(21, 40, 0.25m), new DoseBand(41, 75, 0.5m), new DoseBand(76, 150, 1m),
        new DoseBand(151, 300, 2m), new DoseBand(301, 450, 3m),
    ]);

    private static InventoryItem Medicine(decimal stock, decimal unitCost = 60m)
    {
        var item = new InventoryItem(Guid.NewGuid(), TenantId, FarmId, "Renadex-DS", "", InventoryCategory.Medicine, "bolus", 2m, stock, unitCost);
        item.SetMedicineInfo(DosePlan.ByBands(Renadex(), "bolus"), 28, 10);
        return item;
    }

    private static Animal AnimalOf(string tag, decimal? weightKg)
    {
        var animal = Animal.Create(TenantId, FarmId, AnimalTag.Create(tag, TagType.EarTag), AnimalSpecies.CattleBeef, Guid.NewGuid(),
            AnimalSex.Male, Today.AddYears(-2), AcquisitionType.Purchased, Today.AddDays(-100), 60_000m, null);
        if (weightKg is { } kg)
            animal.RecordWeight(Weight.Create(kg), Today.AddDays(-3), Guid.NewGuid(), null);
        return animal;
    }

    private static VaccinationEvent DewormTask(Animal animal, InventoryItem item)
    {
        var protocol = VaccinationProtocol.Create(TenantId, "Deworming", AnimalSpecies.CattleBeef, null, isDeworming: true);
        var step = protocol.AddStep("Deworm", 0, "Renadex-DS", "by mouth", item.Id, null,
            new ProtocolStepOptions(RepeatEveryDays: 90, Method: DoseMethod.FromMedicine));
        return VaccinationEvent.ScheduleFromStep(TenantId, animal.Id, protocol.Id, step, Today, null);
    }

    private sealed record Harness(HealthTaskCompletionService Service, List<VaccinationAdministeredEvent> Published);

    private static Harness Completion(InventoryItem item, params (Animal Animal, VaccinationEvent Task)[] tasks)
    {
        var repo = new Mock<IVaccinationRepository>();
        var animals = new Mock<IAnimalRepository>();
        foreach (var (animal, task) in tasks)
        {
            repo.Setup(r => r.GetEventByIdAsync(task.Id, It.IsAny<CancellationToken>())).ReturnsAsync(task);
            animals.Setup(a => a.GetByIdAsync(animal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(animal);
        }

        repo.Setup(r => r.GetEventsByAnimalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([.. tasks.Select(t => t.Task)]);

        var items = new Mock<IInventoryItemRepository>();
        items.Setup(i => i.GetByIdAsync(item.Id, It.IsAny<CancellationToken>())).ReturnsAsync(item);

        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(Guid.NewGuid());
        var clock = new Mock<IFarmClock>();
        clock.Setup(c => c.TodayForFarm(It.IsAny<Guid>(), It.IsAny<Guid>())).Returns(Today);

        var published = new List<VaccinationAdministeredEvent>();
        var publisher = new Mock<IPublisher>();
        publisher.Setup(p => p.Publish(It.IsAny<VaccinationAdministeredEvent>(), It.IsAny<CancellationToken>()))
            .Callback<VaccinationAdministeredEvent, CancellationToken>((e, _) => published.Add(e))
            .Returns(Task.CompletedTask);

        var service = new HealthTaskCompletionService(repo.Object, animals.Object, user.Object,
            new Mock<IUnitOfWork>().Object, publisher.Object, clock.Object, items.Object);
        return new Harness(service, published);
    }

    // ── Completing tasks ───────────────────────────────────────────────────────

    [Fact]
    public void An_unweighed_animal_gets_no_guessed_dewormer_dose()
    {
        var weight = Farm360.Application.Health.Tasks.DoseWeight.For(null);
        var resolution = DosePlan.ByBands(Renadex(), "bolus").Resolve(weight.WeightKg > 0 ? weight.WeightKg : null);

        resolution.Status.Should().Be(DoseStatus.NoWeight);
        resolution.Quantity.Should().BeNull();
        resolution.NeedsManualDose.Should().BeTrue();
    }

    [Fact]
    public async Task Completing_TakesTheDoseFromTheMedicinesTable_AndStoresTheSafeDates()
    {
        var item = Medicine(stock: 10m);
        var animal = AnimalOf("R-200", 200m);
        var task = DewormTask(animal, item);
        var h = Completion(item, (animal, task));

        await h.Service.CompleteAsync([task.Id], Today, null);

        task.Status.Should().Be(VaccinationStatus.Completed);
        task.DosageQuantity.Should().Be(2m);
        task.DoseWeightKg.Should().Be(200m);
        task.MeatSafeFrom.Should().Be(Today.AddDays(28));
        task.MilkSafeFrom.Should().Be(Today.AddDays(10));
        h.Published.Should().ContainSingle().Which.DosageQuantity.Should().Be(2m, "2 bolus come out of stock");
    }

    [Fact]
    public async Task BulkCompletion_ChecksTheSumAgainstStock()
    {
        var item = Medicine(stock: 3m);
        var a = AnimalOf("R-1", 200m);
        var b = AnimalOf("R-2", 250m);
        var ta = DewormTask(a, item);
        var tb = DewormTask(b, item);
        var h = Completion(item, (a, ta), (b, tb));

        var refused = await FluentActions.Awaiting(() => h.Service.CompleteAsync([ta.Id, tb.Id], Today, null))
            .Should().ThrowAsync<ConfirmationRequiredException>();
        refused.Which.Code.Should().Be(ConfirmationRequiredException.StockShort);
        refused.Which.Message.Should().Contain("need 4 bolus").And.Contain("only 3 bolus");
        ta.Status.Should().Be(VaccinationStatus.Scheduled, "nothing is recorded until the user decides");

        await h.Service.CompleteAsync([ta.Id, tb.Id], Today, null, new HealthTaskCompletionOptions(AllowWithoutStock: true));
        h.Published.Select(e => e.DosageQuantity).Should().Equal(2m, 2m);
    }

    [Fact]
    public async Task OutOfRangeWeight_NeedsADoseByHand()
    {
        var item = Medicine(stock: 10m);
        var animal = AnimalOf("R-500", 500m);
        var task = DewormTask(animal, item);
        var h = Completion(item, (animal, task));

        await FluentActions.Awaiting(() => h.Service.CompleteAsync([task.Id], Today, null))
            .Should().ThrowAsync<DomainException>().WithMessage("R-500 weighs 500 kg, which is outside the dose table of Renadex-DS (21–450 kg)*");

        await h.Service.CompleteAsync([task.Id], Today, null,
            new HealthTaskCompletionOptions(new Dictionary<Guid, decimal> { [task.Id] = 3.5m }));
        task.DosageQuantity.Should().Be(3.5m);
        h.Published.Single().DosageQuantity.Should().Be(3.5m);
    }

    [Fact]
    public async Task ADoseEditedAtCompletion_IsWhatIsTakenFromStock()
    {
        var item = Medicine(stock: 10m);
        var animal = AnimalOf("R-180", 180m);
        var task = DewormTask(animal, item);
        var h = Completion(item, (animal, task));

        await h.Service.CompleteAsync([task.Id], Today, null,
            new HealthTaskCompletionOptions(new Dictionary<Guid, decimal> { [task.Id] = 1.5m }));

        h.Published.Single().DosageQuantity.Should().Be(1.5m);
        task.DoseWeightKg.Should().Be(180m);
    }

    [Fact]
    public async Task GivenDose_IsDeductedFromStock_AndAddedToTheAnimalsCost()
    {
        var item = Medicine(stock: 10m, unitCost: 60m);
        var animal = AnimalOf("R-200", 200m);
        var task = DewormTask(animal, item);
        var h = Completion(item, (animal, task));
        await h.Service.CompleteAsync([task.Id], Today, null);
        var given = h.Published.Single();

        var items = new Mock<IInventoryItemRepository>();
        items.Setup(i => i.GetByIdAsync(item.Id, It.IsAny<CancellationToken>())).ReturnsAsync(item);
        var postings = new Mock<ILedgerPostingService>();
        var stock = new VaccinationAdministeredStockDeductionHandler(items.Object, new Mock<IStockTransactionRepository>().Object,
            postings.Object, new Mock<IUnitOfWork>().Object, NullLogger<VaccinationAdministeredStockDeductionHandler>.Instance);
        await stock.Handle(given, CancellationToken.None);

        item.CurrentStock.Should().Be(8m);
        postings.Invocations.Should().NotBeEmpty("the medicine's value is booked as medicine cost");

        AnimalCostLedger? ledger = null;
        var ledgers = new Mock<IAnimalCostLedgerRepository>();
        ledgers.Setup(l => l.Add(It.IsAny<AnimalCostLedger>())).Callback<AnimalCostLedger>(l => ledger = l);
        var animals = new Mock<IAnimalRepository>();
        animals.Setup(a => a.GetByIdAsync(animal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(animal);
        var cost = new VaccinationAdministeredFinanceEventHandler(ledgers.Object, items.Object, animals.Object, new Mock<IUnitOfWork>().Object);
        await cost.Handle(given, CancellationToken.None);

        ledger.Should().NotBeNull();
        ledger!.TotalVetCostBdt.Should().Be(120m, "2 bolus × 60 BDT weighted average cost");
    }

    // ── Withdrawal ─────────────────────────────────────────────────────────────

    private static WithdrawalRecord Record(Guid animalId, string medicine, DateOnly given, DateOnly? meatSafe, DateOnly? milkSafe,
        bool ongoing = false, WithdrawalSource source = WithdrawalSource.HealthTask) =>
        new(animalId, "R-1", source, Guid.NewGuid(), medicine, given, ongoing ? null : given, ongoing,
            meatSafe is { } m ? m.DayNumber - given.DayNumber : ongoing ? 7 : 0,
            milkSafe is { } k ? k.DayNumber - given.DayNumber : ongoing ? 3 : 0,
            meatSafe, milkSafe);

    [Fact]
    public void Status_IsTheLatestSafeDateOverActiveRecords()
    {
        var id = Guid.NewGuid();
        var records = new[]
        {
            Record(id, "Renadex-DS", Today.AddDays(-5), Today.AddDays(23), Today.AddDays(5)),
            Record(id, "Oxytet", Today.AddDays(-2), Today.AddDays(12), Today.AddDays(9), source: WithdrawalSource.Treatment),
            Record(id, "Old wormer", Today.AddDays(-60), Today.AddDays(-32), Today.AddDays(-50)),
        };

        var status = AnimalWithdrawalStatus.Evaluate(id, "R-1", records, Today)!;

        status.MeatSafeFrom.Should().Be(Today.AddDays(23));
        status.MeatMedicine.Should().Be("Renadex-DS");
        status.MilkSafeFrom.Should().Be(Today.AddDays(9));
        status.MilkMedicine.Should().Be("Oxytet");
        status.Records.Should().HaveCount(2, "the finished withdrawal no longer counts");
    }

    [Fact]
    public void Status_RunningCourse_WithholdsUntilItEnds_AndClearAnimalsHaveNone()
    {
        var id = Guid.NewGuid();
        AnimalWithdrawalStatus.Evaluate(id, "R-1", [Record(id, "Penicillin", Today.AddDays(-1), null, null, ongoing: true)], Today)!
            .MeatUntilTreatmentEnds.Should().BeTrue();

        AnimalWithdrawalStatus.Evaluate(id, "R-1", [Record(id, "Old", Today.AddDays(-40), Today.AddDays(-12), null)], Today)
            .Should().BeNull();

        // A dose given after the day asked about does not count for it.
        AnimalWithdrawalStatus.Evaluate(id, "R-1", [Record(id, "Later", Today.AddDays(3), Today.AddDays(31), null)], Today)
            .Should().BeNull();
    }

    private sealed class FakeSource(params WithdrawalRecord[] records) : IWithdrawalRecordSource
    {
        public Task<IReadOnlyList<WithdrawalRecord>> GetActiveForAnimalsAsync(IReadOnlyCollection<Guid> animalIds, DateOnly asOf, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WithdrawalRecord>>(records.Where(r => animalIds.Contains(r.AnimalId)).ToList());

        public Task<IReadOnlyList<WithdrawalRecord>> GetActiveForFarmAsync(Guid farmId, DateOnly asOf, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WithdrawalRecord>>(records);

        public Task<IReadOnlyList<WithdrawalRecord>> GetTaskDosesGivenBetweenAsync(Guid farmId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WithdrawalRecord>>(records);
    }

    [Fact]
    public async Task Sale_InsideTheMeatWithdrawal_NeedsTheConfirmationFlag()
    {
        var animal = AnimalOf("R-7", 300m);
        var withdrawals = new WithdrawalStatusService(new FakeSource(
            Record(animal.Id, "Renadex-DS", Today.AddDays(-3), Today.AddDays(25), Today.AddDays(7))));
        var repo = new Mock<IAnimalRepository>();
        repo.Setup(r => r.GetByIdAsync(animal.Id, It.IsAny<CancellationToken>())).ReturnsAsync(animal);
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(Guid.NewGuid());
        var handler = new SellAnimalCommandHandler(repo.Object, new Mock<IUnitOfWork>().Object, user.Object, new Mock<IPublisher>().Object,
            withdrawals: withdrawals);

        var refused = await FluentActions.Awaiting(() => handler.Handle(new SellAnimalCommand(animal.Id, 90_000m, Today, null, null), CancellationToken.None))
            .Should().ThrowAsync<ConfirmationRequiredException>();
        refused.Which.Code.Should().Be(ConfirmationRequiredException.MeatWithdrawal);
        refused.Which.Message.Should().Contain("Renadex-DS").And.Contain(Today.AddDays(25).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
        animal.Status.Should().Be(AnimalStatus.Active);

        // Sold on/after the meat-safe day: no question asked.
        await withdrawals.EnsureMeatSafeOrConfirmedAsync(animal.Id, "R-7", Today.AddDays(25), confirmed: false);

        await handler.Handle(new SellAnimalCommand(animal.Id, 90_000m, Today, null, null, AllowDuringMeatWithdrawal: true), CancellationToken.None);
        animal.Status.Should().Be(AnimalStatus.Sold);
    }

    // ── The medicine's form ────────────────────────────────────────────────────

    [Fact]
    public void ItemForm_RefusesOverlappingRows()
    {
        var validator = new CreateInventoryItemCommandValidator();
        var command = new CreateInventoryItemCommand(FarmId, "Renadex-DS", InventoryCategory.Medicine, "bolus", 2m,
            DoseMethod: DoseMethod.WeightBands,
            DoseBands: [new DoseBandDto(21, 40, 0.25m), new DoseBandDto(40, 75, 0.5m)]);

        var result = validator.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("overlap", StringComparison.Ordinal));

        validator.Validate(command with { DoseBands = [new DoseBandDto(21, 40, 0.25m), new DoseBandDto(41, 75, 0.5m)] })
            .IsValid.Should().BeTrue();
    }
}
