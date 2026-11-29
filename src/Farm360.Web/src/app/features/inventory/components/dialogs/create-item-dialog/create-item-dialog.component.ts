import { Component, ChangeDetectionStrategy, inject, signal, computed, DestroyRef, effect, untracked } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogRef, MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Observable, map } from 'rxjs';
import { InventoryService } from '../../../services/inventory.service';
import { InventoryCategory, InventoryCategoryNames, InventoryItem, MeasureUnit, UnitConversion } from '../../../models/inventory.models';
import { parseApiError } from '../../../../../core/utils/error-parser';
import { NotificationService } from '../../../../../shared/services/notification.service';
import { TranslatePipe } from '../../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../../core/i18n/i18n.service';
import { DoseBandEditorComponent, doseBandsArray, doseBandsValue } from '../../../../health/components/dose-band-editor/dose-band-editor.component';
import { DoseMethod, linearDose, formatDoseAmount } from '../../../../health/utils/dose-plan';

@Component({
  selector: 'app-create-item-dialog',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatIconModule,
    MatProgressSpinnerModule,
    TranslatePipe,
    DoseBandEditorComponent
  ],
  template: `
    <div class="bg-white dark:bg-gray-900 rounded-2xl overflow-hidden shadow-2xl flex flex-col max-h-[90vh] sm:max-h-[85vh] w-full max-w-xl mx-auto">
      <!-- Header (Pinned to Top) -->
      <div class="px-5 py-3.5 sm:px-6 sm:py-4 border-b border-gray-100 dark:border-gray-800 bg-gray-50/50 dark:bg-gray-800/40 flex items-center justify-between shrink-0">
        <div class="flex items-center gap-2.5">
          <div class="w-8 h-8 rounded-lg bg-emerald-50 dark:bg-emerald-950/50 text-emerald-600 dark:text-emerald-400 flex items-center justify-center shrink-0">
            <mat-icon class="!w-5 !h-5 !text-[20px]">inventory_2</mat-icon>
          </div>
          <div>
            <h2 class="text-base sm:text-lg font-bold text-gray-900 dark:text-white m-0 leading-tight">
              {{ (isEdit ? 'Edit Inventory Item' : 'Add New Inventory Item') | t }}
            </h2>
            <p class="text-xs text-gray-500 dark:text-gray-400 mt-0.5 mb-0">
              {{ (isEdit ? 'Update inventory item catalog details' : 'Register a new consumable, medicine, or asset') | t }}
            </p>
          </div>
        </div>
        <button [attr.aria-label]="'Close' | t" mat-dialog-close type="button" class="p-1.5 -mr-1 text-gray-400 hover:text-gray-600 dark:hover:text-gray-200 rounded-full hover:bg-gray-100 dark:hover:bg-gray-800 transition-colors">
          <mat-icon class="!w-5 !h-5 !text-[20px]">close</mat-icon>
        </button>
      </div>

      <!-- Form Wrapping Scrollable Body & Sticky Footer -->
      <form [formGroup]="form" (ngSubmit)="onSubmit()" class="flex flex-col flex-1 min-h-0 overflow-hidden">
        
        <!-- Error State -->
        @if (error()) {
          <div class="mx-4 mt-3 sm:mx-6 sm:mt-4 p-3 rounded-xl bg-red-50 dark:bg-red-950/30 text-red-600 dark:text-red-400 text-xs border border-red-200 dark:border-red-800 font-medium shrink-0 flex items-start gap-2">
            <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-red-500 shrink-0">error</mat-icon>
            <span>{{ error() }}</span>
          </div>
        }

        <!-- Scrollable Content Body -->
        <div class="p-4 sm:p-6 space-y-4 overflow-y-auto custom-scrollbar flex-1 min-h-0">
          <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4">
            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Item Name' | t }}</mat-label>
              <input matInput formControlName="name" [placeholder]="'e.g. Oxytetracycline Injection' | t" required />
              <mat-error>{{ 'Name is required' | t }}</mat-error>
            </mat-form-field>

            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Category' | t }}</mat-label>
              <mat-select formControlName="category" required>
                @for (cat of categories; track cat.value) {
                  <mat-option [value]="cat.value">{{ cat.label | t }}</mat-option>
                }
              </mat-select>
              <mat-error>{{ 'Category is required' | t }}</mat-error>
            </mat-form-field>
          </div>

          <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4">
            <!-- Base unit: stock, average cost and every use are counted in it -->
            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Base unit (stock counted in)' | t }}</mat-label>
              <mat-select formControlName="baseUnitId" required>
                @for (u of baseUnits(); track u.id) {
                  <mat-option [value]="u.id">{{ u.name }}{{ u.description ? ' — ' + u.description : '' }}</mat-option>
                }
              </mat-select>
              <mat-hint>{{ (baseLocked ? 'Has stock — base unit is locked' : 'Manage in Inventory → Base Units') | t }}</mat-hint>
              <mat-error>{{ 'Unit is required' | t }}</mat-error>
            </mat-form-field>

            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Usually bought / issued in' | t }}</mat-label>
              <mat-select formControlName="defaultUnitId">
                <mat-option [value]="null">{{ selectedBase()?.name || ('Base unit' | t) }}</mat-option>
                @for (c of packs(); track c.id) {
                  <mat-option [value]="c.id">{{ c.name }} = {{ c.factor }} {{ selectedBase()?.name }}</mat-option>
                }
              </mat-select>
              <mat-hint>{{ 'Pre-selected on Stock In and purchase orders' | t }}</mat-hint>
            </mat-form-field>

            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Reorder Threshold' | t }}</mat-label>
              <input matInput type="number" formControlName="reorderThreshold" step="1" min="0" required />
              <mat-error>{{ 'Threshold is required' | t }}</mat-error>
            </mat-form-field>
          </div>

          @if (!isEdit) {
            <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4">
              <mat-form-field appearance="outline" class="w-full">
                <mat-label>{{ 'Initial Stock Qty' | t }}</mat-label>
                <input matInput type="number" formControlName="initialStock" step="1" min="0" />
              </mat-form-field>

              <mat-form-field appearance="outline" class="w-full">
                <mat-label>{{ 'Initial Unit Cost (BDT)' | t }}</mat-label>
                <input matInput type="number" formControlName="initialCostBdt" step="0.5" min="0" />
              </mat-form-field>
            </div>
          }

          <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4">
            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'SKU (Auto-generated if empty)' | t }}</mat-label>
              <input matInput formControlName="sku" [placeholder]="'e.g. MED-8910' | t" />
            </mat-form-field>

            <mat-form-field appearance="outline" class="w-full">
              <mat-label>{{ 'Storage Location' | t }}</mat-label>
              <input matInput formControlName="storageLocation" [placeholder]="'e.g. Cold Storage Shelf B' | t" />
            </mat-form-field>
          </div>

          <!-- Dose & withdrawal: entered once from the medicine's leaflet; protocol steps use it -->
          @if (isMedicine()) {
            <section class="rounded-xl border border-primary-200 dark:border-primary-800/60 bg-primary-50/40 dark:bg-primary-500/5 p-3 sm:p-4 space-y-4">
              <div>
                <h3 class="text-sm font-bold text-gray-900 dark:text-white m-0 flex items-center gap-1.5">
                  <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-primary-600">medication</mat-icon>
                  {{ 'Dose & withdrawal (from the medicine leaflet)' | t }}
                </h3>
                <p class="text-xs text-gray-500 dark:text-gray-400 m-0 mt-0.5">{{ 'Enter it once; health protocols that use this medicine take the dose and withdrawal from here.' | t }}</p>
              </div>

              <!-- Withdrawal -->
              <div>
                <div class="grid grid-cols-2 gap-3">
                  <label class="block">
                    <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Meat withdrawal (days)' | t }}</span>
                    <input type="number" formControlName="meatWithdrawalDays" min="0" step="1" [placeholder]="'e.g. 28' | t"
                      class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                  </label>
                  <label class="block">
                    <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Milk withdrawal (days)' | t }}</span>
                    <input type="number" formControlName="milkWithdrawalDays" min="0" step="1" [placeholder]="'e.g. 10' | t"
                      class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                  </label>
                </div>
                <p class="text-xs text-amber-800 dark:text-amber-300 m-0 mt-1.5 flex items-start gap-1">
                  <mat-icon class="!text-[14px] !w-[14px] !h-[14px] mt-0.5 shrink-0">info</mat-icon>
                  {{ 'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t }}
                </p>
              </div>

              <!-- Dose plan -->
              <div class="space-y-2">
                <span class="block text-[11px] font-semibold text-gray-500">{{ 'Dose per animal' | t }}</span>
                <div class="flex flex-wrap gap-1.5" role="radiogroup" [attr.aria-label]="'Dose per animal' | t">
                  @for (m of doseMethods; track m.label) {
                    <button type="button" role="radio" [attr.aria-checked]="doseMethod() === m.value" (click)="setDoseMethod(m.value)"
                      class="h-9 px-3 rounded-lg text-xs font-semibold border transition-colors"
                      [ngClass]="doseMethod() === m.value ? 'bg-primary-600 border-primary-600 text-white' : 'bg-white dark:bg-gray-800 border-gray-300 dark:border-gray-600 text-gray-700 dark:text-gray-200'">
                      {{ m.label | t }}
                    </button>
                  }
                </div>

                @if (doseMethod()) {
                  <label class="block max-w-[16rem]">
                    <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'What one dose is called' | t }}</span>
                    <input type="text" formControlName="doseUnitLabel" maxlength="30" [placeholder]="'e.g. bolus, ml' | t"
                      class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    <span class="block text-[11px] text-gray-500 mt-1">{{ 'Doses are taken from stock in {unit}.' | t: { unit: stockUnitName() } }}</span>
                  </label>
                }

                @if (doseMethod() === 'Fixed') {
                  <label class="block max-w-[16rem]">
                    <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Dose for every animal' | t }}</span>
                    <input type="number" formControlName="doseFixedAmount" min="0" step="0.25"
                      class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                  </label>
                }

                @if (doseMethod() === 'Linear') {
                  <div class="grid grid-cols-2 sm:grid-cols-5 gap-2 items-end">
                    <label class="block"><span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Dose' | t }}</span>
                      <input type="number" formControlName="doseAmount" min="0" step="0.25" placeholder="1" class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white"></label>
                    <label class="block"><span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'per kg' | t }}</span>
                      <input type="number" formControlName="dosePerKg" min="0" step="1" placeholder="150" class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white"></label>
                    <label class="block"><span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Round up to' | t }}</span>
                      <select formControlName="doseRounding" class="block w-full h-10 px-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white">
                        <option value="None">{{ 'No rounding' | t }}</option>
                        <option value="Half">{{ 'Nearest 0.5' | t }}</option>
                        <option value="Whole">{{ 'Whole unit' | t }}</option>
                      </select></label>
                    <label class="block"><span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Min' | t }}</span>
                      <input type="number" formControlName="doseMin" min="0" step="0.25" class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white"></label>
                    <label class="block"><span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Max' | t }}</span>
                      <input type="number" formControlName="doseMax" min="0" step="0.25" class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white"></label>
                  </div>
                  @if (linearExample(); as ex) { <p class="text-xs text-gray-600 dark:text-gray-300 m-0">{{ ex }}</p> }
                }

                @if (doseMethod() === 'WeightBands') {
                  <app-dose-band-editor [bands]="doseBands" [unit]="doseValues().doseUnitLabel || null"></app-dose-band-editor>
                }
              </div>
            </section>
          }
        </div>

        <!-- Pinned Sticky Actions Footer -->
        <div class="px-4 py-3 sm:px-6 sm:py-4 bg-gray-50/80 dark:bg-gray-800/60 border-t border-gray-100 dark:border-gray-800 flex justify-end items-center gap-3 shrink-0">
          <button type="button" mat-dialog-close [disabled]="isSubmitting()"
            class="px-4 py-2 text-sm font-semibold text-gray-700 dark:text-gray-300 bg-white dark:bg-gray-800 border border-gray-300 dark:border-gray-700 rounded-xl hover:bg-gray-50 dark:hover:bg-gray-700/50 transition-colors shadow-sm">
            {{ 'Cancel' | t }}
          </button>
          <button type="submit" [disabled]="form.invalid || doseInvalid() || isSubmitting()"
            class="px-5 py-2 text-sm font-semibold text-white bg-emerald-600 hover:bg-emerald-700 rounded-xl transition-all shadow-md shadow-emerald-500/20 inline-flex items-center gap-2 disabled:opacity-50 disabled:cursor-not-allowed">
            <mat-spinner *ngIf="isSubmitting()" diameter="16" class="!stroke-white"></mat-spinner>
            <span>{{ (isEdit ? 'Update Item' : 'Save Item') | t }}</span>
          </button>
        </div>
      </form>
    </div>
  `,
  styles: [`
    .custom-scrollbar {
      -webkit-overflow-scrolling: touch;
      overscroll-behavior: contain;
    }
    .custom-scrollbar::-webkit-scrollbar {
      width: 6px;
    }
    .custom-scrollbar::-webkit-scrollbar-track {
      background: transparent;
    }
    .custom-scrollbar::-webkit-scrollbar-thumb {
      background-color: rgba(156, 163, 175, 0.4);
      border-radius: 20px;
    }
    .custom-scrollbar:hover::-webkit-scrollbar-thumb {
      background-color: rgba(156, 163, 175, 0.7);
    }
  `],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CreateItemDialogComponent {
  readonly dialogRef = inject(MatDialogRef<CreateItemDialogComponent>);
  readonly data = inject<{ item?: InventoryItem; farmId: string }>(MAT_DIALOG_DATA);
  private readonly fb = inject(FormBuilder);
  private readonly inventoryService = inject(InventoryService);
  private readonly notify = inject(NotificationService);
  private readonly i18n = inject(I18nService);
  private readonly destroyRef = inject(DestroyRef);

  readonly isSubmitting = signal(false);
  readonly error = signal('');
  readonly isEdit = !!this.data?.item;

  readonly categories = [
    { value: InventoryCategory.Feed, label: InventoryCategoryNames[InventoryCategory.Feed] },
    { value: InventoryCategory.Medicine, label: InventoryCategoryNames[InventoryCategory.Medicine] },
    { value: InventoryCategory.Vaccine, label: InventoryCategoryNames[InventoryCategory.Vaccine] },
    { value: InventoryCategory.Chemical, label: InventoryCategoryNames[InventoryCategory.Chemical] },
    { value: InventoryCategory.Equipment, label: InventoryCategoryNames[InventoryCategory.Equipment] },
    { value: InventoryCategory.Consumable, label: InventoryCategoryNames[InventoryCategory.Consumable] },
    { value: InventoryCategory.Other, label: InventoryCategoryNames[InventoryCategory.Other] },
  ];

  readonly form = this.fb.group({
    name: [this.data?.item?.name || '', [Validators.required, Validators.maxLength(200)]],
    category: [this.data?.item?.category || InventoryCategory.Feed, [Validators.required]],
    // Linked by id, as FrostTrack's Product → UnitConversion → BaseUnit; the name is sent for display.
    baseUnitId: [this.data?.item?.baseUnitId ?? null as string | null, [Validators.required]],
    reorderThreshold: [this.data?.item?.reorderThreshold ?? 50, [Validators.required, Validators.min(0)]],
    sku: [this.data?.item?.sku || ''],
    initialStock: [this.data?.item?.currentStock ?? 0, [Validators.min(0)]],
    initialCostBdt: [this.data?.item?.weightedAverageCostBdt ?? 0, [Validators.min(0)]],
    storageLocation: [this.data?.item?.storageLocation || ''],
    defaultUnitId: [this.data?.item?.defaultUnitId ?? null as string | null],
    // The medicine's leaflet: withdrawal and dose plan (medicine / vaccine only).
    meatWithdrawalDays: [this.data?.item?.meatWithdrawalDays ?? null as number | null, [Validators.min(0), Validators.max(3650)]],
    milkWithdrawalDays: [this.data?.item?.milkWithdrawalDays ?? null as number | null, [Validators.min(0), Validators.max(3650)]],
    doseUnitLabel: [this.data?.item?.doseUnitLabel ?? '', [Validators.maxLength(30)]],
    doseFixedAmount: [this.data?.item?.doseFixedAmount ?? null as number | null, [Validators.min(0)]],
    doseAmount: [this.data?.item?.doseAmount ?? null as number | null, [Validators.min(0)]],
    dosePerKg: [this.data?.item?.dosePerKg ?? null as number | null, [Validators.min(0)]],
    doseRounding: [this.data?.item?.doseRounding ?? 'None'],
    doseMin: [this.data?.item?.doseMin ?? null as number | null, [Validators.min(0)]],
    doseMax: [this.data?.item?.doseMax ?? null as number | null, [Validators.min(0)]],
  });

  /** The leaflet's weight table (outside the form: it only counts when "By weight table" is chosen). */
  readonly doseBands: FormArray<FormGroup> = doseBandsArray(this.fb, this.data?.item?.doseBands);

  readonly doseMethods: { value: Exclude<DoseMethod, 'FromMedicine'> | null; label: string }[] = [
    { value: null, label: 'No dose plan' },
    { value: 'Fixed', label: 'Same for every animal' },
    { value: 'Linear', label: 'By weight (per kg)' },
    { value: 'WeightBands', label: 'By weight table' },
  ];
  readonly doseMethod = signal<Exclude<DoseMethod, 'FromMedicine'> | null>((this.data?.item?.doseMethod as Exclude<DoseMethod, 'FromMedicine'> | null | undefined) ?? null);
  private readonly category = signal(this.form.controls.category.value);
  readonly isMedicine = computed(() => this.category() === InventoryCategory.Medicine || this.category() === InventoryCategory.Vaccine);
  readonly doseValues = signal(this.form.getRawValue());

  setDoseMethod(method: Exclude<DoseMethod, 'FromMedicine'> | null): void {
    this.doseMethod.set(method);
  }

  /** "Example: a 290 kg animal gets 2 bolus" for a linear dose. */
  readonly linearExample = computed(() => {
    const v = this.doseValues();
    const dose = linearDose({ amount: Number(v.doseAmount), perKg: Number(v.dosePerKg), rounding: v.doseRounding as 'None' | 'Half' | 'Whole',
      min: v.doseMin, max: v.doseMax }, 290);
    if (dose === null) return null;
    return this.i18n.t('Example: a {kg} kg animal gets {dose} {unit}', {
      kg: 290, dose: formatDoseAmount(dose, this.i18n.isBangla ? 'bn-BD' : 'en-US'), unit: v.doseUnitLabel ? this.i18n.t(v.doseUnitLabel) : '',
    });
  });

  stockUnitName(): string {
    return this.selectedBase()?.name || this.data?.item?.unitOfMeasure || '';
  }

  /** The chosen dose plan is incomplete (blocks saving, as the server would refuse it). */
  doseInvalid(): boolean {
    if (!this.isMedicine()) return false;
    const v = this.doseValues();
    switch (this.doseMethod()) {
      case 'Fixed': return !(Number(v.doseFixedAmount) > 0);
      case 'Linear': return !(Number(v.doseAmount) > 0 && Number(v.dosePerKg) > 0);
      case 'WeightBands': return this.doseBands.invalid;
      default: return false;
    }
  }

  /** Changing the base unit of an item that holds stock would silently re-scale it. */
  readonly baseLocked = this.isEdit && (this.data?.item?.currentStock ?? 0) > 0;

  readonly baseUnits = toSignal(
    this.inventoryService.getUnits().pipe(map(u => u.filter(x => x.isActive))),
    { initialValue: [] as MeasureUnit[] }
  );
  private readonly baseId = signal<string | null>(this.data?.item?.baseUnitId ?? null);

  readonly selectedBase = computed(() => this.baseUnits().find(u => u.id === this.baseId()));

  /** Packs of the chosen base unit (everything except the base unit itself). */
  readonly packs = computed<UnitConversion[]>(() =>
    this.selectedBase()?.conversions.filter(c => !c.isBase && c.isActive) ?? []);

  constructor() {
    this.form.controls.category.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(c => this.category.set(c));
    this.form.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.doseValues.set(this.form.getRawValue()));
    if (this.baseLocked) this.form.controls.baseUnitId.disable();
    this.form.controls.baseUnitId.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(v => {
        if (v !== this.baseId()) this.form.controls.defaultUnitId.setValue(null);
        this.baseId.set(v);
      });

    // No link yet (new item, or one from before units): start on the unit its name matches, else kg.
    effect(() => {
      const units = this.baseUnits();
      if (!units.length || this.form.controls.baseUnitId.value) return;
      const name = (this.data?.item?.unitOfMeasure || 'kg').toLowerCase();
      const match = units.find(u => u.name.toLowerCase() === name) ?? units.find(u => u.name.toLowerCase() === 'kg');
      if (match) untracked(() => {
        this.baseId.set(match.id);
        this.form.controls.baseUnitId.setValue(match.id, { emitEvent: false });
      });
    });
  }

  onSubmit(): void {
    if (this.form.invalid || this.doseInvalid()) {
      this.form.markAllAsTouched();
      return;
    }

    this.isSubmitting.set(true);
    this.error.set('');

    const formVal = this.form.getRawValue();
    const medicine = this.isMedicine();
    const method = medicine ? this.doseMethod() : null;
    const n = (x: unknown) => x === null || x === undefined || x === '' ? null : Number(x);
    const val = {
      ...formVal,
      meatWithdrawalDays: medicine ? n(formVal.meatWithdrawalDays) : null,
      milkWithdrawalDays: medicine ? n(formVal.milkWithdrawalDays) : null,
      doseMethod: method,
      doseUnitLabel: method ? (formVal.doseUnitLabel || null) : null,
      doseFixedAmount: method === 'Fixed' ? n(formVal.doseFixedAmount) : null,
      doseAmount: method === 'Linear' ? n(formVal.doseAmount) : null,
      dosePerKg: method === 'Linear' ? n(formVal.dosePerKg) : null,
      doseRounding: method === 'Linear' ? formVal.doseRounding : 'None',
      doseMin: method === 'Linear' ? n(formVal.doseMin) : null,
      doseMax: method === 'Linear' ? n(formVal.doseMax) : null,
      doseBands: method === 'WeightBands' ? doseBandsValue(this.doseBands) : null,
      unitOfMeasure: this.selectedBase()?.name ?? this.data?.item?.unitOfMeasure ?? 'kg',
      farmId: this.data.farmId,
      sku: formVal.sku ? formVal.sku : null,
      storageLocation: formVal.storageLocation ? formVal.storageLocation : null
    };

    const request$: Observable<any> = this.isEdit && this.data.item
      ? this.inventoryService.updateItem(this.data.item.id, val as any)
      : this.inventoryService.createItem(val as any);

    request$.subscribe({
      next: () => {
        this.isSubmitting.set(false);
        this.notify.success(this.i18n.t(this.isEdit ? 'Inventory item updated successfully.' : 'Inventory item created successfully.'));
        this.dialogRef.close(true);
      },
      error: (err: any) => {
        this.isSubmitting.set(false);
        this.error.set(parseApiError(err));
      }
    });
  }
}
