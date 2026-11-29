using Farm360.Domain.Exceptions;
using Farm360.Domain.Health;
using Farm360.Domain.Health.Enums;
using Farm360.Domain.Health.ValueObjects;
using Farm360.Domain.Inventory;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Livestock.Enums;
using FluentAssertions;
using Xunit;

namespace Farm360.Domain.UnitTests.Health;

/// <summary>
/// Weight-band dosing (the Renadex-DS leaflet), the medicine's dose plan and withdrawal, and how a
/// protocol step inherits or overrides them.
/// </summary>
public sealed class DosePlanTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateOnly Given = new(2026, 11, 1);

    /// <summary>Renadex-DS (Triclabendazole + Levamisole) bolus: dose by body weight.</summary>
    private static DoseBandTable Renadex() => DoseBandTable.Create(
    [
        new DoseBand(21, 40, 0.25m),
        new DoseBand(41, 75, 0.5m),
        new DoseBand(76, 150, 1m),
        new DoseBand(151, 300, 2m),
        new DoseBand(301, 450, 3m),
    ]);

    private static InventoryItem Medicine(DosePlan? plan = null, int? meat = 28, int? milk = 10)
    {
        var item = new InventoryItem(Guid.NewGuid(), Tenant, Guid.NewGuid(), "Renadex-DS", "", InventoryCategory.Medicine, "bolus", 2m);
        item.SetMedicineInfo(plan ?? DosePlan.ByBands(Renadex(), "bolus"), meat, milk);
        return item;
    }

    // ── Band resolution ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(30, 0.25)]
    [InlineData(60, 0.5)]
    [InlineData(150, 1)]
    [InlineData(151, 2)]
    [InlineData(200, 2)]
    [InlineData(300, 2)]
    [InlineData(301, 3)]
    [InlineData(450, 3)]
    [InlineData(40.5, 0.5)]   // in the printed 1 kg gap between "21–40" and "41–75": the heavier row
    [InlineData(150.4, 2)]
    public void Bands_GiveTheLeafletDose(double weightKg, double expected)
    {
        var dose = DosePlan.ByBands(Renadex(), "bolus").Resolve((decimal)weightKg);

        dose.Status.Should().Be(DoseStatus.ByWeight);
        dose.Quantity.Should().Be((decimal)expected);
        dose.Unit.Should().Be("bolus");
        dose.WeightKg.Should().Be((decimal)weightKg);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(20.5)]
    [InlineData(500)]
    public void Bands_OutsideTheTable_AskForAManualDose(double weightKg)
    {
        var dose = DosePlan.ByBands(Renadex(), "bolus").Resolve((decimal)weightKg);

        dose.Status.Should().Be(DoseStatus.OutOfRange);
        dose.Quantity.Should().BeNull("an out-of-range animal must never get a silent zero");
        dose.NeedsManualDose.Should().BeTrue();
        dose.TableMinKg.Should().Be(21m);
        dose.TableMaxKg.Should().Be(450m);
    }

    [Fact]
    public void Bands_WithNoWeight_AskToWeighTheAnimal()
    {
        var dose = DosePlan.ByBands(Renadex(), "bolus").Resolve(null);

        dose.Status.Should().Be(DoseStatus.NoWeight);
        dose.Quantity.Should().BeNull();
        dose.NeedsManualDose.Should().BeTrue();
    }

    [Fact]
    public void Bands_FlagAnEstimatedWeight()
    {
        var dose = DosePlan.ByBands(Renadex(), "bolus").Resolve(150m, estimated: true);

        dose.Quantity.Should().Be(1m);
        dose.WeightEstimated.Should().BeTrue();
    }

    [Fact]
    public void Bands_LargerGapThanOneKg_IsOutOfRange()
    {
        var table = DoseBandTable.Create([new DoseBand(20, 40, 1m), new DoseBand(60, 80, 2m)]);
        table.Find(50m).Should().BeNull();
        table.Find(40.5m).Should().BeNull();
        table.Find(60m)!.Amount.Should().Be(2m);
    }

    // ── Validation ─────────────────────────────────────────────────────────────

    [Fact]
    public void OverlappingRows_AreRefused()
    {
        FluentActions.Invoking(() => DoseBandTable.Create([new DoseBand(21, 40, 0.25m), new DoseBand(40, 75, 0.5m)]))
            .Should().Throw<DomainException>().WithMessage("*21–40 kg and 40–75 kg overlap*");
        FluentActions.Invoking(() => DoseBandTable.Create([new DoseBand(76, 150, 1m), new DoseBand(21, 100, 0.5m)]))
            .Should().Throw<DomainException>().WithMessage("*overlap*");
    }

    [Fact]
    public void FromAboveTo_ZeroDose_AndEmpty_AreRefused()
    {
        FluentActions.Invoking(() => DoseBandTable.Create([new DoseBand(75, 41, 0.5m)])).Should().Throw<DomainException>().WithMessage("*lighter weight first*");
        FluentActions.Invoking(() => DoseBandTable.Create([new DoseBand(41, 75, 0m)])).Should().Throw<DomainException>();
        FluentActions.Invoking(() => DoseBandTable.Create([])).Should().Throw<DomainException>();
    }

    [Fact]
    public void Rows_AreSortedAndSurviveStorage()
    {
        var table = DoseBandTable.Create([new DoseBand(151, 300, 2m), new DoseBand(21, 40, 0.25m)]);
        table.Bands[0].FromKg.Should().Be(21m);

        var stored = table.Serialize();
        stored.Should().Be("21-40:0.25;151-300:2");
        DoseBandTable.Parse(stored).Should().Be(table);
        DoseBandTable.Parse(null).Should().BeNull();
    }

    // ── The medicine's leaflet information ────────────────────────────────────

    [Fact]
    public void Medicine_StoresItsDosePlanAndWithdrawal()
    {
        var item = Medicine();

        item.MeatWithdrawalDays.Should().Be(28);
        item.MilkWithdrawalDays.Should().Be(10);
        item.DoseMethod.Should().Be(DoseMethod.WeightBands);
        item.MedicineDosePlan!.Resolve(200m).Quantity.Should().Be(2m);
        item.DoseUnitLabel.Should().Be("bolus");
    }

    [Fact]
    public void Feed_CarriesNoMedicineInformation()
    {
        var feed = new InventoryItem(Guid.NewGuid(), Tenant, Guid.NewGuid(), "Bran", "", InventoryCategory.Feed, "kg", 10m);
        feed.SetMedicineInfo(DosePlan.ByBands(Renadex(), "bolus"), 28, 10);

        feed.MedicineDosePlan.Should().BeNull();
        feed.MeatWithdrawalDays.Should().BeNull();
    }

    // ── Steps inherit from the medicine, or override ──────────────────────────

    private static VaccinationProtocolStep Step(ProtocolStepOptions options, Guid? itemId = null, decimal? fixedQty = null)
    {
        var protocol = VaccinationProtocol.Create(Tenant, "Deworming", AnimalSpecies.CattleBeef, null, isDeworming: true);
        return protocol.AddStep("Deworm", 0, "Renadex-DS", "by mouth", itemId, fixedQty, options);
    }

    [Fact]
    public void Step_FromMedicine_UsesTheMedicinesPlanAndWithdrawal()
    {
        var item = Medicine();
        var step = Step(new ProtocolStepOptions(RepeatEveryDays: 90, Method: DoseMethod.FromMedicine), item.Id);

        step.OwnDosePlan.Should().BeNull();
        step.EffectiveDosePlan(item.MedicineDosePlan).Resolve(60m).Quantity.Should().Be(0.5m);
        step.EffectiveWithdrawal(item.MeatWithdrawalDays, item.MilkWithdrawalDays).Should().Be(new WithdrawalDays(28, 10));
    }

    [Fact]
    public void Step_OverridesDoseAndWithdrawal()
    {
        var item = Medicine();
        var ownTable = DoseBandTable.Create([new DoseBand(100, 500, 4m)]);
        var step = Step(new ProtocolStepOptions(Method: DoseMethod.WeightBands, DoseBands: ownTable, DoseUnit: "টি",
            MeatWithdrawalDays: 35, MilkWithdrawalDays: 0), item.Id);

        var dose = step.EffectiveDosePlan(item.MedicineDosePlan).Resolve(200m);
        dose.Quantity.Should().Be(4m);
        dose.Unit.Should().Be("টি");
        step.EffectiveWithdrawal(item.MeatWithdrawalDays, item.MilkWithdrawalDays).Should().Be(new WithdrawalDays(35, 0));
    }

    [Fact]
    public void Step_WithoutAnItem_CanUseItsOwnBandTable()
    {
        var step = Step(new ProtocolStepOptions(Method: DoseMethod.WeightBands, DoseBands: Renadex(), DoseUnit: "bolus",
            MeatWithdrawalDays: 28, MilkWithdrawalDays: 10));

        step.EffectiveDosePlan(null).Resolve(301m).Quantity.Should().Be(3m);
        step.EffectiveWithdrawal(null, null).MeatDays.Should().Be(28);
    }

    [Fact]
    public void Step_FromMedicine_NeedsALinkedItem()
    {
        FluentActions.Invoking(() => Step(new ProtocolStepOptions(Method: DoseMethod.FromMedicine)))
            .Should().Throw<DomainException>().WithMessage("*link the stock item*");
    }

    [Fact]
    public void ExistingLinearSteps_StayLinear()
    {
        var step = Step(new ProtocolStepOptions(DoseRule: new WeightDoseRule(1m, 150m, DoseRounding.Half, unit: "tablet")));

        step.DoseMethod.Should().Be(DoseMethod.Linear);
        step.EffectiveDosePlan(null).Resolve(290m).Quantity.Should().Be(2m);

        var fixedStep = Step(ProtocolStepOptions.Default, Guid.NewGuid(), 2m);
        fixedStep.DoseMethod.Should().Be(DoseMethod.Fixed);
        fixedStep.EffectiveDosePlan(null).Resolve(null).Quantity.Should().Be(2m);
    }

    // ── Tasks: the dose and the safe dates ─────────────────────────────────────

    [Fact]
    public void Task_FromMedicine_WorksTheDoseOutAndStoresTheSafeDates()
    {
        var item = Medicine();
        var protocol = VaccinationProtocol.Create(Tenant, "Deworming", AnimalSpecies.CattleBeef, null, isDeworming: true);
        var step = protocol.AddStep("Deworm", 0, "Renadex-DS", "", item.Id, null,
            new ProtocolStepOptions(RepeatEveryDays: 90, Method: DoseMethod.FromMedicine));
        var task = VaccinationEvent.ScheduleFromStep(Tenant, Guid.NewGuid(), protocol.Id, step, Given, null);

        task.ApplyWeight(200m, estimated: false, item.MedicineDosePlan).Should().Be(2m);
        task.DoseWeightKg.Should().Be(200m);

        task.RecordAdministration(Given, Guid.NewGuid(), today: Given,
            withdrawal: task.EffectiveWithdrawal(item.MeatWithdrawalDays, item.MilkWithdrawalDays));

        task.MeatSafeFrom.Should().Be(Given.AddDays(28));
        task.MilkSafeFrom.Should().Be(Given.AddDays(10));

        // The next dose 90 days later keeps taking its dose and withdrawal from the medicine.
        var next = task.CreateNextOccurrence()!;
        next.DoseMethod.Should().Be(DoseMethod.FromMedicine);
        next.DosageQuantity.Should().BeNull();
        next.MeatSafeFrom.Should().BeNull();
    }

    [Fact]
    public void Task_OutOfRange_HasNoDose_UntilOneIsGivenByHand()
    {
        var item = Medicine();
        var protocol = VaccinationProtocol.Create(Tenant, "Deworming", AnimalSpecies.CattleBeef, null, isDeworming: true);
        var step = protocol.AddStep("Deworm", 0, "Renadex-DS", "", item.Id, null, new ProtocolStepOptions(Method: DoseMethod.FromMedicine));
        var task = VaccinationEvent.ScheduleFromStep(Tenant, Guid.NewGuid(), protocol.Id, step, Given, null);

        task.ApplyWeight(500m, false, item.MedicineDosePlan).Should().BeNull();

        task.RecordAdministration(Given, Guid.NewGuid(), today: Given, dose: 3.5m);
        task.DosageQuantity.Should().Be(3.5m);
        task.MeatSafeFrom.Should().BeNull("no withdrawal was passed");
    }

    [Fact]
    public void Treatment_StoresSafeDatesFromTheLastDose()
    {
        var treatment = MedicalTreatment.LogTreatment(Tenant, Guid.NewGuid(), "Liver fluke", "Renadex-DS", Dosage.Create(2m, "bolus"),
            WithdrawalPeriod.Create(10, 28), Given, null, 0m, null, null);

        treatment.IsWithholding.Should().BeTrue("a running course withholds until it ends");
        treatment.MeatSafeFrom.Should().BeNull();

        treatment.CompleteTreatment(Given.AddDays(2));
        treatment.MeatSafeFrom.Should().Be(Given.AddDays(30));
        treatment.MilkSafeFrom.Should().Be(Given.AddDays(12));
        treatment.IsWithholding.Should().BeFalse();
    }
}
