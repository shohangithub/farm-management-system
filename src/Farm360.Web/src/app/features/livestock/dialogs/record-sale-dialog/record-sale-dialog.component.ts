import { Component, inject, ChangeDetectionStrategy, signal, computed } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef, MatDialogModule } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Subject, takeUntil, debounceTime, distinctUntilChanged, startWith, switchMap, of, catchError } from 'rxjs';
import { AnimalService } from '../../services/animal.service';
import { CreditTermsFieldsComponent, buildCreditTermsGroup, toCreditTerms } from '../../../finance/components/credit-terms-fields/credit-terms-fields.component';
import { PaidFromComponent, buildPaidFromGroup } from '../../../finance/components/paid-from/paid-from.component';

import { toLocalIsoDate } from '../../../../shared/utils/local-date';
import { I18nService } from '../../../../core/i18n/i18n.service';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { MeatWithdrawalWarningComponent } from '../../components/meat-withdrawal-warning/meat-withdrawal-warning.component';
import { AnimalWithdrawalDto, meatWithheldOn } from '../../models/withdrawal.models';
export interface RecordSaleDialogData {
  animalId: string;
  animalTag: string;
  latestWeightKg?: number | null;
}

@Component({
  selector: 'app-record-sale-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, ReactiveFormsModule, MatDialogModule, MatButtonModule, MatIconModule, CreditTermsFieldsComponent, PaidFromComponent, TranslatePipe, MeatWithdrawalWarningComponent],
  templateUrl: './record-sale-dialog.component.html'
})
export class RecordSaleDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<RecordSaleDialogComponent>);
  public readonly data = inject<RecordSaleDialogData>(MAT_DIALOG_DATA);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nService);
  private readonly animalSvc = inject(AnimalService);
  private readonly destroy$ = new Subject<void>();

  readonly form = this.fb.group({
    price: [null as number | null, [Validators.required, Validators.min(0.01)]],
    date: [toLocalIsoDate(), Validators.required],
    buyer: ['', Validators.maxLength(100)],
    weight: [this.data.latestWeightKg || null, Validators.min(0)]
  });

  /** Paid in full now, or on credit (the buyer pays later). The buyer name is used if no customer is given. */
  readonly credit = buildCreditTermsGroup(this.fb, false);
  /** The money account the sale money (or the part received now) goes into. */
  readonly moneyTo = buildPaidFromGroup(this.fb);

  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  /** The animal's medicine withdrawal on the chosen sale date (re-read when the date changes). */
  readonly withdrawal = signal<AnimalWithdrawalDto | null>(null);
  private readonly saleDate = toSignal(this.form.controls.date.valueChanges.pipe(startWith(this.form.controls.date.value)), { initialValue: this.form.controls.date.value });
  /** The sale date is before the meat-safe date: the user must confirm explicitly. */
  readonly withdrawalApplies = computed(() => meatWithheldOn(this.withdrawal(), this.saleDate()));
  readonly confirmWithdrawal = signal(false);

  constructor() {
    this.form.controls.date.valueChanges.pipe(
      startWith(this.form.controls.date.value),
      debounceTime(150),
      distinctUntilChanged(),
      switchMap(date => this.animalSvc.getWithdrawal(this.data.animalId, date || null).pipe(catchError(() => of(null)))),
      takeUntil(this.destroy$),
    ).subscribe(w => this.withdrawal.set(w));
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  submit(): void {
    const allowDuringMeatWithdrawal = this.confirmWithdrawal();
    if (this.withdrawalApplies() && !allowDuringMeatWithdrawal) {
      this.error.set(this.i18n.t('Tick the confirmation to sell during the withdrawal period.'));
      return;
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.error.set(null);

    const v = this.form.getRawValue();
    const moneyAccountId: string | null = this.moneyTo.value.moneyAccountId ?? null;
    const terms = toCreditTerms(this.credit.getRawValue());
    const credit = terms ? { ...terms, moneyAccountId } : null;
    if (credit && !credit.partyName && !v.buyer) {
      this.submitting.set(false);
      this.error.set(this.i18n.t('Enter the buyer name for a sale on credit.'));
      return;
    }

    this.animalSvc.sell(this.data.animalId, {
      salePriceBdt: v.price!,
      saleDate: v.date!,
      buyerName: v.buyer || undefined,
      saleWeightKg: v.weight || undefined,
      credit,
      allowDuringMeatWithdrawal,
      moneyAccountId
    }).pipe(takeUntil(this.destroy$)).subscribe({
      next: () => this.dialogRef.close(true),
      error: (err) => {
        this.submitting.set(false);
        if (err.error?.errors) {
            this.error.set(Object.values(err.error.errors).flat().join('\n'));
        } else {
            const message: string = err.error?.detail || err.error?.title || this.i18n.t('Recording sale failed.');
            this.error.set(message);
            // The server found a meat withdrawal the dialog had not shown yet: show it and ask.
            if (err.error?.code === 'meat-withdrawal') {
              this.confirmWithdrawal.set(false);
              this.animalSvc.getWithdrawal(this.data.animalId, this.form.controls.date.value || null)
                .pipe(takeUntil(this.destroy$)).subscribe({ next: w => this.withdrawal.set(w), error: () => {} });
            }
        }
      }
    });
  }
}
