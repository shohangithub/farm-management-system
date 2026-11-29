using Farm360.Domain.Common;
using Farm360.Domain.Inventory.Enums;
using Farm360.Domain.Inventory.Events;
using Farm360.Domain.Inventory.Exceptions;

namespace Farm360.Domain.Inventory;

public class InventoryItem : AuditableEntity, IAggregateRoot
{
    public Guid FarmId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Sku { get; private set; } = null!;
    public InventoryCategory Category { get; private set; }
    public string UnitOfMeasure { get; private set; } = null!;
    public decimal ReorderThreshold { get; private set; }
    public decimal CurrentStock { get; private set; }
    /// <summary>Decimals kept on the weighted-average cost (in the base unit): a gram of premix can cost 0.0021 BDT.</summary>
    public const int CostDecimals = 6;

    public decimal WeightedAverageCostBdt { get; private set; }
    public decimal TotalValueBdt => CurrentStock * WeightedAverageCostBdt;
    public string? StorageLocation { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// The base unit stock is counted in (<see cref="MeasureUnit"/>): CurrentStock, average cost and
    /// every movement are in it. <see cref="UnitOfMeasure"/> carries its name for display.
    /// </summary>
    public Guid? BaseUnitId { get; private set; }

    /// <summary>The unit it is usually bought or issued in (a <see cref="UnitConversion"/> of the base unit, e.g. "Bag (50 kg)").</summary>
    public Guid? DefaultUnitId { get; private set; }

    /// <summary>Links the base unit and keeps the display name in step with it.</summary>
    public void SetBaseUnit(Guid measureUnitId, string unitName)
    {
        if (string.IsNullOrWhiteSpace(unitName))
            throw new InventoryDomainException("Unit of measure cannot be empty.");
        if (BaseUnitId is { } current && current != measureUnitId && CurrentStock > 0)
            throw new InventoryDomainException($"{Name} holds {CurrentStock:0.####} {UnitOfMeasure}; its base unit can't change while it has stock.");
        BaseUnitId = measureUnitId;
        UnitOfMeasure = unitName.Trim();
    }

    /// <summary>The base unit was renamed: the display name follows.</summary>
    public void RenameBaseUnit(string unitName) => UnitOfMeasure = unitName.Trim();

    public void SetDefaultUnit(Guid? unitConversionId) => DefaultUnitId = unitConversionId;

    // ── Medicine information from the leaflet (medicines and vaccines; all optional) ──

    /// <summary>Days after the last dose before the animal's meat may be sold or eaten.</summary>
    public int? MeatWithdrawalDays { get; private set; }

    /// <summary>Days after the last dose before the animal's milk may be used or sold.</summary>
    public int? MilkWithdrawalDays { get; private set; }

    /// <summary>How the leaflet doses it; null = no dose plan. Amounts are in the stock (base) unit.</summary>
    public Farm360.Domain.Health.Enums.DoseMethod? DoseMethod { get; private set; }
    public decimal? DoseFixedAmount { get; private set; }
    public decimal? DoseAmount { get; private set; }
    public decimal? DosePerKg { get; private set; }
    public Farm360.Domain.Health.Enums.DoseRounding DoseRounding { get; private set; }
    public decimal? DoseMin { get; private set; }
    public decimal? DoseMax { get; private set; }

    /// <summary>The weight-band table, stored as <see cref="Farm360.Domain.Health.DoseBandTable.Serialize"/>.</summary>
    public string? DoseBands { get; private set; }

    /// <summary>What one dose unit is called on the leaflet ("bolus", "টি"); display only.</summary>
    public string? DoseUnitLabel { get; private set; }

    /// <summary>The leaflet's dose plan, or null when none was entered.</summary>
    public Farm360.Domain.Health.DosePlan? MedicineDosePlan =>
        Farm360.Domain.Health.DosePlan.From(
            DoseMethod, DoseFixedAmount,
            Farm360.Domain.Health.WeightDoseRule.From(DoseAmount, DosePerKg, DoseRounding, DoseMin, DoseMax, DoseUnitLabel),
            DoseBands, DoseUnitLabel);

    public bool IsMedicine => Category is InventoryCategory.Medicine or InventoryCategory.Vaccine;

    /// <summary>
    /// Records the leaflet's dose plan and withdrawal periods (entered once per product). Only a
    /// medicine or vaccine carries them; for other categories they are cleared.
    /// </summary>
    public void SetMedicineInfo(Farm360.Domain.Health.DosePlan? plan, int? meatWithdrawalDays, int? milkWithdrawalDays, string? doseUnitLabel = null)
    {
        Farm360.Domain.Health.WithdrawalDays.Validate(meatWithdrawalDays, milkWithdrawalDays);
        if (!IsMedicine)
        {
            plan = null;
            meatWithdrawalDays = null;
            milkWithdrawalDays = null;
            doseUnitLabel = null;
        }

        MeatWithdrawalDays = meatWithdrawalDays;
        MilkWithdrawalDays = milkWithdrawalDays;
        DoseMethod = plan?.Method;
        DoseFixedAmount = plan?.FixedAmount;
        DoseAmount = plan?.Linear?.Amount;
        DosePerKg = plan?.Linear?.PerKg;
        DoseRounding = plan?.Linear?.Rounding ?? Farm360.Domain.Health.Enums.DoseRounding.None;
        DoseMin = plan?.Linear?.Min;
        DoseMax = plan?.Linear?.Max;
        DoseBands = plan?.Bands?.Serialize();
        var label = plan?.Unit ?? doseUnitLabel;
        DoseUnitLabel = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
    }

    private InventoryItem() { }

    public InventoryItem(
        Guid id,
        Guid tenantId,
        Guid farmId,
        string name,
        string sku,
        InventoryCategory category,
        string unitOfMeasure,
        decimal reorderThreshold,
        decimal initialStock = 0,
        decimal initialCostBdt = 0,
        string? storageLocation = null)
        : base(id, tenantId)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InventoryDomainException("Inventory item name cannot be empty.");
        if (string.IsNullOrWhiteSpace(unitOfMeasure))
            throw new InventoryDomainException("Unit of measure cannot be empty.");
        if (reorderThreshold < 0)
            throw new InventoryDomainException("Reorder threshold cannot be negative.");
        if (initialStock < 0)
            throw new InventoryDomainException("Initial stock cannot be negative.");

        FarmId = farmId;
        Name = name.Trim();
        Sku = string.IsNullOrWhiteSpace(sku) ? GenerateSku(name) : sku.Trim().ToUpperInvariant();
        Category = category;
        UnitOfMeasure = unitOfMeasure.Trim();
        ReorderThreshold = reorderThreshold;
        CurrentStock = initialStock;
        WeightedAverageCostBdt = initialCostBdt >= 0 ? initialCostBdt : 0;
        StorageLocation = storageLocation?.Trim();
    }

    public void UpdateDetails(string name, InventoryCategory category, string unitOfMeasure, decimal reorderThreshold, string? storageLocation)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InventoryDomainException("Inventory item name cannot be empty.");
        if (string.IsNullOrWhiteSpace(unitOfMeasure))
            throw new InventoryDomainException("Unit of measure cannot be empty.");
        if (reorderThreshold < 0)
            throw new InventoryDomainException("Reorder threshold cannot be negative.");

        Name = name.Trim();
        Category = category;
        UnitOfMeasure = unitOfMeasure.Trim();
        ReorderThreshold = reorderThreshold;
        StorageLocation = storageLocation?.Trim();
    }

    public void ReceiveStock(decimal receivedQuantity, decimal unitCostBdt, Guid transactionId)
    {
        if (receivedQuantity <= 0)
            throw new InventoryDomainException("Received stock quantity must be greater than zero.");
        if (unitCostBdt < 0)
            throw new InventoryDomainException("Unit cost cannot be negative.");

        decimal currentTotalValue = CurrentStock * WeightedAverageCostBdt;
        decimal receivedTotalValue = receivedQuantity * unitCostBdt;
        decimal newStock = CurrentStock + receivedQuantity;

        WeightedAverageCostBdt = newStock > 0 ? Math.Round((currentTotalValue + receivedTotalValue) / newStock, CostDecimals) : unitCostBdt;
        CurrentStock = newStock;

        RaiseDomainEvent(new StockReceivedEvent(transactionId, Id, TenantId, FarmId, receivedQuantity, unitCostBdt, CurrentStock));
    }

    public void ReturnToSupplier(decimal returnedQuantity, decimal unitCostBdt, Guid transactionId)
    {
        if (returnedQuantity <= 0)
            throw new InventoryDomainException("Returned stock quantity must be greater than zero.");
        if (returnedQuantity > CurrentStock)
            throw new InventoryDomainException($"Insufficient stock for '{Name}'. Requested return: {returnedQuantity} {UnitOfMeasure}, Available: {CurrentStock} {UnitOfMeasure}.");
        if (unitCostBdt < 0)
            throw new InventoryDomainException("Unit cost cannot be negative.");

        decimal currentTotalValue = CurrentStock * WeightedAverageCostBdt;
        decimal returnTotalValue = returnedQuantity * unitCostBdt;
        decimal newStock = CurrentStock - returnedQuantity;

        if (newStock > 0)
        {
            decimal remainingValue = Math.Max(0, currentTotalValue - returnTotalValue);
            WeightedAverageCostBdt = Math.Round(remainingValue / newStock, CostDecimals);
        }

        CurrentStock = newStock;

        RaiseDomainEvent(new StockDeductedEvent(transactionId, Id, TenantId, FarmId, returnedQuantity, CurrentStock));

        if (CurrentStock <= ReorderThreshold)
        {
            RaiseDomainEvent(new LowStockAlertEvent(Id, TenantId, FarmId, Name, CurrentStock, ReorderThreshold));
        }
    }

    public void DeductStock(decimal quantity, Guid transactionId)
    {
        if (quantity <= 0)
            throw new InventoryDomainException("Deducted stock quantity must be greater than zero.");
        if (quantity > CurrentStock)
            throw new InventoryDomainException($"Insufficient stock for '{Name}'. Requested: {quantity} {UnitOfMeasure}, Available: {CurrentStock} {UnitOfMeasure}.");

        CurrentStock -= quantity;

        RaiseDomainEvent(new StockDeductedEvent(transactionId, Id, TenantId, FarmId, quantity, CurrentStock));

        if (CurrentStock <= ReorderThreshold)
        {
            RaiseDomainEvent(new LowStockAlertEvent(Id, TenantId, FarmId, Name, CurrentStock, ReorderThreshold));
        }
    }

    /// <summary>
    /// Puts back stock that was issued for consumption and then reversed (a feeding entry voided
    /// because its animal had already left the farm). It comes back at the cost it was issued at,
    /// so the average cost moves exactly as if the issue had never happened: current value plus the
    /// value returned, over the new quantity. No purchase event is raised: nothing was bought.
    /// </summary>
    public void ReturnConsumedStock(decimal quantity, decimal issuedUnitCostBdt)
    {
        if (quantity <= 0)
            throw new InventoryDomainException("Returned stock quantity must be greater than zero.");
        if (issuedUnitCostBdt < 0)
            throw new InventoryDomainException("Unit cost cannot be negative.");

        var newStock = CurrentStock + quantity;
        var value = Math.Max(0, CurrentStock) * WeightedAverageCostBdt + quantity * issuedUnitCostBdt;
        WeightedAverageCostBdt = newStock > 0 ? Math.Round(value / newStock, CostDecimals) : issuedUnitCostBdt;
        CurrentStock = newStock;
    }

    public void AdjustStock(decimal newQuantity, string reason)
    {
        if (newQuantity < 0)
            throw new InventoryDomainException("Stock quantity cannot be negative.");

        CurrentStock = newQuantity;

        if (CurrentStock <= ReorderThreshold)
        {
            RaiseDomainEvent(new LowStockAlertEvent(Id, TenantId, FarmId, Name, CurrentStock, ReorderThreshold));
        }
    }

    public void WriteOffStock(decimal quantity, string reason, Guid transactionId)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InventoryDomainException("Write-off reason must be provided.");

        DeductStock(quantity, transactionId);

        RaiseDomainEvent(new StockWriteOffEvent(
            transactionId, 
            Id, 
            TenantId, 
            FarmId, 
            quantity, 
            reason, 
            WeightedAverageCostBdt));
    }

    public void SetActiveStatus(bool isActive)
    {
        IsActive = isActive;
    }

    private static string GenerateSku(string name)
    {
        string prefix = name.Length >= 3 ? name[..3].ToUpperInvariant() : name.ToUpperInvariant();
        string suffix = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        return $"{prefix}-{suffix}";
    }
}
