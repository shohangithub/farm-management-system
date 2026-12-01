import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../core/i18n/i18n.service';
import { sunTimes } from '../../sun';
import { HOUR, MINUTE, farmClock, farmNoonUtc } from '../../sky';

/** Arc geometry (SVG units): an elliptical path from sunrise (left) to sunset (right). */
const ARC = { left: 14, right: 186, base: 74, height: 56 };

/**
 * Sunrise-to-sunset arc: the sun's place on it now and the daylight left ("4h 41m"); at night it counts down
 * to the next sunrise. Times are the farm's own; sunrise and sunset come from the farm's coordinates.
 */
@Component({
  selector: 'app-daylight-arc',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslatePipe],
  host: { class: 'block' },
  styles: [`
    @keyframes a-pulse { 0%, 100% { opacity: .2; } 50% { opacity: .45; } }
    .a-glow { animation: a-pulse 3s ease-in-out infinite; }
    @media (prefers-reduced-motion: reduce) { .a-glow { animation: none; } }
  `],
  template: `
    @if (state(); as s) {
      <div role="img" [attr.aria-label]="(s.isDay ? 'Daylight left: {d}' : 'Sunrise in {d}') | t: { d: s.left }">
        <svg viewBox="0 0 200 92" class="w-full h-auto overflow-visible" aria-hidden="true">
          <defs>
            <linearGradient id="da-done" x1="0" x2="1">
              <stop offset="0%" stop-color="#fcd34d" stop-opacity=".3" /><stop offset="100%" stop-color="#f59e0b" />
            </linearGradient>
          </defs>
          <path [attr.d]="track" fill="none" stroke="currentColor" stroke-width="1.5" stroke-dasharray="3 4" class="text-gray-400/70 dark:text-gray-500" />
          @if (s.isDay) {
            <path [attr.d]="s.done" fill="none" stroke="url(#da-done)" stroke-width="2.5" stroke-linecap="round" />
          }
          <line [attr.x1]="arc.left - 6" [attr.x2]="arc.right + 6" [attr.y1]="arc.base" [attr.y2]="arc.base"
            stroke="currentColor" stroke-width="1" class="text-gray-300 dark:text-gray-600" />
          <circle [attr.cx]="arc.left" [attr.cy]="arc.base" r="2.5" class="fill-gray-400 dark:fill-gray-500" />
          <circle [attr.cx]="arc.right" [attr.cy]="arc.base" r="2.5" class="fill-gray-400 dark:fill-gray-500" />
          @if (s.isDay) {
            <circle [attr.cx]="s.x" [attr.cy]="s.y" r="11" fill="#fbbf24" class="a-glow" />
            <circle [attr.cx]="s.x" [attr.cy]="s.y" r="6.5" fill="#f59e0b" stroke="#fff" stroke-width="2" />
          }
          <text x="100" y="44" text-anchor="middle" class="fill-gray-900 dark:fill-white" font-size="17" font-weight="700">{{ s.left }}</text>
          <text x="100" y="60" text-anchor="middle" class="fill-gray-500 dark:fill-gray-400" font-size="8.5" font-weight="600" letter-spacing=".8">
            {{ (s.isDay ? 'DAYLIGHT LEFT' : 'UNTIL SUNRISE') | t }}
          </text>
          <text [attr.x]="arc.left" y="88" text-anchor="middle" class="fill-gray-500 dark:fill-gray-400" font-size="8" font-weight="600">{{ s.rise }}</text>
          <text [attr.x]="arc.right" y="88" text-anchor="middle" class="fill-gray-500 dark:fill-gray-400" font-size="8" font-weight="600">{{ s.set }}</text>
        </svg>
      </div>
    }
  `,
})
export class DaylightArcComponent {
  private readonly i18n = inject(I18nService);

  readonly latitude = input.required<number>();
  readonly longitude = input.required<number>();
  /** Farm offset from UTC (ms) — see farmOffsetMs. */
  readonly offsetMs = input.required<number>();
  /** Current instant (ms); the parent ticks it. */
  readonly now = input.required<number>();

  readonly arc = ARC;
  readonly track = arcPath(0, 1);

  readonly state = computed(() => {
    const now = this.now();
    const offset = this.offsetMs();
    const noon = farmNoonUtc(now, offset);
    const today = sunTimes(noon, this.latitude(), this.longitude());
    if (!today) return null;
    const clock = (ms: number) => farmClock(ms, offset, this.i18n.isBangla, { hour: 'numeric', minute: '2-digit' });
    const rise = clock(today.sunrise);
    const set = clock(today.sunset);

    if (now >= today.sunrise && now <= today.sunset) {
      const p = (now - today.sunrise) / (today.sunset - today.sunrise);
      const { x, y } = arcPoint(p);
      return { isDay: true, x, y, done: arcPath(0, p), left: this.duration(today.sunset - now), rise, set };
    }
    const next = now < today.sunrise ? today.sunrise : sunTimes(noon + 24 * HOUR, this.latitude(), this.longitude())?.sunrise;
    if (!next) return null;
    return { isDay: false, x: 0, y: 0, done: '', left: this.duration(next - now), rise, set };
  });

  private duration(ms: number): string {
    const total = Math.max(0, Math.round(ms / MINUTE));
    return this.i18n.t('{h}h {m}m', { h: Math.floor(total / 60), m: total % 60 });
  }
}

/** Point on the arc at fraction p (0 = sunrise, 1 = sunset). */
function arcPoint(p: number): { x: number; y: number } {
  const t = Math.min(1, Math.max(0, p));
  const cx = (ARC.left + ARC.right) / 2;
  const rx = (ARC.right - ARC.left) / 2;
  return { x: cx - rx * Math.cos(Math.PI * t), y: ARC.base - ARC.height * Math.sin(Math.PI * t) };
}

/** SVG path along the arc from fraction a to b. */
function arcPath(a: number, b: number): string {
  const steps = Math.max(2, Math.ceil((b - a) * 40));
  const pts: string[] = [];
  for (let i = 0; i <= steps; i++) {
    const { x, y } = arcPoint(a + ((b - a) * i) / steps);
    pts.push(`${i ? 'L' : 'M'}${x.toFixed(1)} ${y.toFixed(1)}`);
  }
  return pts.join(' ');
}
