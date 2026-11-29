import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { AbstractControl, FormArray, FormBuilder, FormGroup, ReactiveFormsModule, ValidationErrors, ValidatorFn } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../core/i18n/i18n.service';
import { DoseBand, bandsProblem, cleanBands, findBand, formatDoseAmount } from '../../utils/dose-plan';

/** A form array of dose-table rows ({ fromKg, toKg, amount }) with the overlap / from ≤ to check. */
export function doseBandsArray(fb: FormBuilder, bands?: DoseBand[] | null): FormArray<FormGroup> {
  const rows: Array<Partial<DoseBand> | null> = bands?.length ? bands : [null];
  return fb.array(rows.map(b => doseBandRow(fb, b)), { validators: [doseBandsValidator] });
}

export function doseBandRow(fb: FormBuilder, b?: Partial<DoseBand> | null): FormGroup {
  return fb.group({ fromKg: [b?.fromKg ?? null], toKg: [b?.toKg ?? null], amount: [b?.amount ?? null] });
}

/** Fails with { doseBands: problem } when the rows overlap, are out of order or miss a dose. */
export const doseBandsValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const problem = bandsProblem((control as FormArray).getRawValue());
  return problem ? { doseBands: problem } : null;
};

/** The rows to send to the server (blank rows dropped, sorted). */
export function doseBandsValue(array: FormArray): DoseBand[] {
  return cleanBands(array.getRawValue());
}

/**
 * The leaflet's dose table: weight from–to and the dose (¼, ½, 1…), add / remove rows, the same
 * overlap check as the server, and a live preview ("an animal of 200 kg gets 2 bolus").
 * Used on the medicine's stock item and on a protocol step.
 */
@Component({
  selector: 'app-dose-band-editor',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, ReactiveFormsModule, MatIconModule, TranslatePipe],
  template: `
    <div class="space-y-2">
      <div class="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_minmax(0,1.7fr)_auto] gap-2 text-[11px] font-semibold text-gray-500 dark:text-gray-400 px-0.5">
        <span>{{ 'From (kg)' | t }}</span>
        <span>{{ 'To (kg)' | t }}</span>
        <span>{{ 'Dose' | t }}@if (unit()) { ({{ unit()! | t }}) }</span>
        <span class="w-9"></span>
      </div>

      @for (row of bands().controls; track row; let i = $index) {
        <div [formGroup]="row" class="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_minmax(0,1.7fr)_auto] gap-2 items-center">
          <input type="number" formControlName="fromKg" min="0" step="1" [attr.aria-label]="'From (kg)' | t"
            class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
          <input type="number" formControlName="toKg" min="0" step="1" [attr.aria-label]="'To (kg)' | t"
            class="block w-full h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
          <div class="flex items-center gap-1">
            <input type="number" formControlName="amount" min="0" step="0.25" [attr.aria-label]="'Dose' | t"
              class="block w-full min-w-[4.5rem] h-10 px-2.5 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white focus:ring-2 focus:ring-primary-500">
            @for (f of quickAmounts; track f.value) {
              <button type="button" (click)="setAmount(i, f.value)" [attr.aria-label]="f.label"
                class="hidden sm:inline-flex h-10 w-8 shrink-0 items-center justify-center rounded-lg border border-gray-200 dark:border-gray-700 text-sm text-gray-600 dark:text-gray-300 hover:bg-primary-50 dark:hover:bg-primary-500/10">{{ f.label }}</button>
            }
          </div>
          <button type="button" (click)="remove(i)" [disabled]="bands().length === 1" [attr.aria-label]="'Remove row' | t"
            class="w-9 h-10 inline-flex items-center justify-center rounded-lg text-gray-400 hover:text-red-500 disabled:opacity-30">
            <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">delete_outline</mat-icon>
          </button>
        </div>
      }

      <button type="button" (click)="add()"
        class="text-xs font-semibold text-primary-600 hover:text-primary-700 dark:text-primary-400 inline-flex items-center gap-1">
        <mat-icon class="!text-[16px] !w-[16px] !h-[16px]">add</mat-icon> {{ 'Add row' | t }}
      </button>

      @if (problem(); as p) {
        <p class="text-xs text-red-600 dark:text-red-400 m-0 flex items-center gap-1">
          <mat-icon class="!text-[14px] !w-[14px] !h-[14px]">error</mat-icon> {{ p.key | t: p.params }}
        </p>
      } @else {
        <!-- Live preview -->
        <div class="flex flex-wrap items-center gap-2 p-2.5 rounded-lg bg-primary-50/60 dark:bg-primary-500/5 border border-primary-100 dark:border-primary-900/40">
          <label class="text-xs text-gray-600 dark:text-gray-300" [for]="previewId">{{ 'Try a weight' | t }}</label>
          <input [id]="previewId" type="number" min="1" step="1" [value]="previewKg()" (input)="previewKg.set(+$any($event.target).value)"
            class="w-20 h-8 px-2 border border-gray-300 dark:border-gray-600 rounded-lg text-sm bg-white dark:bg-gray-800 text-gray-900 dark:text-white">
          <span class="text-xs text-gray-500">{{ 'kg' | t }}</span>
          <span class="text-sm font-semibold" [ngClass]="previewDose() !== null ? 'text-gray-900 dark:text-white' : 'text-amber-700 dark:text-amber-300'">
            → {{ previewText() }}
          </span>
        </div>
      }
    </div>
  `,
})
export class DoseBandEditorComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nService);
  private readonly destroyRef = inject(DestroyRef);

  /** The rows (build with doseBandsArray). */
  readonly bands = input.required<FormArray<FormGroup>>();
  /** What one dose is called ("bolus", "টি"). */
  readonly unit = input<string | null>(null);

  readonly previewId = `dose-preview-${Math.random().toString(36).slice(2, 8)}`;
  readonly previewKg = signal(200);
  private readonly rows = signal<DoseBand[]>([]);
  private readonly problemState = signal<ReturnType<typeof bandsProblem>>(null);

  readonly quickAmounts = [
    { value: 0.25, label: '¼' },
    { value: 0.5, label: '½' },
  ];

  readonly problem = computed(() => this.problemState());
  readonly previewDose = computed(() => findBand(this.rows(), this.previewKg())?.amount ?? null);
  readonly previewText = computed(() => {
    const kg = this.previewKg();
    const dose = this.previewDose();
    const unit = this.unit() ? this.i18n.t(this.unit()!) : '';
    if (dose === null) return this.i18n.t('{kg} kg is outside the table: set the dose by hand', { kg });
    return this.i18n.t('an animal of {kg} kg gets {dose} {unit}', {
      kg, dose: formatDoseAmount(dose, this.i18n.isBangla ? 'bn-BD' : 'en-US'), unit,
    });
  });

  ngOnInit(): void {
    const array = this.bands();
    const sync = () => {
      this.rows.set(cleanBands(array.getRawValue()));
      this.problemState.set(bandsProblem(array.getRawValue()));
    };
    sync();
    array.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(sync);
  }

  add(): void {
    const array = this.bands();
    const last = cleanBands(array.getRawValue()).at(-1);
    array.push(doseBandRow(this.fb, last ? { fromKg: Math.floor(last.toKg) + 1 } : null));
    array.markAsDirty();
  }

  remove(index: number): void {
    const array = this.bands();
    if (array.length <= 1) return;
    array.removeAt(index);
    array.markAsDirty();
  }

  setAmount(index: number, value: number): void {
    this.bands().at(index).get('amount')?.setValue(value);
  }
}
