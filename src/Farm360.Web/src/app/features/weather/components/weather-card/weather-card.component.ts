import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { map, of, startWith, switchMap } from 'rxjs';
import { WorkingContextService } from '../../../../core/services/working-context.service';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../core/i18n/i18n.service';
import { WeatherService } from '../../services/weather.service';
import { FarmWeather, WeatherAdvice } from '../../models/weather.model';
import { BAND_LABEL, BAND_PILL, SEVERITY_ICON_CLASS, adviceAction, adviceTitle, round } from '../../weather-ui';
import { MINUTE, STARS, farmClock, farmOffsetMs, farmSunToday, skyAccent, skyGlow, skyGradient, skyKind, skyPhase } from '../../sky';
import { WeatherGlyphComponent } from '../weather-glyph/weather-glyph.component';
import { DaylightArcComponent } from '../daylight-arc/daylight-arc.component';

type State = { loading: true } | { loading: false; data: FarmWeather | null };

/**
 * Dashboard card. A sky-coloured banner that follows the farm's time of day: the weather drawn as a sun,
 * moon, cloud or rain, the date and time at the farm, the temperature, a sunrise-to-sunset arc with the
 * daylight left, humidity, today's max/min and the cattle heat-stress band. The 1–2 most urgent tips sit
 * below. Without a farm location it asks for one; when the provider fails it says "Weather unavailable".
 */
@Component({
  selector: 'app-weather-card',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, RouterModule, MatIconModule, TranslatePipe, WeatherGlyphComponent, DaylightArcComponent],
  styles: [`
    @keyframes wc-pulse { 0%, 100% { opacity: .55; } 50% { opacity: 1; } }
    @keyframes wc-twinkle { 0%, 100% { opacity: .2; } 50% { opacity: .9; } }
    .wc-glow { animation: wc-pulse 4s ease-in-out infinite; }
    .wc-star { animation: wc-twinkle 3s ease-in-out infinite; }
    @media (prefers-reduced-motion: reduce) { .wc-glow, .wc-star { animation: none; } }
  `],
  template: `
    @if (farmId()) {
      @if (!loading() && weather()?.available && weather()?.report; as r) {
        <section aria-labelledby="weather-card-heading"
          class="relative isolate overflow-hidden rounded-2xl border border-white/70 dark:border-gray-700/60 shadow-sm bg-gradient-to-r"
          [ngClass]="skyClass()">

          <!-- Soft light behind the sun / moon and on the right edge; stars at night -->
          <div aria-hidden="true" class="pointer-events-none absolute -left-10 -top-16 w-56 h-56 rounded-full blur-3xl -z-10 wc-glow" [ngClass]="glow().left"></div>
          <div aria-hidden="true" class="pointer-events-none absolute -right-16 -top-24 w-80 h-80 rounded-full blur-3xl -z-10" [ngClass]="glow().right"></div>
          @if (phase() === 'night') {
            <svg aria-hidden="true" class="pointer-events-none absolute inset-0 w-full h-full -z-10 text-indigo-400 dark:text-indigo-200">
              @for (s of stars; track $index) {
                <circle class="wc-star" [attr.cx]="s.x + '%'" [attr.cy]="s.y + '%'" [attr.r]="s.r" fill="currentColor" [style.animation-delay]="s.delay + 's'" />
              }
            </svg>
          }

          <div class="px-4 py-4 sm:px-5 flex flex-col lg:flex-row lg:items-center gap-4 lg:gap-6">

            <!-- Sky picture, farm date/time, heading and temperature -->
            <div class="flex items-center gap-4 min-w-0 flex-1">
              <div class="w-16 h-16 shrink-0 rounded-2xl bg-white/70 dark:bg-white/5 ring-1 ring-white/80 dark:ring-white/10 shadow-sm backdrop-blur-sm flex items-center justify-center">
                <app-weather-glyph [code]="r.current.weatherCode" [night]="phase() === 'night'" [size]="52" />
              </div>

              <div class="min-w-0">
                <p class="m-0 text-[11px] font-semibold uppercase tracking-wider text-gray-500 dark:text-gray-400 tabular-nums">{{ farmDateLine() }}</p>
                <h2 id="weather-card-heading" class="m-0 mt-0.5 text-lg sm:text-xl font-bold tracking-tight text-gray-900 dark:text-white">
                  {{ 'Farm weather' | t }} · <span class="bg-gradient-to-r bg-clip-text text-transparent" [ngClass]="accent()">{{ r.current.condition | t }}</span>
                </h2>
                <p class="m-0 mt-0.5 text-sm text-gray-600 dark:text-gray-300 inline-flex items-center gap-1.5">
                  <mat-icon class="!text-[15px] !w-[15px] !h-[15px] text-amber-500" aria-hidden="true">auto_awesome</mat-icon>
                  {{ 'Feels like {t}°' | t: { t: round(r.current.feelsLikeC) } }}
                </p>
              </div>

              <div class="ml-auto lg:ml-4 pl-4 border-l border-gray-900/10 dark:border-white/10 shrink-0">
                <p class="m-0 text-4xl sm:text-5xl font-semibold tracking-tight tabular-nums text-gray-900 dark:text-white leading-none">{{ round(r.current.temperatureC) }}°</p>
                @if (r.daily[0]; as d) {
                  <p class="m-0 mt-1 text-xs font-semibold tabular-nums whitespace-nowrap">
                    <span class="text-rose-600 dark:text-rose-300">↑ {{ round(d.maxTemperatureC) }}°</span>
                    <span class="ml-2 text-sky-600 dark:text-sky-300">↓ {{ round(d.minTemperatureC) }}°</span>
                  </p>
                }
              </div>
            </div>

            <!-- Sunrise → sunset arc with the daylight left -->
            @if (weather()?.location; as loc) {
              <app-daylight-arc class="shrink-0 self-center w-[200px]"
                [latitude]="loc.latitude" [longitude]="loc.longitude" [offsetMs]="offsetMs()" [now]="now()" />
            }

            <!-- Humidity, heat stress, freshness and the link to the full forecast -->
            <div class="flex flex-wrap items-center gap-2 lg:justify-end lg:max-w-[22rem]">
              <span class="inline-flex items-center gap-1.5 h-9 px-3 rounded-xl bg-white/70 dark:bg-white/5 ring-1 ring-white/80 dark:ring-white/10 text-sm text-gray-700 dark:text-gray-200 backdrop-blur-sm">
                <mat-icon class="!text-[17px] !w-[17px] !h-[17px] text-sky-500" aria-hidden="true">water_drop</mat-icon>
                {{ 'Humidity' | t }} <b class="tabular-nums">{{ round(r.current.humidityPercent) }}%</b>
              </span>
              <span class="inline-flex items-center gap-1.5 h-9 px-3 rounded-xl text-xs font-semibold ring-1 ring-inset" [ngClass]="pill()">
                <mat-icon class="!text-[16px] !w-[16px] !h-[16px]" aria-hidden="true">thermostat</mat-icon>
                {{ 'Heat stress: {band} (THI {thi})' | t: { band: (bandLabel() | t), thi: r.current.thi } }}
              </span>
              <div class="flex items-center gap-2 w-full lg:justify-end">
                @if (updatedLabel(); as u) {
                  <span class="text-xs text-gray-500 dark:text-gray-400 tabular-nums mr-auto lg:mr-0">{{ 'Updated {time}' | t: { time: u } }}</span>
                }
                <a routerLink="/weather"
                  class="inline-flex items-center gap-1.5 h-10 px-4 rounded-xl text-sm font-semibold text-white shadow-md shadow-primary-600/20 bg-gradient-to-r from-primary-600 to-violet-600 hover:from-primary-700 hover:to-violet-700 focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary-500">
                  <mat-icon class="!text-[18px] !w-[18px] !h-[18px]" aria-hidden="true">calendar_month</mat-icon>
                  {{ 'Full forecast' | t }}
                </a>
              </div>
            </div>
          </div>

          <!-- Most urgent tips -->
          @if (r.topAdvice.length) {
            <ul class="m-0 px-4 pb-4 sm:px-5 list-none grid gap-2" [ngClass]="r.topAdvice.length > 1 ? 'md:grid-cols-2' : ''">
              @for (a of r.topAdvice; track a.code + a.fromDate) {
                <li class="flex gap-3 p-3 rounded-xl bg-white/75 dark:bg-gray-900/50 ring-1 ring-white/80 dark:ring-white/10 backdrop-blur-sm">
                  <span class="w-8 h-8 shrink-0 rounded-full flex items-center justify-center" [ngClass]="severityClass(a)" aria-hidden="true">
                    <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">{{ a.icon }}</mat-icon>
                  </span>
                  <div class="min-w-0">
                    <p class="m-0 text-sm font-semibold text-gray-900 dark:text-white">
                      {{ title(a) }}
                      <span class="ml-1 text-[11px] font-semibold text-gray-500 dark:text-gray-400">· {{ (a.window === 'today' ? 'Today' : 'Tomorrow') | t }}</span>
                    </p>
                    <p class="m-0 mt-0.5 text-sm text-gray-600 dark:text-gray-300">{{ action(a) }}</p>
                  </div>
                </li>
              }
            </ul>
          }
        </section>
      } @else {
        <section aria-labelledby="weather-card-heading"
          class="bg-gradient-to-r from-sky-50 via-white to-amber-50/60 dark:from-gray-800/80 dark:via-gray-800/80 dark:to-gray-800/80 rounded-2xl border border-gray-200/70 dark:border-gray-700/60 shadow-sm overflow-hidden">
          <div class="px-4 py-3 flex items-center gap-3">
            <div class="w-10 h-10 rounded-xl flex items-center justify-center bg-white/80 ring-1 ring-gray-200/70 dark:bg-white/5 dark:ring-white/10">
              <app-weather-glyph [code]="0" [size]="28" [still]="true" />
            </div>
            <h2 id="weather-card-heading" class="text-base font-bold text-gray-900 dark:text-white m-0 flex-1">{{ 'Farm weather' | t }}</h2>
          </div>

          @if (loading()) {
            <div class="px-4 pb-4 animate-pulse flex gap-4" aria-busy="true">
              <div class="h-14 w-24 rounded-lg bg-white/80 dark:bg-gray-700"></div>
              <div class="flex-1 space-y-2"><div class="h-3 w-40 rounded bg-white/80 dark:bg-gray-700"></div><div class="h-3 w-56 rounded bg-white/60 dark:bg-gray-700/60"></div></div>
            </div>
          } @else if (weather()?.needsLocation) {
            <div class="px-4 pb-4 flex flex-wrap items-center gap-3">
              <mat-icon class="text-gray-400" aria-hidden="true">location_off</mat-icon>
              <p class="m-0 flex-1 min-w-[12rem] text-sm text-gray-700 dark:text-gray-200">{{ "Set your farm's location to see weather" | t }}</p>
              <a [routerLink]="['/organizations/branches', weather()!.branchId, 'farms', weather()!.farmId, 'edit']"
                class="inline-flex items-center gap-1 h-11 px-4 rounded-xl border border-primary-200 dark:border-primary-800 bg-white/70 dark:bg-transparent text-primary-700 dark:text-primary-300 text-sm font-semibold hover:bg-primary-50 dark:hover:bg-primary-500/10">
                <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">edit_location_alt</mat-icon> {{ 'Set location' | t }}
              </a>
            </div>
          } @else {
            <p class="m-0 px-4 pb-4 text-sm text-gray-500 dark:text-gray-400 inline-flex items-center gap-2">
              <mat-icon class="!text-[18px] !w-[18px] !h-[18px]" aria-hidden="true">cloud_off</mat-icon> {{ 'Weather unavailable' | t }}
            </p>
          }
        </section>
      }
    }
  `,
})
export class WeatherCardComponent {
  private readonly weatherService = inject(WeatherService);
  private readonly context = inject(WorkingContextService);
  private readonly i18n = inject(I18nService);
  private readonly farm = toSignal(this.context.currentFarm$, { initialValue: null });

  readonly farmId = computed(() => this.farm()?.id ?? '');

  private readonly state = toSignal(
    toObservable(this.farmId).pipe(
      switchMap(id => id
        ? this.weatherService.getFarmWeather(id).pipe(map((data): State => ({ loading: false, data })), startWith<State>({ loading: true }))
        : of<State>({ loading: false, data: null }))),
    { initialValue: { loading: true } as State });

  readonly loading = computed(() => this.state().loading);
  readonly weather = computed(() => { const s = this.state(); return s.loading ? null : s.data; });

  readonly pill = computed(() => BAND_PILL[this.weather()?.report?.current.band ?? 'Comfortable']);
  readonly bandLabel = computed(() => BAND_LABEL[this.weather()?.report?.current.band ?? 'Comfortable']);

  /** Ticks once a minute so the clock, the arc and the sky colours stay current. */
  readonly now = signal(Date.now());

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), MINUTE);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  readonly offsetMs = computed(() => farmOffsetMs(this.weather()?.report?.localNow));

  private clock(ms: number): string {
    return farmClock(ms, this.offsetMs(), this.i18n.isBangla, { hour: 'numeric', minute: '2-digit' });
  }

  readonly farmDateLine = computed(() => {
    const now = this.now();
    return `${farmClock(now, this.offsetMs(), this.i18n.isBangla, { weekday: 'long', month: 'long', day: 'numeric' })} · ${this.clock(now)}`;
  });

  readonly updatedLabel = computed(() => {
    const at = this.weather()?.fetchedAtUtc;
    if (!at) return null;
    const ms = Date.parse(/[zZ]|[+-]\d\d:\d\d$/.test(at) ? at : at + 'Z');
    return Number.isNaN(ms) ? null : this.clock(ms);
  });

  readonly phase = computed(() => {
    const loc = this.weather()?.location;
    const sun = farmSunToday(this.now(), this.offsetMs(), loc?.latitude, loc?.longitude);
    return skyPhase(this.now(), this.offsetMs(), sun);
  });

  readonly skyClass = computed(() => skyGradient(this.phase(), skyKind(this.weather()?.report?.current.weatherCode)));
  readonly accent = computed(() => skyAccent(this.phase()));
  readonly glow = computed(() => skyGlow(this.phase()));
  readonly stars = STARS;

  readonly round = round;
  title(a: WeatherAdvice): string { return adviceTitle(a); }
  action(a: WeatherAdvice): string { return adviceAction(a); }
  severityClass(a: WeatherAdvice): string { return SEVERITY_ICON_CLASS[a.severity]; }
}
