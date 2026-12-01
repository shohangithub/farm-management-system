import { SunTimes, sunTimes } from './sun';

/**
 * The "sky" look shared by the dashboard weather card and the Weather page: the part of the day at the farm,
 * what the sky is doing, the matching background colours, and the farm's wall-clock time.
 */

/** Part of the day at the farm; picks the sky colours and the sun / moon. */
export type SkyPhase = 'dawn' | 'day' | 'golden' | 'dusk' | 'night';

/** What the sky is doing, from the WMO weather code. */
export type SkyKind = 'clear' | 'partly' | 'cloudy' | 'fog' | 'rain' | 'storm';

export const MINUTE = 60_000;
export const HOUR = 3_600_000;

export function skyKind(code: number | null | undefined): SkyKind {
  const c = code ?? 0;
  if (c >= 95) return 'storm';
  if (c >= 51) return 'rain';
  if (c === 45 || c === 48) return 'fog';
  if (c === 3) return 'cloudy';
  if (c === 1 || c === 2) return 'partly';
  return 'clear';
}

const SKY: Record<SkyPhase, string> = {
  dawn: 'from-rose-50 via-amber-50 to-sky-50 dark:from-rose-950/40 dark:via-gray-900 dark:to-sky-950/40',
  day: 'from-sky-50 via-blue-50/60 to-amber-50 dark:from-sky-950/50 dark:via-gray-900 dark:to-amber-950/30',
  golden: 'from-amber-50 via-orange-50 to-rose-50 dark:from-amber-950/40 dark:via-gray-900 dark:to-rose-950/40',
  dusk: 'from-violet-100 via-rose-50 to-orange-50 dark:from-violet-950/50 dark:via-gray-900 dark:to-orange-950/30',
  night: 'from-indigo-100 via-slate-100 to-violet-100 dark:from-indigo-950/70 dark:via-slate-900 dark:to-violet-950/50',
};

const GREY_SKY = 'from-slate-100 via-sky-50 to-gray-100 dark:from-slate-900 dark:via-gray-900 dark:to-sky-950/40';

/** Tailwind gradient stops (use with bg-gradient-to-*). Overcast, fog and rain get a grey sky. */
export function skyGradient(phase: SkyPhase, kind: SkyKind): string {
  return kind === 'rain' || kind === 'storm' || kind === 'fog' || kind === 'cloudy' ? GREY_SKY : SKY[phase];
}

/** Gradient text colours that suit the sky. */
export function skyAccent(phase: SkyPhase): string {
  switch (phase) {
    case 'night': return 'from-indigo-600 to-violet-600 dark:from-indigo-300 dark:to-violet-300';
    case 'golden': case 'dusk': return 'from-orange-600 to-rose-600 dark:from-orange-300 dark:to-rose-300';
    default: return 'from-primary-600 to-amber-600 dark:from-primary-300 dark:to-amber-300';
  }
}

/** Glow colours behind the sun / moon (left) and on the far edge (right). */
export function skyGlow(phase: SkyPhase): { left: string; right: string } {
  return phase === 'night'
    ? { left: 'bg-indigo-300/40 dark:bg-indigo-500/20', right: 'bg-violet-300/30 dark:bg-violet-500/10' }
    : { left: 'bg-amber-200/60 dark:bg-amber-500/15', right: 'bg-orange-200/50 dark:bg-orange-500/10' };
}

/** Twinkling stars for the night sky (percent positions). */
export const STARS = [
  { x: 30, y: 18, r: 1.2, delay: 0 }, { x: 38, y: 70, r: 0.9, delay: 1.1 }, { x: 52, y: 22, r: 1, delay: 0.5 },
  { x: 61, y: 80, r: 1.3, delay: 2 }, { x: 70, y: 14, r: 0.8, delay: 1.6 }, { x: 78, y: 60, r: 1.1, delay: 0.8 },
  { x: 88, y: 26, r: 1.2, delay: 2.4 }, { x: 94, y: 74, r: 0.9, delay: 1.3 }, { x: 45, y: 45, r: 0.7, delay: 1.9 },
];

/**
 * The farm's offset from UTC in ms. The server sends the farm-local time of the request (`localNow`); the gap
 * to the browser's clock, rounded to 15 minutes, is the farm's time zone, even when the viewer is elsewhere.
 */
export function farmOffsetMs(localNow: string | null | undefined, browserNow = Date.now()): number {
  const fallback = -new Date().getTimezoneOffset() * MINUTE;
  if (!localNow) return fallback;
  const asUtc = Date.parse(localNow.slice(0, 19) + 'Z');
  if (Number.isNaN(asUtc)) return fallback;
  return Math.round((asUtc - browserNow) / (15 * MINUTE)) * 15 * MINUTE;
}

/** Formats a UTC instant as the farm's wall-clock time. */
export function farmClock(ms: number, offsetMs: number, bangla: boolean, opts: Intl.DateTimeFormatOptions): string {
  return new Intl.DateTimeFormat(bangla ? 'bn-BD-u-nu-latn' : 'en-US', { ...opts, timeZone: 'UTC' }).format(new Date(ms + offsetMs));
}

/** Farm-local noon of the farm's current day, as a UTC instant. */
export function farmNoonUtc(now: number, offsetMs: number): number {
  const f = new Date(now + offsetMs);
  return Date.UTC(f.getUTCFullYear(), f.getUTCMonth(), f.getUTCDate(), 12) - offsetMs;
}

/** Today's sunrise and sunset at the farm, or null without a location (or near the poles). */
export function farmSunToday(now: number, offsetMs: number, lat?: number | null, lon?: number | null): SunTimes | null {
  if (lat == null || lon == null) return null;
  return sunTimes(farmNoonUtc(now, offsetMs), lat, lon);
}

export function skyPhase(now: number, offsetMs: number, sun: SunTimes | null): SkyPhase {
  if (!sun) {
    const h = new Date(now + offsetMs).getUTCHours();
    return h < 5 || h >= 19 ? 'night' : h < 7 ? 'dawn' : h >= 16 ? 'golden' : 'day';
  }
  const { sunrise, sunset } = sun;
  if (now < sunrise - 40 * MINUTE || now > sunset + 40 * MINUTE) return 'night';
  if (now < sunrise + HOUR) return 'dawn';
  if (now > sunset) return 'dusk';
  if (now > sunset - 90 * MINUTE) return 'golden';
  return 'day';
}
