using Farm360.Domain.Inventory.Enums;

namespace Farm360.Application.Inventory.DTOs;

public sealed record InventoryItemDto(
    Guid Id,
    Guid FarmId,
    string Name,
    string Sku,
    InventoryCategory Category,
    string CategoryName,
    string UnitOfMeasure,
    decimal ReorderThreshold,
    decimal CurrentStock,
    decimal WeightedAverageCostBdt,
    decimal TotalValueBdt,
    InventoryStatus Status,
    string StatusName,
    string? StorageLocation,
    bool IsActive)
{
    /// <summary>The base unit stock is counted in (UnitOfMeasure is its name).</summary>
    public Guid? BaseUnitId { get; init; }

    /// <summary>The unit it is usually bought or issued in (e.g. "Bag (50 kg)").</summary>
    public Guid? DefaultUnitId { get; init; }

    // ── Medicine information from the leaflet (medicine / vaccine) ──
    public int? MeatWithdrawalDays { get; init; }
    public int? MilkWithdrawalDays { get; init; }
    public Farm360.Domain.Health.Enums.DoseMethod? DoseMethod { get; init; }
    public decimal? DoseFixedAmount { get; init; }
    public decimal? DoseAmount { get; init; }
    public decimal? DosePerKg { get; init; }
    public Farm360.Domain.Health.Enums.DoseRounding DoseRounding { get; init; }
    public decimal? DoseMin { get; init; }
    public decimal? DoseMax { get; init; }
    public IReadOnlyList<Farm360.Application.Health.Dosing.DoseBandDto>? DoseBands { get; init; }
    public string? DoseUnitLabel { get; init; }
}

public sealed record SupplierDto(
    Guid Id,
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Address,
    string? Notes,
    bool IsActive);

public sealed record StockTransactionDto(
    Guid Id,
    Guid FarmId,
    Guid InventoryItemId,
    string ItemName,
    StockTransactionType TransactionType,
    string TransactionTypeName,
    decimal Quantity,
    decimal UnitCostBdt,
    decimal TotalCostBdt,
    decimal BalanceAfter,
    DateOnly TransactionDate,
    Guid? SupplierId,
    string? SupplierName,
    string? InvoiceNumber,
    string? BatchNumber,
    DateOnly? ExpiryDate,
    string? Reason,
    string? RecordedBy)
{
    /// <summary>The unit it was entered in ("Bag (50 kg)") and that quantity; Quantity is in the base unit.</summary>
    public string? EnteredUnitName { get; init; }
    public decimal? EnteredQuantity { get; init; }
}

public sealed record InventoryValuationReportDto(
    Guid FarmId,
    decimal TotalValuationBdt,
    int TotalSkusCount,
    int LowStockCount,
    int OutOfStockCount,
    IReadOnlyList<InventoryItemDto> Items);

public sealed record CurrentStockSummaryDto(
    int TotalItems,
    decimal TotalValueBdt,
    int LowStockCount,
    int OutOfStockCount);
