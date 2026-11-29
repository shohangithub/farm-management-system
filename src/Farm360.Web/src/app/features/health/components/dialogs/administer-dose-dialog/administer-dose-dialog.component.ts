import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { HealthService } from '../../../services/health.service';
import { TranslatePipe } from '../../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../../core/i18n/i18n.service';
import { parseApiError } from '../../../../../core/utils/error-parser';
import { NotificationService } from '../../../../../shared/services/notification.service';
import { toLocalIsoDate } from '../../../../../shared/utils/local-date';
import { DoseStatus, formatDoseAmount } from '../../../utils/dose-plan';

/** The task being given, with its worked-out dose. */
export interface AdministerDoseData {
  eventId: string;
  animalId: string;
  animalTag: string;
  taskName: string;
  dose?: number | null;
  doseUnit?: string | null;
  doseWeightKg?: number | null;
  doseWeightEstimated?: boolean;
  doseStatus?: DoseStatus;
  doseTableMinKg?: number | null;
  doseTableMaxKg?: number | null;
  meatWithdrawalDays?: number;
  milkWithdrawalDays?: number;
  /** Linked to stock: the dose given is deducted. */
  fromStock?: boolean;
}

/**
 * Giving one dose: the worked-out dose (editable), the date, and what follows (stock taken, the
 * withdrawal that starts). A dose that could not be worked out (no weight, or outside the dose
 * table) must be entered by hand. When stock is short it offers to record anyway or stock in first.
 */
@Component({
  selector: 'app-administer-dose-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, FormsModule, RouterModule, MatDialogModule, MatIconModule, TranslatePipe],
  template: `
    <div class="bg-white dark:bg-gray-900 rounded-2xl overflow-hidden flex flex-col max-h-[90vh] w-full">
      <div class="px-5 py-4 border-b border-gray-100 dark:border-gray-800 flex items-center justify-between">
        <div class="min-w-0">
          <h2 class="text-base font-bold text-gray-900 dark:text-white m-0 break-words">{{ data.taskName }}</h2>
          <p class="text-xs text-gray-500 dark:text-gray-400 m-0">{{ data.animalTag }}</p>
        </div>
        <button type="button" mat-dialog-close class="p-1.5 rounded-full text-gray-400 hover:bg-gray-100 dark:hover:bg-gray-800" [attr.aria-label]="'Close' | t">
          <mat-icon class="!w-5 !h-5 !text-[20px]">close</mat-icon>
        </button>
      </div>

      <div class="p-5 space-y-4 overflow-y-auto">
        <!-- The worked-out dose, or why it could not be worked out -->
        @if (needsManual()) {
          <div class="p-3 rounded-xl bg-amber-50 dark:bg-amber-500/10 border border-amber-200 dark:border-amber-800 text-sm text-amber-900 dark:text-amber-200 space-y-2">
            <p class="m-0 flex items-start gap-1.5">
              <mat-icon class="!text-[18px] !w-[18px] !h-[18px] shrink-0">scale</mat-icon>
              <span>{{ manualReason() }}</span>
            </p>
            <a [routerLink]="['/livestock', data.animalId]" (click)="dialogRef.close()" class="inline-flex items-center gap-1 text-xs font-semibold text-primary-700 dark:text-primary-300">
              <mat-icon class="!text-[15px] !w-[15px] !h-[15px]">monitor_weight</mat-icon> {{ 'Weigh the animal (scale or tape)' | t }}
            </a>
          </div>
        } @else if (computedText()) {
          <p class="m-0 text-sm text-gray-700 dark:text-gray-200">
            {{ 'Worked-out dose' | t }}: <strong>{{ computedText() }}</strong>
            @if (data.doseWeightEstimated) { <span class="text-[11px] font-semibold text-amber-700 dark:text-amber-300">({{ 'estimated weight' | t }})</span> }
          </p>
        }

        <div class="grid grid-cols-2 gap-3">
          <label class="block">
            <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Dose given' | t }}@if (data.doseUnit) { ({{ data.doseUnit | t }}) }</span>
            <input type="number" min="0" step="0.25" [ngModel]="dose()" (ngModelChange)="dose.set($event)"
              class="block w-full h-11 px-3 border rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500"
              [ngClass]="needsManual() && !(dose()! > 0) ? 'border-amber-400' : 'border-gray-300 dark:border-gray-600'">
          </label>
          <label class="block">
            <span class="block text-[11px] font-semibold text-gray-500 mb-1">{{ 'Date given' | t }}</span>
            <input type="date" [max]="today" [ngModel]="date()" (ngModelChange)="date.set($event)"
              class="block w-full h-11 px-3 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white">
          </label>
        </div>

        @if (data.fromStock) {
          <p class="m-0 text-xs text-gray-500 dark:text-gray-400 flex items-center gap-1">
            <mat-icon class="!text-[14px] !w-[14px] !h-[14px]">inventory_2</mat-icon> {{ 'The dose given is taken from stock.' | t }}
          </p>
        }

        @if (withdrawalText(); as w) {
          <div class="p-3 rounded-xl bg-rose-50 dark:bg-rose-500/10 border border-rose-200 dark:border-rose-800 text-xs text-rose-800 dark:text-rose-200 space-y-1">
            <p class="m-0 font-semibold">{{ w }}</p>
            <p class="m-0">{{ 'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t }}</p>
          </div>
        }

        @if (stockMessage()) {
          <div class="p-3 rounded-xl bg-amber-50 dark:bg-amber-500/10 border border-amber-300 dark:border-amber-700 text-sm text-amber-900 dark:text-amber-100 space-y-2" role="alert">
            <p class="m-0">{{ stockMessage() }}</p>
            <div class="flex flex-wrap gap-2">
              <button type="button" (click)="submit(true)" [disabled]="saving()" class="h-10 px-3 rounded-lg bg-amber-600 hover:bg-amber-700 text-white text-xs font-semibold">{{ 'Record anyway' | t }}</button>
              <a routerLink="/inventory" (click)="dialogRef.close()" class="h-10 px-3 inline-flex items-center rounded-lg border border-amber-300 dark:border-amber-700 text-xs font-semibold">{{ 'Stock in first' | t }}</a>
            </div>
          </div>
        }
      </div>

      <div class="px-5 py-3 border-t border-gray-100 dark:border-gray-800 bg-gray-50 dark:bg-gray-800/50 flex justify-end gap-2">
        <button type="button" mat-dialog-close class="h-11 px-4 rounded-xl border border-gray-300 dark:border-gray-700 text-sm font-semibold text-gray-700 dark:text-gray-200">{{ 'Cancel' | t }}</button>
        <button type="button" (click)="submit(false)" [disabled]="saving() || !canSubmit()"
          class="h-11 px-5 rounded-xl bg-primary-600 hover:bg-primary-700 text-white text-sm font-semibold inline-flex items-center gap-1 disabled:opacity-50">
          <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">check</mat-icon> {{ 'Mark as given' | t }}
        </button>
      </div>
    </div>
  `,
})
export class AdministerDoseDialogComponent {
  readonly dialogRef = inject(MatDialogRef<AdministerDoseDialogComponent>);
  readonly data = inject<AdministerDoseData>(MAT_DIALOG_DATA);
  private readonly health = inject(HealthService);
  private readonly i18n = inject(I18nService);
  private readonly notify = inject(NotificationService);

  readonly today = toLocalIsoDate();
  readonly dose = signal<number | null>(this.data.dose ?? null);
  readonly date = signal(this.today);
  readonly saving = signal(false);
  readonly stockMessage = signal<string | null>(null);

  readonly needsManual = computed(() => this.data.doseStatus === 'NoWeight' || this.data.doseStatus === 'OutOfRange');
  readonly canSubmit = computed(() => !!this.date() && this.date() <= this.today && (!this.needsManual() || (this.dose() ?? 0) > 0));

  readonly computedText = computed(() => doseLabel(this.i18n, this.data.dose, this.data.doseUnit, this.data.doseWeightKg));

  readonly manualReason = computed(() => manualDoseReason(this.i18n, this.data));

  readonly withdrawalText = computed(() => {
    const meat = this.data.meatWithdrawalDays ?? 0, milk = this.data.milkWithdrawalDays ?? 0;
    if (!meat && !milk) return null;
    const given = this.date() ? new Date(this.date() + 'T00:00:00') : new Date();
    const fmt = (days: number) => {
      const d = new Date(given);
      d.setDate(d.getDate() + days);
      return new Intl.DateTimeFormat(this.i18n.isBangla ? 'bn-BD' : 'en-GB', { day: 'numeric', month: 'short', year: 'numeric' }).format(d);
    };
    const parts: string[] = [];
    if (meat) parts.push(this.i18n.t('safe for meat from {date}', { date: fmt(meat) }));
    if (milk) parts.push(this.i18n.t('safe for milk from {date}', { date: fmt(milk) }));
    return this.i18n.t('This starts a withdrawal: {parts}', { parts: parts.join(' · ') });
  });

  submit(allowWithoutStock: boolean): void {
    if (!this.canSubmit() || this.saving()) return;
    const given = this.dose();
    // Send a dose only when it differs from the worked-out one (or there was none).
    const changed = given != null && given > 0 && (this.needsManual() || given !== this.data.dose);
    this.saving.set(true);
    this.health.completeHealthTasks([this.data.eventId], this.date(), undefined,
      changed ? [{ eventId: this.data.eventId, dose: Number(given) }] : undefined, allowWithoutStock).subscribe({
      next: () => {
        this.saving.set(false);
        this.notify.success(this.i18n.t('Task recorded.'));
        this.dialogRef.close(true);
      },
      error: err => {
        this.saving.set(false);
        if (err?.error?.code === 'stock-short') {
          this.stockMessage.set(err.error.detail ?? parseApiError(err));
          return;
        }
        this.notify.error(parseApiError(err, 'Could not record the task.'));
      },
    });
  }
}

/** "2 টি (ওজন ২০০ কেজি)" — a dose with the weight it was worked out from. */
export function doseLabel(i18n: I18nService, dose: number | null | undefined, unit: string | null | undefined, weightKg?: number | null): string | null {
  if (dose == null) return null;
  const locale = i18n.isBangla ? 'bn-BD' : 'en-US';
  const amount = formatDoseAmount(dose, locale);
  const u = unit ? i18n.t(unit) : '';
  return weightKg
    ? i18n.t('{dose} {unit} (weight {kg} kg)', { dose: amount, unit: u, kg: new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(weightKg) })
    : `${amount} ${u}`.trim();
}

/** Why a dose must be entered by hand: no weight, or outside the dose table. */
export function manualDoseReason(i18n: I18nService, t: { doseStatus?: DoseStatus; doseWeightKg?: number | null; doseTableMinKg?: number | null; doseTableMaxKg?: number | null }): string {
  return t.doseStatus === 'OutOfRange'
    ? i18n.t('{kg} kg is outside the dose table ({min}–{max} kg): set the dose by hand, or weigh the animal again.', {
      kg: t.doseWeightKg ?? 0, min: t.doseTableMinKg ?? 0, max: t.doseTableMaxKg ?? 0,
    })
    : i18n.t('No weight yet: weigh the animal (scale or tape), or set the dose by hand.');
}
