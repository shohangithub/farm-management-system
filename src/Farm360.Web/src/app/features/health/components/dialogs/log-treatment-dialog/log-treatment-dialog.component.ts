import { Component, inject, signal, computed, ChangeDetectionStrategy, DestroyRef, OnInit } from "@angular/core";
import { takeUntilDestroyed } from "@angular/core/rxjs-interop";
import { CommonModule } from "@angular/common";
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from "@angular/forms";
import { MatDialogModule, MatDialogRef, MAT_DIALOG_DATA } from "@angular/material/dialog";
import { MatButtonModule } from "@angular/material/button";
import { MatFormFieldModule } from "@angular/material/form-field";
import { MatInputModule } from "@angular/material/input";
import { MatIconModule } from "@angular/material/icon";
import { MatAutocompleteModule } from "@angular/material/autocomplete";
import { MatSnackBarModule } from "@angular/material/snack-bar";
import { Observable } from "rxjs";
import { map, startWith } from "rxjs/operators";
import { HealthService } from "../../../services/health.service";
import { InventoryService } from "../../../../inventory/services/inventory.service";
import { InventoryItem, InventoryCategory } from "../../../../inventory/models/inventory.models";
import { AnimalPickerComponent } from "../../../../../shared/components/animal-picker/animal-picker.component";
import { WorkingContextService } from "../../../../../core/services/working-context.service";
import { parseApiError } from "../../../../../core/utils/error-parser";
import { UnitPickerComponent, UnitSelection } from "../../../../inventory/components/unit-picker/unit-picker.component";
import { MedicalTreatmentDto, TreatmentStatus } from "../../../models/health.models";

import { toLocalIsoDate } from '../../../../../shared/utils/local-date';
import { NotificationService } from '../../../../../shared/services/notification.service';
import { MoneyPipe } from '../../../../../shared/pipes/money.pipe';
import { TranslatePipe } from '../../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../../core/i18n/i18n.service';
@Component({
  selector: "app-log-treatment-dialog",
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MoneyPipe, 
    CommonModule,
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatIconModule,
    MatAutocompleteModule,
    MatSnackBarModule,
    AnimalPickerComponent,
    UnitPickerComponent,
    TranslatePipe,
  ],
  template: `
    <div class="bg-white dark:bg-surface-dark rounded-2xl overflow-hidden shadow-2xl flex flex-col max-h-[90vh]">
      <!-- Header -->
      <div
        class="px-6 py-4 border-b border-gray-100 dark:border-gray-800 bg-gray-50/50 dark:bg-gray-800/30 flex items-center justify-between shrink-0"
      >
        <div>
          <h2 class="text-lg font-bold text-gray-900 dark:text-white flex items-center gap-2 m-0">
            <mat-icon class="!text-[20px] !w-[20px] !h-[20px] text-primary-600">medical_services</mat-icon>
            {{ (isEditMode() ? "Edit Medical Treatment" : "Log Medical Treatment") | t }}
          </h2>
          <p class="text-xs text-gray-500 dark:text-gray-400 mt-0.5 mb-0">
            {{
              (isEditMode()
                ? "Update diagnosis, medication, dosage, and cost details"
                : "Record animal medical treatment and medication") | t
            }}
          </p>
        </div>
        <button
          mat-dialog-close
          type="button"
          class="p-2 -mr-2 text-gray-400 hover:text-gray-600 dark:hover:text-gray-300 rounded-full hover:bg-gray-100 dark:hover:bg-gray-700 transition-colors" [attr.aria-label]="'Close' | t">
          <mat-icon class="!text-[20px] !w-[20px] !h-[20px]">close</mat-icon>
        </button>
      </div>

      <!-- Content -->
      <form [formGroup]="form" (ngSubmit)="onSubmit()" class="flex flex-col overflow-hidden">
        <!-- Error State -->
        <div
          *ngIf="error()"
          class="mx-6 mt-4 p-3 bg-red-50 dark:bg-red-900/30 text-red-700 dark:text-red-300 border border-red-200 dark:border-red-800 rounded-lg text-sm whitespace-pre-wrap flex items-start gap-2"
        >
          <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-red-500 mt-0.5 shrink-0">error</mat-icon>
          <span>{{ error() }}</span>
        </div>

        <div class="p-6 space-y-4 overflow-y-auto custom-scrollbar flex-1">
          <!-- Animal Selection -->
          <div class="space-y-1.5">
            <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">
              {{ 'Selected Animal' | t }} <span class="text-red-500">*</span>
            </label>
            <app-animal-picker formControlName="animalId"></app-animal-picker>
            <p *ngIf="form.get('animalId')?.touched && form.get('animalId')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
          </div>

          <!-- Status & End Date (Visible in Edit Mode) -->
          <div
            *ngIf="isEditMode()"
            class="grid grid-cols-1 md:grid-cols-2 gap-4 p-3.5 bg-amber-50/60 dark:bg-amber-950/20 rounded-xl border border-amber-200/70 dark:border-amber-800/40"
          >
            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-amber-900 dark:text-amber-200"
                >{{ 'Treatment Status' | t }}</label
              >
              <select
                formControlName="status"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              >
                <option [value]="treatmentStatus.Ongoing">{{ 'Ongoing' | t }}</option>
                <option [value]="treatmentStatus.Completed">{{ 'Completed' | t }}</option>
                <option [value]="treatmentStatus.Failed">{{ 'Failed' | t }}</option>
                <option [value]="treatmentStatus.Discontinued">{{ 'Discontinued' | t }}</option>
              </select>
            </div>
            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-amber-900 dark:text-amber-200"
                >{{ 'End Date (Optional)' | t }}</label
              >
              <input
                type="date"
                formControlName="endDate"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
            </div>
          </div>

          <!-- Diagnosis -->
          <div class="space-y-1.5">
            <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
              >{{ 'Diagnosis' | t }} <span class="text-red-500">*</span></label
            >
            <input
              type="text"
              formControlName="diagnosis"
              [placeholder]="'e.g. Mastitis, Foot Rot...' | t"
              class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
            />
            <p *ngIf="form.get('diagnosis')?.touched && form.get('diagnosis')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
          </div>

          <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
            <div class="space-y-1.5 md:col-span-1">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Inventory Item' | t }}</label>
              <select
                formControlName="inventoryItemId"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              >
                <option [value]="null">{{ '-- Select (Optional) --' | t }}</option>
                @for (item of inventoryItems(); track item.id) {
                  <option [value]="item.id">{{ item.name }} ({{ item.currentStock }} {{ item.unitOfMeasure }})</option>
                }
              </select>
            </div>

            <div class="space-y-1.5 md:col-span-2">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                >{{ 'Medication Name' | t }} <span class="text-red-500">*</span></label
              >
              <input
                type="text"
                formControlName="medicationName"
                [placeholder]="'e.g. Oxytet 20%' | t"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="form.get('medicationName')?.touched && form.get('medicationName')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
            </div>

            <div class="space-y-1.5 md:col-span-1">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Consumption Qty' | t }}</label>
              <input
                type="number"
                formControlName="consumptionQuantity"
                min="0"
                step="any"
                [placeholder]="'Stock to deduct' | t"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="form.get('consumptionQuantity')?.touched && form.get('consumptionQuantity')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0 } }}</p>
              <!-- e.g. 1 "Bottle (10 ml)", or the base unit; stock is deducted in the base unit -->
              <app-unit-picker
                *ngIf="form.value.inventoryItemId"
                [itemId]="form.value.inventoryItemId"
                [quantity]="form.value.consumptionQuantity"
                [useDefault]="false"
                (selectionChange)="onUnit($event)"
              ></app-unit-picker>
            </div>

            <div class="grid grid-cols-2 gap-2 md:col-span-2">
              <div class="space-y-1.5">
                <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                  >{{ 'Dosage' | t }} <span class="text-red-500">*</span></label
                >
                <input
                  type="number"
                  formControlName="dosageAmount"
                  min="0.1"
                  step="0.1"
                  class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
                />
                <p *ngIf="form.get('dosageAmount')?.touched && form.get('dosageAmount')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
                <p *ngIf="form.get('dosageAmount')?.touched && form.get('dosageAmount')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0.1 } }}</p>
              </div>
              <div class="space-y-1.5">
                <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                  >{{ 'Unit' | t }} <span class="text-red-500">*</span></label
                >
                <select
                  formControlName="dosageUnit"
                  class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
                >
                  <option value="ml">{{ 'ml' | t }}</option>
                  <option value="pack">{{ 'pack' | t }}</option>
                  <option value="psc">{{ 'psc' | t }}</option>
                  <option value="mg">{{ 'mg' | t }}</option>
                  <option value="g">{{ 'g' | t }}</option>
                  <option value="bolus">{{ 'bolus' | t }}</option>
                  <option value="tablets">{{ 'tablets' | t }}</option>
                </select>
                <p *ngIf="form.get('dosageUnit')?.touched && form.get('dosageUnit')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
              </div>
            </div>
            <!-- More than on hand: the server records the treatment but takes nothing from stock and books the cost as cash. -->
            <div
              *ngIf="stockShortfall() as sf"
              role="alert"
              class="md:col-span-3 p-3 bg-amber-50 dark:bg-amber-900/20 text-amber-800 dark:text-amber-200 border border-amber-200 dark:border-amber-800 rounded-lg text-xs flex items-start gap-2"
            >
              <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-amber-500 shrink-0">warning</mat-icon>
              <span>
                {{ 'Only {qty} {unit} in stock — nothing will be taken from stock and the cost will be booked as a cash purchase. Record the Stock In first to keep stock correct.' | t: { qty: (sf.available | number: '1.0-3'), unit: sf.unit } }}
              </span>
            </div>
          </div>

          <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                >{{ 'Milk Withdrawal (Days)' | t }}</label
              >
              <input
                type="number"
                formControlName="milkWithdrawalDays"
                min="0"
                placeholder="0"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="form.get('milkWithdrawalDays')?.touched && form.get('milkWithdrawalDays')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
              <p *ngIf="form.get('milkWithdrawalDays')?.touched && form.get('milkWithdrawalDays')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0 } }}</p>
            </div>

            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                >{{ 'Meat Withdrawal (Days)' | t }}</label
              >
              <input
                type="number"
                formControlName="meatWithdrawalDays"
                min="0"
                placeholder="0"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="form.get('meatWithdrawalDays')?.touched && form.get('meatWithdrawalDays')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
              <p *ngIf="form.get('meatWithdrawalDays')?.touched && form.get('meatWithdrawalDays')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0 } }}</p>
            </div>
          </div>
          <p class="-mt-2 mb-0 text-xs text-gray-500 dark:text-gray-400 flex items-start gap-1">
            <mat-icon class="!text-[14px] !w-[14px] !h-[14px] shrink-0 mt-px">info</mat-icon>
            <span>
              {{ 'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t }}
              <span *ngIf="withdrawalFromLeaflet()" class="ml-1 font-semibold text-primary-700 dark:text-primary-300">{{ 'From the medicine leaflet' | t }}</span>
            </span>
          </p>

          <div class="grid grid-cols-1 md:grid-cols-2 gap-4">
            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
                >{{ 'Start Date' | t }} <span class="text-red-500">*</span></label
              >
              <input
                type="date"
                formControlName="startDate"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="form.get('startDate')?.touched && form.get('startDate')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
            </div>

            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Treatment Cost (BDT)' | t }}</label>
              <input
                type="number"
                formControlName="costBdt"
                min="0"
                step="0.01"
                placeholder="0"
                class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
              />
              <p *ngIf="stockCost() as sc" class="text-[11px] text-gray-500 dark:text-gray-400 m-0">
                {{ 'Medicine from stock:' | t }} {{ sc.qty }} {{ sc.unit }} × {{ sc.unitCost | money:2 }} =
                <b>{{ sc.total | money:2 }}</b
                >. {{ 'Add any vet fee on top.' | t }}
                <button
                  type="button"
                  *ngIf="form.get('costBdt')?.value !== sc.total"
                  (click)="resetCost()"
                  class="text-primary-600 font-semibold underline ml-1"
                >
                  {{ 'Use {amount}' | t: { amount: (sc.total | money:2) } }}
                </button>
              </p>
            </div>
          </div>

          <div class="space-y-1.5">
            <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Veterinarian Name' | t }}</label>
            <input
              type="text"
              formControlName="veterinarianName"
              [placeholder]="'Dr. John Doe' | t"
              [matAutocomplete]="autoVet"
              class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow"
            />
            <mat-autocomplete #autoVet="matAutocomplete">
              <mat-option *ngFor="let option of filteredVetNames$ | async" [value]="option">
                {{ option }}
              </mat-option>
            </mat-autocomplete>
          </div>

          <div class="space-y-1.5">
            <label class="block text-xs font-bold uppercase tracking-wider text-gray-500"
              >{{ 'Notes / Administration Route' | t }}</label
            >
            <textarea
              formControlName="notes"
              rows="2"
              [placeholder]="'e.g. IM injection in neck area...' | t"
              class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow resize-none"
            ></textarea>
          </div>
        </div>

        <!-- Footer Actions -->
        <div
          class="px-6 py-4 border-t border-gray-100 dark:border-gray-800 bg-gray-50 dark:bg-gray-800/50 flex justify-end gap-3 shrink-0"
        >
          <button
            type="button"
            mat-dialog-close
            [disabled]="isSubmitting()"
            class="px-4 py-2 text-sm font-semibold text-gray-700 dark:text-gray-300 bg-white dark:bg-gray-800 border border-gray-300 dark:border-gray-700 rounded-xl hover:bg-gray-50 transition-colors shadow-sm"
          >
            {{ 'Cancel' | t }}
          </button>
          <button
            type="submit"
            [disabled]="form.invalid || isSubmitting()"
            class="px-5 py-2 text-sm font-semibold text-white bg-primary-600 rounded-xl hover:bg-primary-700 transition-colors shadow-sm shadow-primary-500/30 disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2"
          >
            <mat-icon *ngIf="isSubmitting()" class="animate-spin !w-[18px] !h-[18px] !text-[18px]">autorenew</mat-icon>
            <span>{{ (isSubmitting() ? "Saving..." : isEditMode() ? "Update Treatment" : "Save Treatment") | t }}</span>
          </button>
        </div>
      </form>
    </div>
  `,
  styles: [
    `
      .custom-scrollbar::-webkit-scrollbar {
        width: 6px;
      }
      .custom-scrollbar::-webkit-scrollbar-track {
        background: transparent;
      }
      .custom-scrollbar::-webkit-scrollbar-thumb {
        background-color: rgba(156, 163, 175, 0.5);
        border-radius: 20px;
      }
      .custom-scrollbar:hover::-webkit-scrollbar-thumb {
        background-color: rgba(156, 163, 175, 0.8);
      }
    `,
  ],
})
export class LogTreatmentDialog implements OnInit {
  private fb = inject(FormBuilder);
  private healthService = inject(HealthService);
  private inventoryService = inject(InventoryService);
  private contextService = inject(WorkingContextService);
  private dialogRef = inject(MatDialogRef<LogTreatmentDialog>);
  private readonly notify = inject(NotificationService);
  private readonly i18n = inject(I18nService);
  private destroyRef = inject(DestroyRef);
  public data: { treatment?: MedicalTreatmentDto } = inject(MAT_DIALOG_DATA, { optional: true }) ?? {};

  readonly treatmentStatus = TreatmentStatus;
  readonly isEditMode = computed(() => !!this.data?.treatment);

  form: FormGroup;
  isSubmitting = signal(false);
  error = signal("");
  inventoryItems = signal<InventoryItem[]>([]);
  /** Stock value of the medicine used: consumption qty × the item's average cost. */
  stockCost = signal<{ qty: number; unit: string; unitCost: number; total: number } | null>(null);
  /** Unit the consumption is entered in (null = the item's base unit). */
  consumptionUnit = signal<UnitSelection | null>(null);
  /** Set when the quantity (in base units) is more than the item has on hand. */
  stockShortfall = signal<{ available: number; unit: string } | null>(null);
  /** Last stock value written into the cost, so a vet fee typed on top survives a qty change. */
  private lastStockValue = 0;
  private loadingExisting = false;
  knownVetNames = signal<string[]>([]);
  filteredVetNames$!: Observable<string[]>;

  constructor() {
    this.form = this.fb.group({
      animalId: ["", Validators.required],
      diagnosis: ["", Validators.required],
      medicationName: ["", Validators.required],
      dosageAmount: [1, [Validators.required, Validators.min(0.1)]],
      dosageUnit: ["ml", Validators.required],
      milkWithdrawalDays: [0, [Validators.required, Validators.min(0)]],
      meatWithdrawalDays: [0, [Validators.required, Validators.min(0)]],
      startDate: [toLocalIsoDate(), Validators.required],
      endDate: [null],
      costBdt: [0, [Validators.required, Validators.min(0)]],
      veterinarianName: [""],
      status: [TreatmentStatus.Ongoing],
      notes: [""],
      inventoryItemId: [null],
      consumptionQuantity: [null, [Validators.min(0)]],
    });
  }

  ngOnInit() {
    this.filteredVetNames$ = this.form.get("veterinarianName")!.valueChanges.pipe(
      startWith(""),
      map((value) => this._filterVets(value || "")),
    );

    const farmId = this.contextService.currentFarmValue?.id;
    if (farmId) {
      this.healthService
        .getVetVisits({ farmId, pageSize: 100 })
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (res) => {
            const uniqueNames = Array.from(new Set(res.items.map((v) => v.vetName).filter(Boolean)));
            this.knownVetNames.update((names) => Array.from(new Set([...names, ...uniqueNames])));
          },
          error: () => {},
        });

      this.healthService
        .getTreatments({ farmId, pageSize: 100 })
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (res) => {
            const uniqueNames = Array.from(
              new Set(res.items.map((t) => t.veterinarianName).filter(Boolean)),
            ) as string[];
            this.knownVetNames.update((names) => Array.from(new Set([...names, ...uniqueNames])));
          },
          error: () => {},
        });
    }

    this.inventoryService
      .getItems({ category: InventoryCategory.Medicine, pageSize: 100 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.inventoryItems.set(res.items);
          // Editing: show the stock value without changing the saved cost.
          this.loadingExisting = this.isEditMode();
          this.recalculateCost();
          this.loadingExisting = false;
        },
      });

    // Treatment cost follows the medicine used: qty × average stock cost (+ whatever was added on top).
    this.form
      .get("consumptionQuantity")
      ?.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.recalculateCost());

    this.form
      .get("inventoryItemId")
      ?.valueChanges.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((id) => {
        if (id && !this.isEditMode()) {
          const item = this.inventoryItems().find((i) => i.id === id);
          if (item) {
            this.form.patchValue({
              medicationName: item.name,
              consumptionQuantity: this.form.get("dosageAmount")?.value,
            });
            this.prefillWithdrawal(item);
          }
        }
        this.recalculateCost();
      });

    // Populate existing values if editing
    if (this.data?.treatment) {
      const t = this.data.treatment;
      this.loadingExisting = true; // keep the saved cost; only show its stock value
      this.form.patchValue({
        animalId: t.animalId,
        diagnosis: t.diagnosis,
        medicationName: t.medicationName,
        dosageAmount: t.dosageAmount,
        dosageUnit: t.dosageUnit,
        milkWithdrawalDays: t.milkWithdrawalDays,
        meatWithdrawalDays: t.meatWithdrawalDays,
        startDate: t.startDate ? toLocalIsoDate(new Date(t.startDate)) : "",
        endDate: t.endDate ? toLocalIsoDate(new Date(t.endDate)) : null,
        costBdt: t.costBdt,
        veterinarianName: t.veterinarianName || "",
        status: t.status || TreatmentStatus.Ongoing,
        notes: t.notes || "",
        inventoryItemId: t.inventoryItemId || null,
        consumptionQuantity: t.consumptionQuantity || null,
      });
      this.loadingExisting = false;
    }
  }

  /** The withdrawal days shown came from the medicine's leaflet (stock item). */
  readonly withdrawalFromLeaflet = signal(false);

  /**
   * Fills the meat / milk withdrawal days from the medicine's leaflet information when the user has
   * not typed them (still 0 or untouched).
   */
  private prefillWithdrawal(item: InventoryItem): void {
    const info = item as InventoryItem & { meatWithdrawalDays?: number | null; milkWithdrawalDays?: number | null };
    const meat = this.form.get("meatWithdrawalDays")!;
    const milk = this.form.get("milkWithdrawalDays")!;
    let filled = false;
    if (info.meatWithdrawalDays != null && (meat.pristine || !Number(meat.value))) {
      meat.setValue(info.meatWithdrawalDays);
      filled = true;
    }
    if (info.milkWithdrawalDays != null && (milk.pristine || !Number(milk.value))) {
      milk.setValue(info.milkWithdrawalDays);
      filled = true;
    }
    this.withdrawalFromLeaflet.set(filled);
  }

  private recalculateCost(): void {
    const id = this.form.get("inventoryItemId")?.value;
    const qty = Number(this.form.get("consumptionQuantity")?.value) || 0;
    const item = id ? this.inventoryItems().find((i) => i.id === id) : undefined;
    const costControl = this.form.get("costBdt")!;
    const current = Number(costControl.value) || 0;

    // Mirrors TreatmentLoggedStockDeductionHandler: short stock is not deducted at all.
    // Only for new treatments; an edit's earlier deduction is already in the stock figure.
    const baseQty = qty * (this.consumptionUnit()?.factor ?? 1);
    this.stockShortfall.set(
      item && qty > 0 && !this.isEditMode() && baseQty > (item.currentStock ?? 0)
        ? { available: item.currentStock ?? 0, unit: item.unitOfMeasure }
        : null,
    );

    if (!item || qty <= 0) {
      // Medicine no longer from stock: keep only what was added on top of the old stock value.
      if (this.stockCost() && !this.loadingExisting) {
        costControl.setValue(Math.max(0, Math.round((current - this.lastStockValue) * 100) / 100));
      }
      this.stockCost.set(null);
      this.lastStockValue = 0;
      return;
    }

    // Cost per entered unit = average cost per base unit × base units in it.
    const unitCost = (item.weightedAverageCostBdt || 0) * (this.consumptionUnit()?.factor ?? 1);
    const total = Math.round(qty * unitCost * 100) / 100;
    this.stockCost.set({ qty, unit: this.consumptionUnit()?.name || item.unitOfMeasure, unitCost, total });

    if (this.loadingExisting) {
      this.lastStockValue = total;
      return;
    }
    const extra = Math.max(0, current - this.lastStockValue);
    costControl.setValue(Math.round((total + extra) * 100) / 100);
    this.lastStockValue = total;
  }

  onUnit(sel: UnitSelection): void {
    this.consumptionUnit.set(sel);
    this.recalculateCost();
  }

  resetCost(): void {
    const sc = this.stockCost();
    if (!sc) return;
    this.form.get("costBdt")!.setValue(sc.total);
    this.lastStockValue = sc.total;
  }

  private _filterVets(value: string): string[] {
    const filterValue = (value || "").toLowerCase();
    return this.knownVetNames().filter((name) => name.toLowerCase().includes(filterValue));
  }

  onSubmit() {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.notify.error(this.i18n.t("Please fill in all required fields correctly."));
      return;
    }

    this.isSubmitting.set(true);
    this.error.set("");

    const val = this.form.value;

    if (this.isEditMode()) {
      const updateRequest = {
        diagnosis: val.diagnosis,
        medicationName: val.medicationName,
        dosageAmount: val.dosageAmount,
        dosageUnit: val.dosageUnit,
        milkWithdrawalDays: val.milkWithdrawalDays,
        meatWithdrawalDays: val.meatWithdrawalDays,
        startDate: val.startDate,
        endDate: val.endDate ? val.endDate : null,
        costBdt: val.costBdt,
        veterinarianName: val.veterinarianName?.trim() || null,
        notes: val.notes?.trim() || null,
        status: val.status || TreatmentStatus.Ongoing,
        inventoryItemId: val.inventoryItemId || null,
        consumptionQuantity: val.consumptionQuantity || null,
        consumptionUnitId: this.consumptionUnit()?.unitId ?? null,
      };

      this.healthService.updateTreatment(this.data.treatment!.id, updateRequest).subscribe({
        next: () => {
          this.isSubmitting.set(false);
          this.notify.success(this.i18n.t("Treatment updated successfully!"));
          this.dialogRef.close(true);
        },
        error: (err) => {
          const parsedMsg = parseApiError(err, "Failed to update treatment. Please try again.");
          this.error.set(parsedMsg);
          this.notify.error(parsedMsg);
          this.isSubmitting.set(false);
        },
      });
      return;
    }

    const farmId = this.contextService.currentFarmValue?.id || "";
    if (!farmId) {
      const msg = this.i18n.t("No farm context available.");
      this.error.set(msg);
      this.notify.error(msg);
      this.isSubmitting.set(false);
      return;
    }

    const createRequest = {
      farmId: farmId,
      animalId: val.animalId,
      diagnosis: val.diagnosis,
      medicationName: val.medicationName,
      dosageAmount: val.dosageAmount,
      dosageUnit: val.dosageUnit,
      milkWithdrawalDays: val.milkWithdrawalDays,
      meatWithdrawalDays: val.meatWithdrawalDays,
      startDate: toLocalIsoDate(new Date(val.startDate)),
      costBdt: val.costBdt,
      veterinarianName: val.veterinarianName?.trim() || null,
      notes: val.notes?.trim() || null,
      inventoryItemId: val.inventoryItemId || null,
      consumptionQuantity: val.consumptionQuantity || null,
        consumptionUnitId: this.consumptionUnit()?.unitId ?? null,
    };

    this.healthService.logTreatment(createRequest).subscribe({
      next: () => {
        this.isSubmitting.set(false);
        this.notify.success(this.i18n.t("Treatment logged successfully!"));
        this.dialogRef.close(true);
      },
      error: (err) => {
        const parsedMsg = parseApiError(err, "Failed to log treatment. Please try again.");
        this.error.set(parsedMsg);
        this.notify.error(parsedMsg);
        this.isSubmitting.set(false);
      },
    });
  }
}
