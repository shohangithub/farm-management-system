import { MedicineInfo } from '../../health/utils/dose-plan';
import type { CreditTerms } from '../../finance/models/finance.model';
export enum InventoryCategory {
  Feed = 'Feed',
  Medicine = 'Medicine',
  Vaccine = 'Vaccine',
  Chemical = 'Chemical',
  Equipment = 'Equipment',
  Other = 'Other',
  Consumable = 'Consumable'
}

export const InventoryCategoryNames: Record<InventoryCategory, string> = {
  [InventoryCategory.Feed]: 'Feed',
  [InventoryCategory.Medicine]: 'Medicine',
  [InventoryCategory.Vaccine]: 'Vaccine',
  [InventoryCategory.Chemical]: 'Chemical',
  [InventoryCategory.Equipment]: 'Equipment',
  [InventoryCategory.Other]: 'Other',
  [InventoryCategory.Consumable]: 'Consumable'
};

export enum StockTransactionType {
  StockIn = 'StockIn',
  ManualStockOut = 'ManualStockOut',
  AutoFeedConsumption = 'AutoFeedConsumption',
  AutoMedicineConsumption = 'AutoMedicineConsumption',
  Adjustment = 'Adjustment',
  WriteOff = 'WriteOff',
  AutoConsumableUsage = 'AutoConsumableUsage',
  PurchaseReturn = 'PurchaseReturn'
}

export const StockTransactionTypeNames: Record<StockTransactionType, string> = {
  [StockTransactionType.StockIn]: 'Stock In',
  [StockTransactionType.ManualStockOut]: 'Manual Stock Out',
  [StockTransactionType.AutoFeedConsumption]: 'Auto Feed Deduction',
  [StockTransactionType.AutoMedicineConsumption]: 'Auto Medicine Deduction',
  [StockTransactionType.Adjustment]: 'Adjustment',
  [StockTransactionType.WriteOff]: 'Write-Off',
  [StockTransactionType.AutoConsumableUsage]: 'Auto Consumable Deduction',
  [StockTransactionType.PurchaseReturn]: 'Purchase Return'
};

/**
 * Plain label for a movement type name as the API sends it (e.g. "PlannedFeedConsumption" → "Feed used").
 * Unknown names fall back to the raw name, split into words.
 */
const MOVEMENT_LABELS: Record<string, string> = {
  StockIn: 'Stock in',
  ManualStockOut: 'Stock out',
  AutoFeedConsumption: 'Feed used',
  AutoMedicineConsumption: 'Medicine used',
  Adjustment: 'Adjustment',
  WriteOff: 'Written off',
  PlannedFeedConsumption: 'Feed used',
  ReconciliationAdjustment: 'Stock check adjustment',
  AutoConsumableUsage: 'Supplies used',
  PurchaseReturn: 'Returned to supplier',
  FeedConsumptionReversal: 'Feed put back',
};

export function movementLabel(name: string | null | undefined): string {
  if (!name) return '—';
  return MOVEMENT_LABELS[name] ?? name.replace(/([a-z])([A-Z])/g, '$1 $2');
}

/** Hides internal record ids (GUIDs) inside auto-generated notes, e.g. "… plan entry fb64b2ca-…". */
export function cleanReference(text: string | null | undefined): string {
  if (!text) return '';
  return text.replace(/\s*[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/gi, '').trim();
}

/** Plain label for a stock status as the API sends it ("LowStock" → "Running low"). */
export function stockStatusLabel(status: string | null | undefined): string {
  switch (status) {
    case 'Sufficient': return 'In stock';
    case 'LowStock': return 'Running low';
    case 'OutOfStock': return 'Out of stock';
    case 'Excess': return 'Well stocked';
    default: return status ?? '—';
  }
}

export enum InventoryStatus {
  Sufficient = 'Sufficient',
  LowStock = 'LowStock',
  OutOfStock = 'OutOfStock',
  Excess = 'Excess'
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface InventoryItemParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  category?: InventoryCategory;
  status?: InventoryStatus;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface StockTransactionParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  inventoryItemId?: string;
  transactionType?: StockTransactionType;
  fromDate?: string;
  toDate?: string;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface SupplierParams {
  pageNumber?: number;
  pageSize?: number;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

/** A stock item; a medicine / vaccine may carry its leaflet's dose plan and withdrawal (MedicineInfo). */
export interface InventoryItem extends MedicineInfo {
  id: string;
  farmId: string;
  name: string;
  sku: string;
  category: InventoryCategory;
  categoryName: string;
  unitOfMeasure: string;
  reorderThreshold: number;
  currentStock: number;
  weightedAverageCostBdt: number;
  totalValueBdt: number;
  status: InventoryStatus;
  statusName: string;
  storageLocation?: string;
  isActive: boolean;
  /** Base unit stock is counted in (unitOfMeasure is its name). */
  baseUnitId?: string | null;
  /** Usual purchase / issue unit (e.g. "Bag (50 kg)"); stock stays in the base unit. */
  defaultUnitId?: string | null;
}

export interface Supplier {
  id: string;
  name: string;
  contactPerson?: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
  isActive: boolean;
}

export interface StockTransaction {
  id: string;
  farmId: string;
  inventoryItemId: string;
  itemName: string;
  transactionType: StockTransactionType;
  transactionTypeName: string;
  quantity: number;
  unitCostBdt: number;
  totalCostBdt: number;
  balanceAfter: number;
  transactionDate: string;
  supplierId?: string;
  supplierName?: string;
  invoiceNumber?: string;
  batchNumber?: string;
  expiryDate?: string;
  reason?: string;
  recordedBy?: string;
  /** The unit it was entered in ("Bag (50 kg)") and that quantity; quantity is in the base unit. */
  enteredUnitName?: string | null;
  enteredQuantity?: number | null;
}

export interface InventoryValuationReport {
  farmId: string;
  totalValuationBdt: number;
  totalSkusCount: number;
  lowStockCount: number;
  outOfStockCount: number;
  items: InventoryItem[];
}

export interface CurrentStockSummary {
  totalItems: number;
  totalValueBdt: number;
  lowStockCount: number;
  outOfStockCount: number;
}

export interface CreateInventoryItemRequest extends MedicineInfo {
  farmId: string;
  name: string;
  category: InventoryCategory;
  unitOfMeasure: string;
  reorderThreshold: number;
  sku?: string;
  initialStock?: number;
  initialCostBdt?: number;
  storageLocation?: string;
  baseUnitId?: string | null;
  defaultUnitId?: string | null;
}

export interface RecordStockInRequest {
  farmId: string;
  inventoryItemId: string;
  quantity: number;
  unitCostBdt: number;
  transactionDate: string;
  supplierId?: string;
  invoiceNumber?: string;
  batchNumber?: string;
  expiryDate?: string;
  notes?: string;
  /** CashPurchase (default) or OwnerContribution — decides the accounting entry. */
  fundingSource?: 'CashPurchase' | 'OwnerContribution';
  /** A CashPurchase not paid in full on the day — the supplier is owed the balance. */
  credit?: CreditTerms | null;
  /** Quantity and unit cost are in this unit (e.g. bags); the server converts to the base unit. */
  unitId?: string | null;
  /** Paid from this money account (null = the farm's default). */
  moneyAccountId?: string | null;
  /** Paid directly by this partner (books their capital contribution). */
  paidByPartnerId?: string | null;
}

export interface RecordStockOutRequest {
  farmId: string;
  inventoryItemId: string;
  quantity: number;
  transactionType: StockTransactionType;
  transactionDate: string;
  reason?: string;
  referenceId?: string;
  unitId?: string | null;
}

export interface CreateSupplierRequest {
  name: string;
  contactPerson?: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
}

export enum PurchaseOrderStatus {
  Draft = 'Draft',
  PendingApproval = 'PendingApproval',
  Approved = 'Approved',
  Fulfilled = 'Fulfilled',
  Cancelled = 'Cancelled'
}

export interface PurchaseOrderItem {
  id: string;
  inventoryItemId: string;
  quantity: number;
  unitCostBdt: number;
  totalCostBdt: number;
  enteredUnitName?: string | null;
  enteredQuantity?: number | null;
}

export interface PurchaseOrder {
  id: string;
  farmId: string;
  poNumber: string;
  supplierId: string;
  status: PurchaseOrderStatus;
  orderDate: string;
  expectedDeliveryDate?: string;
  notes?: string;
  totalAmountBdt: number;
  items: PurchaseOrderItem[];
}

export interface PurchaseOrderItemDto {
  inventoryItemId: string;
  quantity: number;
  unitCostBdt: number;
  unitId?: string | null;
}

export interface CreatePurchaseOrderRequest {
  farmId: string;
  supplierId: string;
  orderDate: string;
  expectedDeliveryDate?: string;
  notes?: string;
  items: PurchaseOrderItemDto[];
  /** True (server default) sends the order straight to Pending Approval; false keeps it as a Draft. */
  submitForApproval?: boolean;
}

export interface PurchaseOrderParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  supplierId?: string;
  status?: PurchaseOrderStatus;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export enum PurchaseReturnStatus {
  Draft = 'Draft',
  Completed = 'Completed',
  Cancelled = 'Cancelled'
}

export const PurchaseReturnStatusNames: Record<PurchaseReturnStatus, string> = {
  [PurchaseReturnStatus.Draft]: 'Draft',
  [PurchaseReturnStatus.Completed]: 'Completed',
  [PurchaseReturnStatus.Cancelled]: 'Cancelled'
};

export enum PurchaseReturnReason {
  Damaged = 'Damaged',
  Expired = 'Expired',
  WrongItem = 'WrongItem',
  QualityIssue = 'QualityIssue',
  Excess = 'Excess',
  Other = 'Other'
}

export const PurchaseReturnReasonNames: Record<PurchaseReturnReason, string> = {
  [PurchaseReturnReason.Damaged]: 'Damaged on Delivery',
  [PurchaseReturnReason.Expired]: 'Expired / Near Expiry',
  [PurchaseReturnReason.WrongItem]: 'Wrong Item Received',
  [PurchaseReturnReason.QualityIssue]: 'Quality Issue',
  [PurchaseReturnReason.Excess]: 'Excess / Over-delivered',
  [PurchaseReturnReason.Other]: 'Other Reason'
};

export interface PurchaseReturnItem {
  id: string;
  purchaseOrderItemId: string;
  inventoryItemId: string;
  itemName?: string;
  unitOfMeasure?: string;
  quantity: number;
  unitCostBdt: number;
  totalCostBdt: number;
}

export interface PurchaseReturn {
  id: string;
  farmId: string;
  returnNumber: string;
  purchaseOrderId: string;
  poNumber?: string;
  supplierId: string;
  supplierName?: string;
  returnDate: string;
  status: PurchaseReturnStatus;
  reason: PurchaseReturnReason;
  notes?: string;
  creditNoteNumber?: string;
  totalAmountBdt: number;
  items: PurchaseReturnItem[];
}

export interface ReturnablePoItem {
  purchaseOrderItemId: string;
  inventoryItemId: string;
  itemName: string;
  unitOfMeasure: string;
  orderedQuantity: number;
  alreadyReturnedQuantity: number;
  currentStock: number;
  maxReturnableQuantity: number;
  unitCostBdt: number;
  enteredUnitName?: string | null;
  enteredQuantity?: number | null;
}

export interface CreatePurchaseReturnItemRequest {
  purchaseOrderItemId: string;
  quantity: number;
}

export interface CreatePurchaseReturnRequest {
  farmId: string;
  purchaseOrderId: string;
  returnDate: string;
  reason: PurchaseReturnReason;
  creditNoteNumber?: string | null;
  notes?: string | null;
  items: CreatePurchaseReturnItemRequest[];
}

export interface PurchaseReturnParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  purchaseOrderId?: string;
  supplierId?: string;
  status?: PurchaseReturnStatus;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export enum ConsumableUsagePlanStatus {
  Active = 'Active',
  Paused = 'Paused',
  Completed = 'Completed'
}

export const ConsumableUsagePlanStatusNames: Record<ConsumableUsagePlanStatus, string> = {
  [ConsumableUsagePlanStatus.Active]: 'Active',
  [ConsumableUsagePlanStatus.Paused]: 'Paused',
  [ConsumableUsagePlanStatus.Completed]: 'Completed'
};

export enum DailyConsumableEntryStatus {
  Pending = 'Pending',
  Confirmed = 'Confirmed',
  Adjusted = 'Adjusted',
  Skipped = 'Skipped'
}

export const DailyConsumableEntryStatusNames: Record<DailyConsumableEntryStatus, string> = {
  [DailyConsumableEntryStatus.Pending]: 'Pending',
  [DailyConsumableEntryStatus.Confirmed]: 'Confirmed',
  [DailyConsumableEntryStatus.Adjusted]: 'Adjusted',
  [DailyConsumableEntryStatus.Skipped]: 'Skipped'
};

export interface ConsumableUsagePlanItem {
  id: string;
  consumableUsagePlanId: string;
  inventoryItemId: string;
  itemName: string;
  sku: string;
  unitOfMeasure: string;
  currentStock: number;
  weightedAverageCostBdt: number;
  plannedQuantityPerDay: number;
  notes?: string;
}

export interface ConsumableUsagePlan {
  id: string;
  farmId: string;
  name: string;
  description?: string;
  status: ConsumableUsagePlanStatus;
  statusName: string;
  startDate: string;
  endDate?: string;
  itemsCount: number;
  totalDailyEstimatedCostBdt: number;
  items: ConsumableUsagePlanItem[];
}

export interface DailyConsumableEntry {
  id: string;
  farmId: string;
  consumableUsagePlanId: string;
  planName: string;
  consumableUsagePlanItemId: string;
  inventoryItemId: string;
  itemName: string;
  sku: string;
  unitOfMeasure: string;
  currentStock: number;
  entryDate: string;
  expectedQuantity: number;
  actualQuantity?: number;
  unitCostAtConsumptionBdt?: number;
  totalCostBdt?: number;
  status: DailyConsumableEntryStatus;
  statusName: string;
  adjustmentReason?: string;
  inventoryTransactionId?: string;
}

export interface DailyConsumableSummary {
  date: string;
  totalPlannedEntries: number;
  confirmedEntries: number;
  skippedEntries: number;
  pendingEntries: number;
  totalExpectedQuantity: number;
  totalActualQuantity: number;
  totalCostBdt: number;
}

export interface ConsumablePlanItemInput {
  inventoryItemId: string;
  plannedQuantityPerDay: number;
  notes?: string;
  unitId?: string | null;
}

export interface CreateConsumableUsagePlanRequest {
  farmId: string;
  name: string;
  startDate: string;
  endDate?: string;
  description?: string;
  items?: ConsumablePlanItemInput[];
}

export interface UpdateConsumableUsagePlanRequest {
  id: string;
  name: string;
  startDate: string;
  endDate?: string;
  description?: string;
  status?: ConsumableUsagePlanStatus;
  items?: ConsumablePlanItemInput[];
}

export interface ConfirmDailyConsumableEntryRequest {
  entryId: string;
  actualQuantity: number;
  adjustmentReason?: string;
}

export interface BulkConfirmDailyConsumablesRequest {
  farmId: string;
  entryDate: string;
}

/** An entry "Confirm All" could not confirm, and why (e.g. not enough stock). */
export interface BulkConfirmFailure {
  entryId: string;
  inventoryItemId: string;
  reason: string;
}

export interface BulkConfirmDailyConsumablesResult {
  confirmedCount: number;
  failed: BulkConfirmFailure[];
}

export interface SkipDailyConsumableEntryRequest {
  entryId: string;
  reason: string;
}




// ── Units: base units (kg, ml, piece…) and the packs they are bought / used in ──

export interface UnitConversion {
  id: string;
  measureUnitId: string;
  /** The base unit's name (FrostTrack "Base Unit"). */
  baseUnitName: string;
  name: string;
  description?: string | null;
  /** Base units in one of this unit (Bag 50 kg → 50; Gram on a kg base → 0.001). */
  factor: number;
  isActive: boolean;
  isBase: boolean;
}

export interface MeasureUnit {
  id: string;
  name: string;
  description?: string | null;
  isActive: boolean;
  conversions: UnitConversion[];
}

export interface ItemUnits {
  inventoryItemId: string;
  baseUnit: string;
  defaultUnitId?: string | null;
  units: UnitConversion[];
}
