import { Component, inject, Inject, Optional, signal, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogRef, MatDialogModule, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatSnackBarModule } from '@angular/material/snack-bar';
import { HealthService } from '../../../services/health.service';
import { InventoryService } from '../../../../inventory/services/inventory.service';
import { InventoryItem, InventoryCategory, UnitConversion } from '../../../../inventory/models/inventory.models';
import { AnimalSpecies, SPECIES_LABELS } from '../../../../livestock/models/animal.models';
import { parseApiError } from '../../../../../core/utils/error-parser';
import { NotificationService } from '../../../../../shared/services/notification.service';
import { TranslatePipe } from '../../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../../core/i18n/i18n.service';
import { DoseBandEditorComponent, doseBandsArray, doseBandsValue } from '../../dose-band-editor/dose-band-editor.component';
import { DoseBand, DoseMethod, bandsProblem, formatDoseAmount, hasDosePlan, hasWithdrawal, medicineDose } from '../../../utils/dose-plan';

@Component({
  selector: 'app-create-protocol-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    CommonModule, 
    ReactiveFormsModule, 
    MatDialogModule, 
    MatButtonModule, 
    MatIconModule, 
    MatTooltipModule,
    MatSnackBarModule,
    TranslatePipe,
    DoseBandEditorComponent
  ],
  template: `
    <div class="bg-white dark:bg-surface-dark rounded-2xl overflow-hidden shadow-2xl flex flex-col max-h-[90vh]">
      <!-- Header -->
      <div class="px-6 py-4 border-b border-gray-100 dark:border-gray-800 bg-gray-50/50 dark:bg-gray-800/30 flex items-center justify-between shrink-0">
        <div>
          <h2 class="text-lg font-bold text-gray-900 dark:text-white flex items-center gap-2 m-0">
            <mat-icon class="!text-[20px] !w-[20px] !h-[20px] text-gray-500">list_alt</mat-icon>
            @if (form.get('isDeworming')?.value) {
              {{ (isEditMode ? 'Edit Deworming Protocol' : 'Create Deworming Protocol') | t }}
            } @else {
              {{ (isEditMode ? 'Edit Vaccination Protocol' : 'Create Vaccination Protocol') | t }}
            }
          </h2>
          <p class="text-xs text-gray-500 dark:text-gray-400 mt-0.5 mb-0">{{ (form.get('isDeworming')?.value ? 'Define the deworming schedule by target age' : 'Define standardized vaccination schedule by target age') | t }}</p>
        </div>
        <button mat-dialog-close type="button" class="p-2 -mr-2 text-gray-400 hover:text-gray-600 dark:hover:text-gray-300 rounded-full hover:bg-gray-100 dark:hover:bg-gray-700 transition-colors" [attr.aria-label]="'Close' | t">
          <mat-icon class="!text-[20px] !w-[20px] !h-[20px]">close</mat-icon>
        </button>
      </div>

      <!-- Content -->
      <form [formGroup]="form" (ngSubmit)="onSubmit()" class="flex flex-col overflow-hidden">
        
        <!-- Error State -->
        <div *ngIf="error()" class="mx-6 mt-4 p-3 bg-red-50 dark:bg-red-900/30 text-red-700 dark:text-red-300 border border-red-200 dark:border-red-800 rounded-lg text-sm whitespace-pre-wrap flex items-start gap-2">
          <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-red-500 mt-0.5 shrink-0">error</mat-icon>
          <span>{{ error() }}</span>
        </div>

        <div class="p-6 space-y-5 overflow-y-auto custom-scrollbar flex-1">
          
          <div class="grid grid-cols-1 md:grid-cols-3 gap-4">
            <div class="space-y-1.5 md:col-span-2">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Protocol Title' | t }} <span class="text-red-500">*</span></label>
              <input type="text" formControlName="title" [placeholder]="'e.g. Standard Cattle Vaccination Schedule' | t"
                     class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow">
              <p *ngIf="form.get('title')?.touched && form.get('title')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
              <p *ngIf="form.get('title')?.touched && form.get('title')?.hasError('maxlength')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be {max} characters or fewer.' | t: { max: 200 } }}</p>
            </div>

            <div class="space-y-1.5">
              <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Target Species' | t }} <span class="text-red-500">*</span></label>
              <select formControlName="targetSpecies"
                      class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow">
                <option [ngValue]="null" disabled>{{ '-- Select Species --' | t }}</option>
                <option *ngFor="let s of speciesOptions" [ngValue]="s.value">{{ s.label | t }}</option>
              </select>
              <p *ngIf="form.get('targetSpecies')?.touched && form.get('targetSpecies')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
            </div>
          </div>

          <div class="space-y-1.5">
            <label class="block text-xs font-bold uppercase tracking-wider text-gray-500">{{ 'Description' | t }}</label>
            <textarea formControlName="description" rows="2" [placeholder]="'Brief summary of protocol goals...' | t"
                      class="block w-full px-3 py-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500 focus:border-primary-500 transition-shadow resize-none"></textarea>
          </div>

          <div class="flex items-center gap-2 p-3 bg-blue-50 dark:bg-blue-900/20 border border-blue-200 dark:border-blue-800 rounded-xl">
            <input type="checkbox" id="isDeworming" formControlName="isDeworming"
                   class="w-4 h-4 text-primary-600 bg-white border-gray-300 rounded focus:ring-primary-500 dark:focus:ring-primary-600 dark:ring-offset-gray-800 dark:bg-gray-700 dark:border-gray-600">
            <label for="isDeworming" class="text-sm font-medium text-blue-900 dark:text-blue-300 cursor-pointer">
              {{ 'This is a Deworming Protocol' | t }}
            </label>
          </div>

          <label class="flex items-start gap-2 p-3 bg-primary-50/60 dark:bg-primary-500/5 border border-primary-200 dark:border-primary-800/60 rounded-xl cursor-pointer">
            <input type="checkbox" formControlName="autoStartForPurchased"
                   class="mt-0.5 w-4 h-4 text-primary-600 bg-white border-gray-300 rounded focus:ring-primary-500">
            <span>
              <span class="block text-sm font-medium text-gray-900 dark:text-white">{{ 'Start automatically for new purchased animals' | t }}</span>
              <span class="block text-xs text-gray-500 dark:text-gray-400">{{ 'Every animal registered as Purchased gets these tasks, counted from its acquisition date.' | t }}</span>
            </span>
          </label>

          <!-- Protocol Steps Section -->
          <div class="pt-2 border-t border-gray-100 dark:border-gray-800">
            <div class="flex items-center justify-between mb-3">
              <h3 class="text-sm font-bold text-gray-900 dark:text-white uppercase tracking-wider m-0">{{ 'Protocol Steps' | t }}</h3>
              <button type="button" (click)="addStep()"
                      class="text-xs font-semibold text-primary-600 hover:text-primary-700 dark:text-primary-400 flex items-center gap-1">
                <mat-icon class="!text-[16px] !w-[16px] !h-[16px]">add</mat-icon>
                {{ 'Add Step' | t }}
              </button>
            </div>

            <div formArrayName="steps" class="space-y-3">
              <div *ngFor="let step of steps.controls; let i = index" [formGroupName]="i"
                   class="p-4 bg-gray-50 dark:bg-gray-800/40 border border-gray-200 dark:border-gray-700/60 rounded-xl relative">
                
                <button *ngIf="steps.length > 1" type="button" (click)="removeStep(i)"
                        class="absolute top-2 right-2 p-1 text-gray-400 hover:text-red-500 rounded-full transition-colors" [attr.aria-label]="'Remove step' | t">
                  <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">delete_outline</mat-icon>
                </button>

                <div class="flex flex-wrap items-center gap-2 mb-3 pr-8">
                  <div class="inline-flex rounded-lg border border-gray-300 dark:border-gray-600 overflow-hidden" role="group" [attr.aria-label]="'Step type' | t">
                    <button type="button" (click)="setKind(i, 'Medicine')"
                      class="h-9 px-3 text-xs font-semibold"
                      [ngClass]="step.get('kind')?.value !== 'CareTask' ? 'bg-primary-600 text-white' : 'bg-white dark:bg-gray-800 text-gray-600 dark:text-gray-300'">
                      {{ 'Medicine / vaccine' | t }}
                    </button>
                    <button type="button" (click)="setKind(i, 'CareTask')"
                      class="h-9 px-3 text-xs font-semibold border-l border-gray-300 dark:border-gray-600"
                      [ngClass]="step.get('kind')?.value === 'CareTask' ? 'bg-primary-600 text-white' : 'bg-white dark:bg-gray-800 text-gray-600 dark:text-gray-300'">
                      {{ 'Care task' | t }}
                    </button>
                  </div>
                  <span *ngIf="step.get('repeatEveryDays')?.value" class="inline-flex items-center gap-0.5 px-2 py-0.5 rounded-full text-[11px] font-semibold bg-gray-100 text-gray-600 dark:bg-gray-700 dark:text-gray-300">
                    <mat-icon class="!text-[13px] !w-[13px] !h-[13px]">autorenew</mat-icon>
                    {{ 'repeats every {days} days' | t: { days: step.get('repeatEveryDays')?.value } }}
                  </span>
                </div>

                <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
                  <div class="space-y-1">
                    <label class="block text-[11px] font-semibold text-gray-500">{{ 'Step Name' | t }} <span class="text-red-500">*</span></label>
                    <input type="text" formControlName="stepName" [placeholder]="'e.g. Primary Dose' | t"
                           class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    <p *ngIf="step.get('stepName')?.touched && step.get('stepName')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
                    <p *ngIf="step.get('stepName')?.touched && step.get('stepName')?.hasError('maxlength')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be {max} characters or fewer.' | t: { max: 100 } }}</p>
                  </div>

                  <div class="space-y-1">
                    <label class="block text-[11px] font-semibold text-gray-500" [title]="'Counted from the start date you pick when you apply the protocol (or the purchase date for automatic start). 0 = that same day.' | t">{{ 'Day (after start)' | t }} <span class="text-red-500">*</span></label>
                    <input type="number" formControlName="targetAgeDays" min="0" placeholder="0"
                           class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    <p *ngIf="step.get('targetAgeDays')?.touched && step.get('targetAgeDays')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
                    <p *ngIf="step.get('targetAgeDays')?.touched && step.get('targetAgeDays')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0 } }}</p>
                  </div>

                  <div class="space-y-1">
                    <label class="block text-[11px] font-semibold text-gray-500" [title]="'After each dose is given (or skipped), the next one is due this many days later. Empty = once only.' | t">{{ 'Repeat every (days)' | t }}</label>
                    <input type="number" formControlName="repeatEveryDays" min="1" step="1" [placeholder]="'No repeat' | t"
                           class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    <p *ngIf="step.get('repeatEveryDays')?.touched && step.get('repeatEveryDays')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 1 } }}</p>
                  </div>
                </div>

                <div class="grid grid-cols-1 md:grid-cols-3 gap-3 mt-2">
                  <div class="space-y-1" *ngIf="step.get('kind')?.value !== 'CareTask'">
                    <label class="block text-[11px] font-semibold text-gray-500">{{ 'Stock item (medicine)' | t }}</label>
                    <select formControlName="inventoryItemId" (change)="onInventoryItemChange(i)"
                            class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      <option [ngValue]="null">{{ '-- Not Tracked / Custom --' | t }}</option>
                      <option *ngFor="let item of inventoryItems()" [ngValue]="item.id">
                        {{ item.name }} ({{ item.categoryName | t }})
                      </option>
                    </select>
                  </div>

                  <div class="space-y-1">
                    <label class="block text-[11px] font-semibold text-gray-500">{{ (step.get('kind')?.value === 'CareTask' ? 'Task' : (form.get('isDeworming')?.value ? 'Medicine Name' : 'Vaccine Name')) | t }} <span class="text-red-500">*</span></label>
                    <input type="text" formControlName="vaccineName" [placeholder]="(form.get('isDeworming')?.value ? 'e.g. Ivermectin' : 'e.g. Anthrax Vaccine') | t"
                           class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    <p *ngIf="step.get('vaccineName')?.touched && step.get('vaccineName')?.hasError('required')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'This field is required.' | t }}</p>
                    <p *ngIf="step.get('vaccineName')?.touched && step.get('vaccineName')?.hasError('maxlength')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be {max} characters or fewer.' | t: { max: 100 } }}</p>
                  </div>

                  <div class="space-y-1">
                    <label class="block text-[11px] font-semibold text-gray-500">{{ 'Dosage Instructions' | t }}</label>
                    <input type="text" formControlName="dosageInstruction" [placeholder]="'e.g. by mouth, empty stomach' | t"
                           class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                  </div>
                </div>

                <!-- ── Dose: one clear choice ─────────────────────────────────────────── -->
                <div *ngIf="step.get('kind')?.value !== 'CareTask'" class="mt-3 p-3 rounded-lg border border-gray-200 dark:border-gray-700 bg-white/60 dark:bg-gray-900/20 space-y-3">
                  <div class="flex flex-wrap items-center justify-between gap-2">
                    <p class="text-[11px] font-bold uppercase tracking-wider text-gray-500 m-0">{{ 'Dose' | t }}</p>
                    <div class="flex flex-wrap gap-1" role="radiogroup" [attr.aria-label]="'Dose' | t">
                      <button *ngFor="let m of doseMethods" type="button" role="radio" [attr.aria-checked]="step.get('doseMethod')?.value === m.value"
                        (click)="setDoseMethod(i, m.value)" [disabled]="m.value === 'FromMedicine' && !medicineHasPlan(i)"
                        [matTooltip]="(m.value === 'FromMedicine' && !medicineHasPlan(i) ? 'Link a stock item that has a dose plan from its leaflet' : '') | t"
                        class="h-8 px-2.5 rounded-lg text-xs font-semibold border transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                        [ngClass]="step.get('doseMethod')?.value === m.value ? 'bg-primary-600 border-primary-600 text-white' : 'bg-white dark:bg-gray-800 border-gray-300 dark:border-gray-600 text-gray-700 dark:text-gray-200'">
                        {{ m.label | t }}
                      </button>
                    </div>
                  </div>

                  <!-- Fixed amount -->
                  <div *ngIf="step.get('doseMethod')?.value === 'Fixed'" class="grid grid-cols-2 md:grid-cols-4 gap-3 items-end">
                    <div class="space-y-1">
                      <label class="block text-[11px] font-semibold text-gray-500">{{ 'Dose for every animal' | t }}</label>
                      <input type="number" formControlName="dosageQuantity" step="0.25" min="0" [placeholder]="'e.g. 2' | t"
                             class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      <p *ngIf="step.get('dosageQuantity')?.touched && step.get('dosageQuantity')?.hasError('min')" class="text-xs text-red-600 dark:text-red-400 mt-1">{{ 'Must be at least {min}.' | t: { min: 0 } }}</p>
                    </div>
                    <ng-container *ngTemplateOutlet="unitPicker; context: { step: step, i: i }"></ng-container>
                  </div>

                  <!-- By weight: "X per Y kg" -->
                  <div *ngIf="step.get('doseMethod')?.value === 'Linear'">
                    <div class="grid grid-cols-2 md:grid-cols-6 gap-3 items-end">
                      <div class="space-y-1">
                        <label class="block text-[11px] font-semibold text-gray-500">{{ 'Dose' | t }}</label>
                        <input type="number" formControlName="doseAmount" min="0" step="0.25" placeholder="1" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      </div>
                      <div class="space-y-1">
                        <label class="block text-[11px] font-semibold text-gray-500">{{ 'per kg' | t }}</label>
                        <input type="number" formControlName="dosePerKg" min="0" step="1" placeholder="150" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      </div>
                      <div class="space-y-1">
                        <label class="block text-[11px] font-semibold text-gray-500">{{ 'Round up to' | t }}</label>
                        <select formControlName="doseRounding" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                          <option value="None">{{ 'No rounding' | t }}</option>
                          <option value="Half">{{ 'Nearest 0.5' | t }}</option>
                          <option value="Whole">{{ 'Whole unit' | t }}</option>
                        </select>
                      </div>
                      <div class="space-y-1">
                        <label class="block text-[11px] font-semibold text-gray-500">{{ 'Min' | t }}</label>
                        <input type="number" formControlName="doseMin" min="0" step="0.25" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      </div>
                      <div class="space-y-1">
                        <label class="block text-[11px] font-semibold text-gray-500">{{ 'Max' | t }}</label>
                        <input type="number" formControlName="doseMax" min="0" step="0.25" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                      </div>
                      <ng-container *ngTemplateOutlet="unitPicker; context: { step: step, i: i }"></ng-container>
                    </div>
                    <p *ngIf="doseExample(i) as ex" class="mt-2 mb-0 text-xs text-gray-600 dark:text-gray-300">{{ ex }}</p>
                  </div>

                  <!-- By weight table (the leaflet's rows) -->
                  <div *ngIf="step.get('doseMethod')?.value === 'WeightBands'" class="space-y-3">
                    <app-dose-band-editor [bands]="bandsOf(i)" [unit]="step.get('doseUnit')?.value || null"></app-dose-band-editor>
                    <div class="grid grid-cols-2 md:grid-cols-4 gap-3">
                      <ng-container *ngTemplateOutlet="unitPicker; context: { step: step, i: i }"></ng-container>
                    </div>
                  </div>

                  <!-- From the medicine's leaflet: read-only, with an override -->
                  <div *ngIf="step.get('doseMethod')?.value === 'FromMedicine'" class="p-3 rounded-lg bg-primary-50/60 dark:bg-primary-500/5 border border-primary-100 dark:border-primary-900/40 space-y-1.5">
                    <p class="text-xs font-semibold text-gray-800 dark:text-gray-100 m-0 flex items-center gap-1">
                      <mat-icon class="!text-[15px] !w-[15px] !h-[15px] text-primary-600">lock</mat-icon>
                      {{ 'From the medicine leaflet ({item})' | t: { item: itemOf(i)?.name || '' } }}
                    </p>
                    <p class="text-sm text-gray-700 dark:text-gray-200 m-0">{{ medicinePlanText(i) }}</p>
                    <p *ngIf="medicinePreview(i) as pv" class="text-xs text-gray-600 dark:text-gray-300 m-0">{{ pv }}</p>
                    <button type="button" (click)="overrideDose(i)"
                      class="text-xs font-semibold text-primary-700 dark:text-primary-300 inline-flex items-center gap-1 mt-1">
                      <mat-icon class="!text-[15px] !w-[15px] !h-[15px]">edit</mat-icon> {{ 'Override for this step' | t }}
                    </button>
                  </div>

                  <!-- What is taken from stock -->
                  <p class="text-xs m-0 flex items-start gap-1" [ngClass]="step.get('inventoryItemId')?.value ? 'text-gray-600 dark:text-gray-300' : 'text-gray-500 dark:text-gray-400'">
                    <mat-icon class="!text-[14px] !w-[14px] !h-[14px] mt-0.5 shrink-0">{{ step.get('inventoryItemId')?.value ? 'inventory_2' : 'link' }}</mat-icon>
                    <span>{{ stockNote(i) }}</span>
                  </p>
                </div>

                <!-- ── Withdrawal ───────────────────────────────────────────────────── -->
                <div *ngIf="step.get('kind')?.value !== 'CareTask'" class="mt-3 p-3 rounded-lg border border-dashed border-gray-300 dark:border-gray-600 space-y-2">
                  <div class="flex flex-wrap items-center justify-between gap-2">
                    <p class="text-[11px] font-bold uppercase tracking-wider text-gray-500 m-0">{{ 'Withdrawal' | t }}</p>
                    <label *ngIf="medicineHasWithdrawal(i)" class="inline-flex items-center gap-1.5 text-xs font-semibold text-gray-700 dark:text-gray-200 cursor-pointer">
                      <input type="checkbox" formControlName="withdrawalOverride" (change)="onWithdrawalOverride(i)"
                        class="w-4 h-4 text-primary-600 border-gray-300 rounded focus:ring-primary-500">
                      {{ 'Override for this step' | t }}
                    </label>
                  </div>
                  <p *ngIf="medicineHasWithdrawal(i) && !step.get('withdrawalOverride')?.value" class="text-sm text-gray-700 dark:text-gray-200 m-0 flex items-center gap-1">
                    <mat-icon class="!text-[15px] !w-[15px] !h-[15px] text-primary-600">lock</mat-icon>
                    {{ 'From the medicine: meat {meat} days · milk {milk} days' | t: { meat: itemOf(i)?.meatWithdrawalDays ?? 0, milk: itemOf(i)?.milkWithdrawalDays ?? 0 } }}
                  </p>
                  <div *ngIf="!medicineHasWithdrawal(i) || step.get('withdrawalOverride')?.value" class="grid grid-cols-2 md:grid-cols-4 gap-3">
                    <div class="space-y-1">
                      <label class="block text-[11px] font-semibold text-gray-500">{{ 'Meat withdrawal (days)' | t }}</label>
                      <input type="number" formControlName="meatWithdrawalDays" min="0" step="1" [placeholder]="'None' | t"
                        class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    </div>
                    <div class="space-y-1">
                      <label class="block text-[11px] font-semibold text-gray-500">{{ 'Milk withdrawal (days)' | t }}</label>
                      <input type="number" formControlName="milkWithdrawalDays" min="0" step="1" [placeholder]="'None' | t"
                        class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                    </div>
                  </div>
                  <p class="text-xs text-amber-800 dark:text-amber-300 m-0 flex items-start gap-1">
                    <mat-icon class="!text-[14px] !w-[14px] !h-[14px] mt-0.5 shrink-0">info</mat-icon>
                    {{ 'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t }}
                  </p>
                </div>
              </div>
            </div>
          </div>
        </div>

        <ng-template #unitPicker let-step="step" let-i="i">
          <ng-container [formGroup]="step">
            <div class="space-y-1" *ngIf="step.get('inventoryItemId')?.value && (itemUnits()[step.get('inventoryItemId')?.value] || []).length > 1">
              <label class="block text-[11px] font-semibold text-gray-500">{{ 'Counted in (stock unit)' | t }}</label>
              <select formControlName="doseUnitId" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
                <option [ngValue]="null">{{ itemOf(i)?.unitOfMeasure || ('Base unit of the item' | t) }}</option>
                <option *ngFor="let u of itemUnits()[step.get('inventoryItemId')?.value]" [ngValue]="u.id">{{ u.name }}</option>
              </select>
            </div>
            <div class="space-y-1" *ngIf="step.get('doseMethod')?.value !== 'Fixed' || !step.get('inventoryItemId')?.value">
              <label class="block text-[11px] font-semibold text-gray-500">{{ 'Unit' | t }}</label>
              <input type="text" formControlName="doseUnit" maxlength="30" [placeholder]="'e.g. bolus, ml' | t" class="block w-full px-2.5 py-1.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
            </div>
          </ng-container>
        </ng-template>

        <!-- Footer Actions -->
        <div class="px-6 py-4 border-t border-gray-100 dark:border-gray-800 bg-gray-50 dark:bg-gray-800/50 flex justify-end gap-3 shrink-0">
          <button type="button" mat-dialog-close [disabled]="isSubmitting()"
            class="px-4 py-2 text-sm font-semibold text-gray-700 dark:text-gray-300 bg-white dark:bg-gray-800 border border-gray-300 dark:border-gray-700 rounded-xl hover:bg-gray-50 transition-colors shadow-sm">
            {{ 'Cancel' | t }}
          </button>
          <button type="submit" [disabled]="form.invalid || steps.length === 0 || isSubmitting()"
                  class="px-4 py-2 text-sm font-semibold text-white bg-primary-600 rounded-xl hover:bg-primary-700 transition-colors shadow-sm shadow-primary-500/30 disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2">
            <mat-icon *ngIf="isSubmitting()" class="animate-spin !w-[18px] !h-[18px] !text-[18px]">autorenew</mat-icon>
            <span>{{ (isSubmitting() ? 'Saving...' : (isEditMode ? 'Update Protocol' : 'Create Protocol')) | t }}</span>
          </button>
        </div>
      </form>
    </div>
  `,
  styles: [`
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
  `]
})
export class CreateProtocolDialogComponent {
  private fb = inject(FormBuilder);
  private healthService = inject(HealthService);
  private inventoryService = inject(InventoryService);
  private dialogRef = inject(MatDialogRef<CreateProtocolDialogComponent>);
  private readonly notify = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  form: FormGroup;
  isSubmitting = signal(false);
  error = signal('');
  isEditMode = false;
  protocolId?: string;
  inventoryItems = signal<InventoryItem[]>([]);

  speciesOptions = Object.entries(SPECIES_LABELS).map(([k, v]) => ({ value: k, label: v }));

  constructor(@Optional() @Inject(MAT_DIALOG_DATA) public data: any) {
    // Edit only when an existing protocol (with an id) is passed. Other data — e.g. the Deworming
    // calendar's "Schedule Deworming" — only pre-fills a NEW protocol.
    this.isEditMode = !!data?.id;
    if (this.isEditMode) {
      this.protocolId = data.id;
    }
    
    this.loadInventoryItems();

    this.form = this.fb.group({
      title: [data?.title || '', [Validators.required, Validators.maxLength(200)]],
      targetSpecies: [data?.targetSpecies ?? null, Validators.required],
      description: [data?.description || ''],
      isDeworming: [{ value: data?.isDeworming || false, disabled: this.isEditMode || data?.lockIsDeworming }],
      autoStartForPurchased: [data?.autoStartForPurchased || false],
      steps: this.fb.array([])
    });
    
    if (data?.steps?.length > 0) {
      data.steps.forEach((step: any) => {
        this.steps.push(this.stepGroup(step));
        if (step.inventoryItemId) this.loadItemUnits(step.inventoryItemId);
      });
    } else {
      this.addStep();
    }
  }

  get steps() {
    return this.form.get('steps') as FormArray;
  }

  addStep() {
    this.steps.push(this.stepGroup());
  }

  readonly doseMethods: { value: DoseMethod; label: string }[] = [
    { value: 'Fixed', label: 'Fixed amount' },
    { value: 'Linear', label: 'By weight (per kg)' },
    { value: 'WeightBands', label: 'By weight table' },
    { value: 'FromMedicine', label: 'From medicine' },
  ];

  /** Each step's weight table (kept per step group; only checked when "By weight table" is chosen). */
  bandsOf(index: number): FormArray<FormGroup> {
    return (this.steps.at(index) as FormGroup).get('doseBands') as FormArray<FormGroup>;
  }

  /** One step's form: name, day, medicine or care task, stock link, repeat, dose and withdrawal. */
  private stepGroup(step?: any): FormGroup {
    const method: DoseMethod = step?.doseMethod
      ?? (step?.doseAmount && step?.dosePerKg ? 'Linear' : 'Fixed');
    const bands = doseBandsArray(this.fb, step?.doseBands as DoseBand[] | null | undefined);
    bands.clearValidators();
    const ownWithdrawal = step?.meatWithdrawalDays != null || step?.milkWithdrawalDays != null;
    return this.fb.group({
      stepName: [step?.stepName ?? '', [Validators.required, Validators.maxLength(100)]],
      targetAgeDays: [step?.targetAgeDays ?? null, [Validators.required, Validators.min(0)]],
      vaccineName: [step?.vaccineName ?? '', [Validators.required, Validators.maxLength(100)]],
      dosageInstruction: [step?.dosageInstruction || '', [Validators.maxLength(250)]],
      inventoryItemId: [step?.inventoryItemId || null],
      // The fixed dose: works with or without a linked item (no longer disabled until one is linked).
      dosageQuantity: [step?.dosageQuantity ?? null, [Validators.min(0)]],
      doseMethod: [method],
      doseBands: bands,
      withdrawalOverride: [ownWithdrawal],
      meatWithdrawalDays: [step?.meatWithdrawalDays ?? null, [Validators.min(0), Validators.max(3650)]],
      milkWithdrawalDays: [step?.milkWithdrawalDays ?? null, [Validators.min(0), Validators.max(3650)]],
      kind: [step?.kind || 'Medicine'],
      repeatEveryDays: [step?.repeatEveryDays ?? null, [Validators.min(1)]],
      doseAmount: [step?.doseAmount ?? null, [Validators.min(0)]],
      dosePerKg: [step?.dosePerKg ?? null, [Validators.min(0)]],
      doseUnit: [step?.doseUnit ?? '', [Validators.maxLength(30)]],
      doseRounding: [step?.doseRounding || 'None'],
      doseMin: [step?.doseMin ?? null, [Validators.min(0)]],
      doseMax: [step?.doseMax ?? null, [Validators.min(0)]],
      doseUnitId: [step?.doseUnitId ?? null],
      actionLink: [step?.actionLink ?? null],
    });
  }

  setKind(index: number, kind: 'Medicine' | 'CareTask') {
    const step = this.steps.at(index) as FormGroup;
    step.get('kind')?.setValue(kind);
    if (kind === 'CareTask') {
      step.patchValue({ inventoryItemId: null, dosageQuantity: null, doseAmount: null, dosePerKg: null, doseUnitId: null, doseMethod: 'Fixed' });
    }
  }

  setDoseMethod(index: number, method: DoseMethod) {
    const step = this.steps.at(index) as FormGroup;
    if (method === 'FromMedicine' && !this.medicineHasPlan(index)) return;
    step.get('doseMethod')?.setValue(method);
  }

  /** The stock item linked to a step (with its leaflet dose plan and withdrawal). */
  itemOf(index: number): InventoryItem | undefined {
    const id = (this.steps.at(index) as FormGroup).get('inventoryItemId')?.value;
    return id ? this.inventoryItems().find(i => i.id === id) : undefined;
  }

  medicineHasPlan(index: number): boolean {
    return hasDosePlan(this.itemOf(index));
  }

  medicineHasWithdrawal(index: number): boolean {
    return hasWithdrawal(this.itemOf(index));
  }

  private locale(): string {
    return this.i18n.isBangla ? 'bn-BD' : 'en-US';
  }

  /** "21–40 kg ¼ bolus · 41–75 kg ½ …" — the linked medicine's leaflet plan in words. */
  medicinePlanText(index: number): string {
    const item = this.itemOf(index);
    if (!item?.doseMethod) return '';
    const unit = item.doseUnitLabel ? this.i18n.t(item.doseUnitLabel) : this.i18n.t(item.unitOfMeasure);
    const amount = (n: number) => formatDoseAmount(n, this.locale());
    switch (item.doseMethod) {
      case 'Fixed': return this.i18n.t('{dose} {unit} for every animal', { dose: amount(item.doseFixedAmount ?? 0), unit });
      case 'Linear': return this.i18n.t('{dose} {unit} per {kg} kg', { dose: amount(item.doseAmount ?? 0), unit, kg: item.dosePerKg ?? 0 });
      case 'WeightBands': return (item.doseBands ?? [])
        .map(b => this.i18n.t('{from}–{to} kg: {dose} {unit}', { from: b.fromKg, to: b.toKg, dose: amount(b.amount), unit }))
        .join(' · ');
      default: return '';
    }
  }

  /** "An animal of 200 kg gets 2 bolus" for the linked medicine's plan. */
  medicinePreview(index: number): string | null {
    const item = this.itemOf(index);
    if (!item?.doseMethod || item.doseMethod === 'Fixed') return null;
    const kg = 200;
    const dose = medicineDose(item, kg);
    if (dose === null) return null;
    const unit = item.doseUnitLabel ? this.i18n.t(item.doseUnitLabel) : this.i18n.t(item.unitOfMeasure);
    return this.i18n.t('an animal of {kg} kg gets {dose} {unit}', { kg, dose: formatDoseAmount(dose, this.locale()), unit });
  }

  /** Copies the medicine's plan into the step so it can be changed for this step only. */
  overrideDose(index: number) {
    const step = this.steps.at(index) as FormGroup;
    const item = this.itemOf(index);
    if (!item?.doseMethod) { step.get('doseMethod')?.setValue('Fixed'); return; }
    step.patchValue({ doseUnitId: null, doseUnit: item.doseUnitLabel ?? '' });
    if (item.doseMethod === 'WeightBands') {
      const array = this.bandsOf(index);
      array.clear();
      for (const b of item.doseBands ?? []) array.push(this.fb.group({ fromKg: [b.fromKg], toKg: [b.toKg], amount: [b.amount] }));
      step.get('doseMethod')?.setValue('WeightBands');
    } else if (item.doseMethod === 'Linear') {
      step.patchValue({ doseAmount: item.doseAmount, dosePerKg: item.dosePerKg, doseRounding: item.doseRounding ?? 'None',
        doseMin: item.doseMin ?? null, doseMax: item.doseMax ?? null, doseMethod: 'Linear' });
    } else {
      step.patchValue({ dosageQuantity: item.doseFixedAmount ?? null, doseMethod: 'Fixed' });
    }
  }

  onWithdrawalOverride(index: number) {
    const step = this.steps.at(index) as FormGroup;
    const item = this.itemOf(index);
    if (step.get('withdrawalOverride')?.value) {
      step.patchValue({ meatWithdrawalDays: item?.meatWithdrawalDays ?? null, milkWithdrawalDays: item?.milkWithdrawalDays ?? null });
    } else {
      step.patchValue({ meatWithdrawalDays: null, milkWithdrawalDays: null });
    }
  }

  /** What giving the dose takes from stock, in plain words. */
  stockNote(index: number): string {
    const step = (this.steps.at(index) as FormGroup).getRawValue();
    const item = this.itemOf(index);
    if (!item) return this.i18n.t('Not linked to stock: nothing is taken from stock. Link the stock item to deduct each dose given.');
    let unit = item.unitOfMeasure;
    if (step.doseMethod !== 'FromMedicine' && step.doseUnitId) {
      unit = (this.itemUnits()[item.id] ?? []).find(u => u.id === step.doseUnitId)?.name ?? unit;
    }
    return this.i18n.t('Each dose given is taken from {item} stock, counted in {unit}. You can change the dose when you mark it given.', {
      item: item.name, unit: this.i18n.t(unit),
    });
  }

  /** "Example: a 290 kg animal gets 2 tablet" for the weight-based dose being entered. */
  doseExample(index: number): string | null {
    const v = (this.steps.at(index) as FormGroup).getRawValue();
    const amount = Number(v.doseAmount), perKg = Number(v.dosePerKg);
    if (!(amount > 0) || !(perKg > 0)) return null;
    const weight = 290;
    let dose = weight / perKg * amount;
    if (v.doseRounding === 'Whole') dose = Math.ceil(dose);
    else if (v.doseRounding === 'Half') dose = Math.ceil(dose * 2) / 2;
    else dose = Math.round(dose * 100) / 100;
    if (v.doseMin != null && v.doseMin !== '' && dose < Number(v.doseMin)) dose = Number(v.doseMin);
    if (v.doseMax != null && v.doseMax !== '' && dose > Number(v.doseMax)) dose = Number(v.doseMax);
    return this.i18n.t('Example: a {kg} kg animal gets {dose} {unit}', { kg: weight, dose: formatDoseAmount(dose, this.locale()), unit: v.doseUnit ? this.i18n.t(v.doseUnit) : '' });
  }

  /** Stock units per linked item (for a dose counted in a pack or other unit of the item). */
  readonly itemUnits = signal<Record<string, UnitConversion[]>>({});

  private loadItemUnits(itemId: string) {
    if (this.itemUnits()[itemId]) return;
    this.inventoryService.getItemUnits(itemId).subscribe({
      next: res => this.itemUnits.update(m => ({ ...m, [itemId]: res.units ?? [] })),
      error: () => this.itemUnits.update(m => ({ ...m, [itemId]: [] })),
    });
  }

  onInventoryItemChange(index: number) {
    const stepForm = this.steps.at(index) as FormGroup;
    const itemId = stepForm.get('inventoryItemId')?.value;
    const method = stepForm.get('doseMethod')?.value as DoseMethod;

    stepForm.get('doseUnitId')?.setValue(null);
    const item = itemId ? this.inventoryItems().find(i => i.id === itemId) : undefined;
    if (itemId) {
      this.loadItemUnits(itemId);
      if (item && !stepForm.get('vaccineName')?.value) {
        stepForm.get('vaccineName')?.setValue(item.name);
      }
    }

    // A medicine with a leaflet plan doses from it by default (unless a dose was already set here);
    // without one, "From medicine" falls back to a fixed amount.
    const untouched = method === 'Fixed' && !stepForm.get('dosageQuantity')?.value;
    if (hasDosePlan(item) && (untouched || method === 'FromMedicine')) {
      stepForm.get('doseMethod')?.setValue('FromMedicine');
    } else if (!hasDosePlan(item) && method === 'FromMedicine') {
      stepForm.get('doseMethod')?.setValue('Fixed');
    }

    // The medicine's withdrawal applies unless this step overrides it.
    if (hasWithdrawal(item) && !stepForm.get('withdrawalOverride')?.value) {
      stepForm.patchValue({ meatWithdrawalDays: null, milkWithdrawalDays: null });
    }
  }

  removeStep(index: number) {
    this.steps.removeAt(index);
  }

  onSubmit() {
    if (this.form.invalid || this.steps.length === 0) {
      this.form.markAllAsTouched();
      this.notify.error(this.i18n.t('Please fill in all protocol fields and add at least one step.'));
      return;
    }
    // A step dosed by a weight table needs valid rows (no overlap, from ≤ to).
    for (let i = 0; i < this.steps.length; i++) {
      const g = this.steps.at(i) as FormGroup;
      if (g.get('kind')?.value === 'CareTask' || g.get('doseMethod')?.value !== 'WeightBands') continue;
      const problem = bandsProblem(this.bandsOf(i).getRawValue());
      if (problem) {
        const message = `${g.get('stepName')?.value || this.i18n.t('Step')}: ${this.i18n.t(problem.key, problem.params)}`;
        this.error.set(message);
        this.notify.error(message);
        return;
      }
    }

    this.isSubmitting.set(true);
    this.error.set('');

    const val = this.form.value;
    
    const request = {
      id: this.protocolId,
      title: val.title,
      targetSpecies: val.targetSpecies,
      description: val.description,
      isDeworming: this.form.get('isDeworming')?.value || false,
      autoStartForPurchased: !!val.autoStartForPurchased,
      steps: this.steps.controls.map((c, i) => {
        const { doseBands: _bands, withdrawalOverride, ...s } = (c as FormGroup).getRawValue();
        const num = (x: any) => x === null || x === undefined || x === '' ? null : Number(x);
        const care = s.kind === 'CareTask';
        const method: DoseMethod = care ? 'Fixed' : s.doseMethod;
        const linear = method === 'Linear';
        const item = this.itemOf(i);
        // Withdrawal: the step's own days when overriding (or when the medicine has none), else the medicine's.
        const ownWithdrawal = !care && (withdrawalOverride || !hasWithdrawal(item));
        return {
          ...s,
          doseMethod: method,
          inventoryItemId: care ? null : s.inventoryItemId,
          dosageQuantity: method === 'Fixed' && !care ? num(s.dosageQuantity) : null,
          repeatEveryDays: num(s.repeatEveryDays),
          doseAmount: linear ? num(s.doseAmount) : null,
          dosePerKg: linear ? num(s.dosePerKg) : null,
          doseMin: linear ? num(s.doseMin) : null,
          doseMax: linear ? num(s.doseMax) : null,
          doseRounding: linear ? s.doseRounding : 'None',
          doseUnit: !care && method !== 'FromMedicine' ? (s.doseUnit || null) : null,
          doseUnitId: !care && s.inventoryItemId && method !== 'FromMedicine' ? s.doseUnitId : null,
          doseBands: method === 'WeightBands' ? doseBandsValue(this.bandsOf(i)) : null,
          meatWithdrawalDays: ownWithdrawal ? num(s.meatWithdrawalDays) : null,
          milkWithdrawalDays: ownWithdrawal ? num(s.milkWithdrawalDays) : null,
        };
      })
    };

    if (this.isEditMode) {
      this.healthService.updateVaccinationProtocol(this.protocolId!, request).subscribe({
        next: () => {
          this.isSubmitting.set(false);
          this.notify.success(this.i18n.t('Protocol updated successfully!'));
          this.dialogRef.close(true);
        },
        error: (err) => {
          const parsedMsg = parseApiError(err, 'Failed to update protocol.');
          this.error.set(parsedMsg);
          this.notify.error(parsedMsg);
          this.isSubmitting.set(false);
        }
      });
    } else {
      this.healthService.createVaccinationProtocol(request).subscribe({
        next: (created) => {
          this.isSubmitting.set(false);
          this.notify.success(this.i18n.t('Protocol created successfully!'));
          // The new protocol's id and title, so the caller can go straight on to "Apply to animals".
          this.dialogRef.close({ id: created?.id, title: request.title });
        },
        error: (err) => {
          const parsedMsg = parseApiError(err, 'Failed to create protocol.');
          this.error.set(parsedMsg);
          this.notify.error(parsedMsg);
          this.isSubmitting.set(false);
        }
      });
    }
  }

  private loadInventoryItems() {
    // Load both Medicine and Vaccine for flexibility
    this.inventoryService.getItems({ pageSize: 500 }).subscribe({
      next: (res) => {
        const relevant = res.items.filter(i => 
          i.category === InventoryCategory.Medicine || 
          i.category === InventoryCategory.Vaccine
        );
        this.inventoryItems.set(relevant);
      },
      error: (err) => console.error('Failed to load inventory items', err)
    });
  }
}
