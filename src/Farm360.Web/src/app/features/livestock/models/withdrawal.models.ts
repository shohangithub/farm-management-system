/** One medicine record still inside its withdrawal period. */
export interface WithdrawalRecordDto {
  /** 'treatment' (logged by hand) or 'task' (a protocol / deworming dose given). */
  source: 'treatment' | 'task';
  recordId: string;
  medicine: string;
  givenOn: string;
  lastDoseDate?: string | null;
  ongoing: boolean;
  meatDays: number;
  milkDays: number;
  meatSafeFrom?: string | null;
  milkSafeFrom?: string | null;
}

/** An animal's medicine withdrawal on a day: first day its meat / milk is safe again. */
export interface AnimalWithdrawalDto {
  animalId: string;
  animalTag: string;
  asOf: string;
  meatWithheld: boolean;
  meatSafeFrom?: string | null;
  meatMedicine?: string | null;
  meatUntilTreatmentEnds: boolean;
  milkWithheld: boolean;
  milkSafeFrom?: string | null;
  milkMedicine?: string | null;
  milkUntilTreatmentEnds: boolean;
  records: WithdrawalRecordDto[];
}

/** Meat is not safe on `date` (ISO yyyy-MM-dd). */
export function meatWithheldOn(w: AnimalWithdrawalDto | null | undefined, date: string | null | undefined): boolean {
  if (!w || !w.meatWithheld) return false;
  if (w.meatUntilTreatmentEnds) return true;
  return !!w.meatSafeFrom && !!date && date < w.meatSafeFrom.substring(0, 10);
}
