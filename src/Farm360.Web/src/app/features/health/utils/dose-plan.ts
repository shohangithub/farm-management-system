/**
 * Dose plans on the client: the same rules as the server's DosePlan / DoseBandTable, used for the
 * live previews ("an animal of 200 kg gets 2 bolus") and for showing a task's dose.
 */

/** Fixed amount, by weight (a linear rule or a leaflet's weight table), or the linked medicine's own plan. */
export type DoseMethod = 'Fixed' | 'Linear' | 'WeightBands' | 'FromMedicine';

/** How a dose came out for one animal. NoWeight / OutOfRange: weigh the animal or set the dose by hand. */
export type DoseStatus = 'NotSet' | 'Fixed' | 'ByWeight' | 'NoWeight' | 'OutOfRange';

export type DoseRoundingMode = 'None' | 'Half' | 'Whole';

/** One row of a leaflet's dose table: an animal of fromKg–toKg kg gets amount (0.25 = ¼). */
export interface DoseBand {
  fromKg: number;
  toKg: number;
  amount: number;
}

export interface LinearDose {
  amount: number;
  perKg: number;
  rounding?: DoseRoundingMode;
  min?: number | null;
  max?: number | null;
}

/** The leaflet information on a medicine / vaccine stock item. */
export interface MedicineInfo {
  meatWithdrawalDays?: number | null;
  milkWithdrawalDays?: number | null;
  doseMethod?: DoseMethod | null;
  doseFixedAmount?: number | null;
  doseAmount?: number | null;
  dosePerKg?: number | null;
  doseRounding?: DoseRoundingMode;
  doseMin?: number | null;
  doseMax?: number | null;
  doseBands?: DoseBand[] | null;
  doseUnitLabel?: string | null;
}

export interface BandsProblem {
  /** English message key for the `t` pipe. */
  key: string;
  params?: Record<string, string | number>;
}

const num = (v: unknown): number | null => (v === null || v === undefined || v === '' ? null : Number(v));

/** The valid rows of an edited table (blank rows left out), sorted by weight. */
export function cleanBands(rows: Array<Partial<Record<keyof DoseBand, unknown>>>): DoseBand[] {
  return rows
    .map(r => ({ fromKg: num(r.fromKg), toKg: num(r.toKg), amount: num(r.amount) }))
    .filter((r): r is DoseBand => r.fromKg !== null && r.toKg !== null && r.amount !== null)
    .sort((a, b) => a.fromKg - b.fromKg || a.toKg - b.toKg);
}

/** What is wrong with the rows (the server checks the same): from ≤ to, a dose above 0, no overlap. */
export function bandsProblem(rows: Array<Partial<Record<keyof DoseBand, unknown>>>): BandsProblem | null {
  const filled = rows.filter(r => num(r.fromKg) !== null || num(r.toKg) !== null || num(r.amount) !== null);
  if (!filled.length) return { key: 'Add at least one row to the dose table.' };
  for (const r of filled) {
    const from = num(r.fromKg), to = num(r.toKg), amount = num(r.amount);
    if (from === null || to === null || amount === null) return { key: 'Fill in from, to and the dose on every row.' };
    if (from < 0 || to <= 0) return { key: 'The weights in the dose table must be above zero.' };
    if (from > to) return { key: 'In the dose table, {from} kg is more than {to} kg. Put the lighter weight first.', params: { from, to } };
    if (amount <= 0) return { key: 'Give the dose for {from}–{to} kg.', params: { from, to } };
  }
  const sorted = cleanBands(filled);
  for (let i = 1; i < sorted.length; i++) {
    const a = sorted[i - 1], b = sorted[i];
    if (b.fromKg <= a.toKg) {
      return {
        key: 'The dose table rows {a}–{b} kg and {c}–{d} kg overlap.',
        params: { a: a.fromKg, b: a.toKg, c: b.fromKg, d: b.toKg },
      };
    }
  }
  return null;
}

/** The row for an animal of `kg`; a weight in a printed 1 kg gap ("…–40", "41–…") takes the heavier row. */
export function findBand(bands: DoseBand[], kg: number): DoseBand | null {
  if (!(kg > 0)) return null;
  const sorted = [...bands].sort((a, b) => a.fromKg - b.fromKg);
  for (let i = 0; i < sorted.length; i++) {
    const band = sorted[i];
    if (kg >= band.fromKg && kg <= band.toKg) return band;
    if (i > 0 && kg > sorted[i - 1].toKg && kg < band.fromKg) return band.fromKg - sorted[i - 1].toKg <= 1 ? band : null;
  }
  return null;
}

export function linearDose(rule: LinearDose, kg: number): number | null {
  if (!(rule.amount > 0) || !(rule.perKg > 0) || !(kg > 0)) return null;
  let dose = kg / rule.perKg * rule.amount;
  if (rule.rounding === 'Whole') dose = Math.ceil(dose);
  else if (rule.rounding === 'Half') dose = Math.ceil(dose * 2) / 2;
  else dose = Math.round(dose * 100) / 100;
  if (rule.min != null && dose < rule.min) dose = rule.min;
  if (rule.max != null && dose > rule.max) dose = rule.max;
  return dose;
}

/** The dose an item's leaflet plan gives an animal of `kg` (null = out of range / not set). */
export function medicineDose(info: MedicineInfo | null | undefined, kg: number): number | null {
  if (!info?.doseMethod) return null;
  switch (info.doseMethod) {
    case 'Fixed': return info.doseFixedAmount ?? null;
    case 'Linear': return linearDose({
      amount: info.doseAmount ?? 0, perKg: info.dosePerKg ?? 0, rounding: info.doseRounding,
      min: info.doseMin, max: info.doseMax,
    }, kg);
    case 'WeightBands': return findBand(info.doseBands ?? [], kg)?.amount ?? null;
    default: return null;
  }
}

export function hasDosePlan(info: MedicineInfo | null | undefined): boolean {
  return !!info?.doseMethod;
}

export function hasWithdrawal(info: MedicineInfo | null | undefined): boolean {
  return info?.meatWithdrawalDays != null || info?.milkWithdrawalDays != null;
}

const FRACTIONS: Record<string, string> = { '0.25': '¼', '0.5': '½', '0.75': '¾', '0.33': '⅓', '0.67': '⅔' };

/** "2", "½", "1½", "2.4" — doses read the way the leaflet prints them. */
export function formatDoseAmount(amount: number, locale = 'en-US'): string {
  const whole = Math.floor(amount);
  const fraction = Math.round((amount - whole) * 100) / 100;
  const symbol = FRACTIONS[String(fraction)];
  const n = (v: number) => new Intl.NumberFormat(locale, { maximumFractionDigits: 2 }).format(v);
  if (symbol) return whole > 0 ? `${n(whole)}${symbol}` : symbol;
  return n(amount);
}
