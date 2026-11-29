import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { AnimalWithdrawalDto } from '../../models/withdrawal.models';

/**
 * The prominent warning on the sale and slaughter dialogs while the animal's meat is not safe yet,
 * with the explicit "sell anyway" confirmation. Not a hard block: it is the owner's responsibility,
 * and the server checks the same confirmation.
 */
@Component({
  selector: 'app-meat-withdrawal-warning',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, FormsModule, MatIconModule, TranslatePipe],
  template: `
    @if (withdrawal(); as w) {
      <div class="p-4 rounded-xl border-2 border-rose-300 dark:border-rose-700 bg-rose-50 dark:bg-rose-950/30 text-rose-800 dark:text-rose-200 space-y-2" role="alert">
        <p class="m-0 flex items-start gap-2 font-bold text-sm">
          <mat-icon class="!text-[20px] !w-[20px] !h-[20px] shrink-0">warning</mat-icon>
          @if (w.meatUntilTreatmentEnds) {
            {{ 'Meat is not safe: {medicine} treatment is still running.' | t: { medicine: w.meatMedicine || '' } }}
          } @else {
            {{ 'Meat is not safe before {date} ({medicine} withdrawal).' | t: { date: (w.meatSafeFrom | date:'d MMM yyyy'), medicine: w.meatMedicine || '' } }}
          }
        </p>
        <p class="m-0 text-xs">{{ 'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t }}</p>
        @if (serverMessage()) { <p class="m-0 text-xs opacity-80">{{ serverMessage() }}</p> }
        <label class="flex items-start gap-2 text-sm font-semibold cursor-pointer pt-1">
          <input type="checkbox" class="mt-0.5 w-4 h-4 accent-rose-600" [ngModel]="confirmed()" (ngModelChange)="confirmed.set($event)">
          <span>{{ (action() === 'slaughter' ? 'I understand; slaughter anyway' : 'I understand; sell anyway (e.g. sold live to another farm)') | t }}</span>
        </label>
      </div>
    }
  `,
})
export class MeatWithdrawalWarningComponent {
  readonly withdrawal = input<AnimalWithdrawalDto | null | undefined>(null);
  readonly action = input<'sale' | 'slaughter'>('sale');
  readonly serverMessage = input<string | null>(null);
  readonly confirmed = model(false);
}
