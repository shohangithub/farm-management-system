import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { skyKind } from '../../sky';

let nextId = 0;

/**
 * The weather drawn as a small animated picture from the WMO code: a sun with turning rays, a moon at night,
 * a drifting cloud, falling rain, lightning or fog lines. Decorative (aria-hidden); put the condition in text
 * next to it. Animations stop for people who ask for reduced motion, and `still` turns them off (lists).
 */
@Component({
  selector: 'app-weather-glyph',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-block shrink-0', '[style.width.px]': 'size()', '[style.height.px]': 'size()', 'aria-hidden': 'true' },
  styles: [`
    @keyframes g-spin { to { transform: rotate(360deg); } }
    @keyframes g-float { 0%, 100% { transform: translateX(0); } 50% { transform: translateX(4px); } }
    @keyframes g-drop { 0% { transform: translateY(-3px); opacity: 0; } 30% { opacity: 1; } 100% { transform: translateY(7px); opacity: 0; } }
    @keyframes g-flash { 0%, 86%, 100% { opacity: 1; } 90% { opacity: .2; } 94% { opacity: 1; } 97% { opacity: .4; } }
    .g-rays { transform-origin: 32px 32px; animation: g-spin 40s linear infinite; }
    .g-cloud { animation: g-float 7s ease-in-out infinite; }
    .g-drop { animation: g-drop 1.2s ease-in infinite; }
    .g-bolt { animation: g-flash 3.5s linear infinite; }
    .still .g-rays, .still .g-cloud, .still .g-drop, .still .g-bolt { animation: none; }
    @media (prefers-reduced-motion: reduce) { .g-rays, .g-cloud, .g-drop, .g-bolt { animation: none; } }
  `],
  template: `
    <svg viewBox="0 0 64 64" class="w-full h-full overflow-visible" [class.still]="still()">
      <defs>
        <radialGradient [attr.id]="id + 'sun'" cx="40%" cy="35%" r="70%">
          <stop offset="0%" stop-color="#fde68a" /><stop offset="100%" stop-color="#f59e0b" />
        </radialGradient>
        <linearGradient [attr.id]="id + 'cloud'" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" [attr.stop-color]="wet() ? '#e2e8f0' : '#ffffff'" /><stop offset="100%" [attr.stop-color]="wet() ? '#94a3b8' : '#e2e8f0'" />
        </linearGradient>
      </defs>

      @if (showSun()) {
        @if (night()) {
          <path d="M38 12a19 19 0 1 0 13 31A16 16 0 0 1 38 12z" fill="#e0e7ff" stroke="#818cf8" stroke-width="1.5"
            [attr.transform]="kind() === 'clear' ? '' : 'translate(-6 -6) scale(.85)'" />
        } @else {
          <g [attr.transform]="kind() === 'clear' ? '' : 'translate(-7 -8) scale(.85)'">
            <g class="g-rays" stroke="#f59e0b" stroke-width="3" stroke-linecap="round">
              @for (a of rays; track a) {
                <line x1="32" y1="5" x2="32" y2="10" [attr.transform]="'rotate(' + a + ' 32 32)'" />
              }
            </g>
            <circle cx="32" cy="32" r="13" [attr.fill]="'url(#' + id + 'sun)'" />
          </g>
        }
      }

      @if (kind() !== 'clear') {
        <g class="g-cloud">
          <path [attr.d]="kind() === 'partly' ? 'M24 52h24a9 9 0 0 0 0-18 12 12 0 0 0-22.5 3A7.5 7.5 0 0 0 24 52z'
                                               : 'M14 46h34a10 10 0 0 0 0-20 14 14 0 0 0-26.5 4A8 8 0 0 0 14 46z'"
            [attr.fill]="'url(#' + id + 'cloud)'" stroke="#94a3b8" stroke-width="1.4" stroke-linejoin="round" />
        </g>
      }
      @if (wet()) {
        @for (x of drops; track x; let i = $index) {
          <line class="g-drop" [attr.x1]="x" y1="50" [attr.x2]="x - 2" y2="56" stroke="#3b82f6" stroke-width="2.5" stroke-linecap="round"
            [style.animation-delay]="i * 0.35 + 's'" />
        }
      }
      @if (kind() === 'storm') {
        <path class="g-bolt" d="M33 42l-5 9h5l-3 9 8-12h-5l3-6z" fill="#facc15" stroke="#ca8a04" stroke-width="1" />
      }
      @if (kind() === 'fog') {
        <g stroke="#94a3b8" stroke-width="2.5" stroke-linecap="round">
          <line x1="12" y1="52" x2="44" y2="52" /><line x1="20" y1="58" x2="52" y2="58" />
        </g>
      }
    </svg>
  `,
})
export class WeatherGlyphComponent {
  readonly code = input<number | null | undefined>(0);
  readonly night = input(false);
  readonly size = input(48);
  readonly still = input(false);

  readonly id = `wg${++nextId}-`;
  readonly rays = [0, 45, 90, 135, 180, 225, 270, 315];
  readonly drops = [24, 32, 40];

  readonly kind = computed(() => skyKind(this.code()));
  readonly wet = computed(() => this.kind() === 'rain' || this.kind() === 'storm');
  /** Sun or moon shows when clear or partly cloudy. */
  readonly showSun = computed(() => this.kind() === 'clear' || this.kind() === 'partly');
}
