/**
 * Sunrise and sunset for a place and day, worked out in the browser (no extra server call).
 * Standard solar-position formulas (the same ones the "suncalc" library uses); accurate to about a minute,
 * which is plenty for a "daylight left" arc. Returns null near the poles when the sun never rises or sets.
 */
const RAD = Math.PI / 180;
const DAY_MS = 86_400_000;
const J1970 = 2440588;
const J2000 = 2451545;
const OBLIQUITY = 23.4397 * RAD;
const J0 = 0.0009;

const toJulian = (ms: number) => ms / DAY_MS - 0.5 + J1970;
const fromJulian = (j: number) => (j + 0.5 - J1970) * DAY_MS;

export interface SunTimes {
  sunrise: number;
  sunset: number;
}

/** `dayMs` is any instant on the wanted day (UTC milliseconds). */
export function sunTimes(dayMs: number, latitude: number, longitude: number): SunTimes | null {
  const lw = -longitude * RAD;
  const phi = latitude * RAD;
  const d = toJulian(dayMs) - J2000;

  const n = Math.round(d - J0 - lw / (2 * Math.PI));
  const ds = J0 + lw / (2 * Math.PI) + n;
  const M = (357.5291 + 0.98560028 * ds) * RAD;
  const C = (1.9148 * Math.sin(M) + 0.02 * Math.sin(2 * M) + 0.0003 * Math.sin(3 * M)) * RAD;
  const L = M + C + 102.9372 * RAD + Math.PI;
  const dec = Math.asin(Math.sin(OBLIQUITY) * Math.sin(L));
  const jNoon = J2000 + ds + 0.0053 * Math.sin(M) - 0.0069 * Math.sin(2 * L);

  // Sun's upper edge on the horizon, with refraction (−0.833°).
  const cosW = (Math.sin(-0.833 * RAD) - Math.sin(phi) * Math.sin(dec)) / (Math.cos(phi) * Math.cos(dec));
  if (cosW < -1 || cosW > 1) return null;
  const w = Math.acos(cosW);

  const jSet = J2000 + J0 + (w + lw) / (2 * Math.PI) + n + 0.0053 * Math.sin(M) - 0.0069 * Math.sin(2 * L);
  const jRise = jNoon - (jSet - jNoon);
  return { sunrise: fromJulian(jRise), sunset: fromJulian(jSet) };
}
