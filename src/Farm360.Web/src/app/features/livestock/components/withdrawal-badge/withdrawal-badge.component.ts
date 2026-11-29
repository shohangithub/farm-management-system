import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { AnimalWithdrawalDto } from '../../models/withdrawal.models';

/**
 * "Safe for meat from …" / "Safe for milk from …" badges for an animal inside a medicine's
 * withdrawal period. Renders nothing when the animal is clear. `compact` = one small pill (lists).
 */
@Component({
  selector: 'app-withdrawal-badge',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, MatIconModule, MatTooltipModule, TranslatePipe],
  template: `
    @if (withdrawal(); as w) {
      @if (compact()) {
        @if (w.meatWithheld || w.milkWithheld) {
          <span class="inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded-full text-[10px] font-semibold bg-rose-50 text-rose-700 dark:bg-rose-500/10 dark:text-rose-300 whitespace-nowrap"
                [matTooltip]="'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t">
            <mat-icon class="!text-[12px] !w-[12px] !h-[12px]">medication</mat-icon>
            @if (w.meatUntilTreatmentEnds || w.milkUntilTreatmentEnds) {
              {{ 'Withdrawal: under treatment' | t }}
            } @else {
              {{ 'Meat/milk withdrawal until {date}' | t: { date: (latest(w) | date:'d MMM') } }}
            }
          </span>
        }
      } @else {
        <div class="flex flex-wrap items-center gap-2" [matTooltip]="'Withdrawal period: meat/milk must not be eaten or sold during this time.' | t">
          @if (w.meatWithheld) {
            <span class="inline-flex flex-wrap items-center gap-x-1 gap-y-0.5 max-w-full px-2.5 py-1 rounded-2xl text-xs font-semibold bg-rose-50 text-rose-700 border border-rose-200 dark:bg-rose-500/10 dark:text-rose-300 dark:border-rose-800">
              <mat-icon class="!text-[15px] !w-[15px] !h-[15px]">no_food</mat-icon>
              <span class="whitespace-nowrap">
                @if (w.meatUntilTreatmentEnds) {
                  {{ 'Meat not safe until the treatment ends' | t }}
                } @else {
                  {{ 'Safe for meat from {date}' | t: { date: (w.meatSafeFrom | date:'d MMM yyyy') } }}
                }
              </span>
              @if (w.meatMedicine) { <span class="font-normal opacity-80 truncate max-w-[14rem]" [title]="w.meatMedicine">· {{ w.meatMedicine }}</span> }
            </span>
          }
          @if (w.milkWithheld) {
            <span class="inline-flex flex-wrap items-center gap-x-1 gap-y-0.5 max-w-full px-2.5 py-1 rounded-2xl text-xs font-semibold bg-amber-50 text-amber-800 border border-amber-200 dark:bg-amber-500/10 dark:text-amber-300 dark:border-amber-800">
              <mat-icon class="!text-[15px] !w-[15px] !h-[15px]">water_drop</mat-icon>
              <span class="whitespace-nowrap">
                @if (w.milkUntilTreatmentEnds) {
                  {{ 'Milk not safe until the treatment ends' | t }}
                } @else {
                  {{ 'Safe for milk from {date}' | t: { date: (w.milkSafeFrom | date:'d MMM yyyy') } }}
                }
              </span>
              @if (w.milkMedicine) { <span class="font-normal opacity-80 truncate max-w-[14rem]" [title]="w.milkMedicine">· {{ w.milkMedicine }}</span> }
            </span>
          }
        </div>
      }
    }
  `,
})
export class WithdrawalBadgeComponent {
  readonly withdrawal = input<AnimalWithdrawalDto | null | undefined>(null);
  readonly compact = input(false);

  /** The later of the meat and milk safe dates. */
  latest(w: AnimalWithdrawalDto): string | null {
    const dates = [w.meatSafeFrom, w.milkSafeFrom].filter((d): d is string => !!d).sort();
    return dates.length ? dates[dates.length - 1] : null;
  }
}
