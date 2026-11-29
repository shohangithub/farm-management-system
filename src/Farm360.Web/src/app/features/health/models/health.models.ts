import { DoseBand, DoseMethod, DoseStatus } from '../utils/dose-plan';
export enum VaccinationStatus {
  Scheduled = 'Scheduled',
  Administered = 'Administered',
  Missed = 'Missed',
  Cancelled = 'Cancelled'
}

export enum TreatmentStatus {
  Ongoing = 'Ongoing',
  Completed = 'Completed',
  Failed = 'Failed',
  Discontinued = 'Discontinued'
}

export enum IncidentSeverity {
  Mild = 'Mild',
  Moderate = 'Moderate',
  Severe = 'Severe',
  Critical = 'Critical'
}

export enum IncidentStatus {
  Reported = 'Reported',
  UnderTreatment = 'UnderTreatment',
  Contained = 'Contained',
  Resolved = 'Resolved'
}

export enum CauseOfDeath {
  Disease = 'Disease',
  Accident = 'Accident',
  NaturalCauses = 'NaturalCauses',
  Unknown = 'Unknown',
  Slaughter = 'Slaughter'
}

export enum VetVisitType {
  RoutineCheckup = 'RoutineCheckup',
  Emergency = 'Emergency',
  VaccinationDrive = 'VaccinationDrive',
  Surgery = 'Surgery'
}

export enum AnimalSpecies {
  Cattle = 'Cattle',
  Sheep = 'Sheep',
  Goat = 'Goat',
  Poultry = 'Poultry'
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface VaccinationProtocolParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface MedicalTreatmentParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  animalId?: string;
  status?: TreatmentStatus;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface DiseaseIncidentParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  status?: IncidentStatus;
  severity?: IncidentSeverity;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface MortalityRecordParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  animalId?: string;
  reason?: string;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

export interface VetVisitParams {
  pageNumber?: number;
  pageSize?: number;
  farmId?: string;
  search?: string;
  sortBy?: string;
  sortDesc?: boolean;
}

/** A medicine/vaccine (optionally taken from stock) or a care task with no medicine. */
export type HealthTaskKind = 'Medicine' | 'CareTask';
/** How a weight-based dose is rounded up. */
export type DoseRounding = 'None' | 'Half' | 'Whole';

export interface VaccinationProtocolStepDto {
  id: string;
  stepName: string;
  targetAgeDays: number;
  vaccineName: string;
  dosageInstruction?: string;
  inventoryItemId?: string;
  dosageQuantity?: number;
  kind?: HealthTaskKind;
  /** Giving (or skipping) it schedules the next one this many days later. */
  repeatEveryDays?: number | null;
  /** Weight-based dose: doseAmount units per dosePerKg kg. */
  doseAmount?: number | null;
  dosePerKg?: number | null;
  doseRounding?: DoseRounding;
  doseMin?: number | null;
  doseMax?: number | null;
  doseUnit?: string | null;
  doseUnitId?: string | null;
  /** 'sell-or-keep' opens the animal's Sell or Keep card. */
  actionLink?: string | null;
  /** Fixed amount | linear by weight | a weight table | the linked medicine's own leaflet plan. */
  doseMethod?: DoseMethod;
  doseBands?: DoseBand[] | null;
  /** Withdrawal set on this step; null = the linked medicine's. */
  meatWithdrawalDays?: number | null;
  milkWithdrawalDays?: number | null;
}

export interface VaccinationProtocolDto {
  id: string;
  title: string;
  targetSpecies: string;
  description?: string;
  isActive: boolean;
  isDeworming: boolean;
  steps: VaccinationProtocolStepDto[];
  /** Starts by itself (from the acquisition date) for every newly registered purchased animal. */
  autoStartForPurchased?: boolean;
  /** Days the programme spans, counting the start day. */
  spanDays?: number;
}

/** A programme that starts automatically for a purchased animal (register step 4). */
export interface AutoStartProgrammeDto {
  id: string;
  title: string;
  taskCount: number;
  spanDays: number;
}

/** One row of "Today's tasks". */
export interface HealthTaskDto {
  eventId: string;
  animalId: string;
  animalTag: string;
  shedId?: string | null;
  shedName?: string | null;
  penName?: string | null;
  taskName: string;
  stepName?: string | null;
  instruction?: string | null;
  kind: HealthTaskKind;
  scheduledDate: string;
  bucket: 'overdue' | 'today' | 'tomorrow';
  daysOverdue: number;
  dose?: number | null;
  doseUnit?: string | null;
  weightBased: boolean;
  doseWeightKg?: number | null;
  doseWeightEstimated: boolean;
  inventoryItemId?: string | null;
  inventoryItemName?: string | null;
  stockAvailable?: number | null;
  stockUnit?: string | null;
  stockShort: boolean;
  needsStockLink: boolean;
  repeatEveryDays?: number | null;
  actionLink?: string | null;
  protocolId?: string | null;
  /** NoWeight / OutOfRange: weigh the animal or set the dose by hand. */
  doseStatus?: DoseStatus;
  doseMethod?: DoseMethod;
  doseTableMinKg?: number | null;
  doseTableMaxKg?: number | null;
  /** The withdrawal giving this dose starts (days; 0 = none). */
  meatWithdrawalDays?: number;
  milkWithdrawalDays?: number;
}

export interface HealthTasksDto {
  today: string;
  items: HealthTaskDto[];
}

export interface VaccinationEventDto {
  id: string;
  animalId: string;
  vaccineName: string;
  batchNumber: string;
  scheduledDate: string;
  administeredDate?: string;
  status: VaccinationStatus;
  notes?: string;
  /** The animal's ear-tag number (sent by the API with each row). */
  animalTag?: string;
  kind?: HealthTaskKind;
  stepName?: string | null;
  dosageQuantity?: number | null;
  doseUnit?: string | null;
  weightBased?: boolean;
  doseWeightKg?: number | null;
  doseWeightEstimated?: boolean;
  repeatEveryDays?: number | null;
  skippedDate?: string | null;
  skipReason?: string | null;
  doseStatus?: DoseStatus;
  doseTableMinKg?: number | null;
  doseTableMaxKg?: number | null;
  inventoryItemId?: string | null;
  /** Once given: the first day the meat / milk is safe again. */
  meatSafeFrom?: string | null;
  milkSafeFrom?: string | null;
  meatWithdrawalDays?: number;
  milkWithdrawalDays?: number;
}

export interface MedicalTreatmentDto {
  id: string;
  animalId: string;
  /** The animal's ear-tag number (sent by the API with each row). */
  animalTag?: string;
  diagnosis: string;
  medicationName: string;
  dosageAmount: number;
  dosageUnit: string;
  milkWithdrawalDays: number;
  meatWithdrawalDays: number;
  startDate: string;
  endDate?: string;
  costBdt: number;
  veterinarianName?: string;
  status: TreatmentStatus;
  notes?: string;
  inventoryItemId?: string;
  consumptionQuantity?: number;
  /** Unit consumptionQuantity is entered in (e.g. "Bottle (10 ml)"); stored in the base unit. */
  consumptionUnitId?: string | null;
}

export interface DiseaseIncidentDto {
  id: string;
  farmId: string;
  shedId?: string;
  diseaseName: string;
  severity: IncidentSeverity;
  incidentDate: string;
  symptoms: string;
  affectedAnimalCount: number;
  status: IncidentStatus;
  notes?: string;
}

export interface MortalityRecordDto {
  id: string;
  animalId: string;
  deathDate: string;
  causeOfDeath: string;
  diseaseName?: string;
  postMortemNotes?: string;
  estimatedEconomicLossBdt?: number;
  diseaseIncidentId?: string;
  recordedByUserId: string;
  /** The animal's ear-tag number (sent by the API with each row). */
  animalTag?: string;
}

export interface VetVisitDto {
  id: string;
  farmId: string;
  vetName: string;
  visitDate: string;
  visitType: string;
  visitTypeId?: number;
  purpose?: string;
  findings?: string;
  recommendations?: string;
  costBdt?: number;
  nextVisitDate?: string;
  createdAt?: string;
}

export interface HealthDashboardDto {
  vaccinationsDueThisWeek: number;
  vaccinationsOverdue: number;
  activeTreatments: number;
  activeDiseaseIncidents: number;
  recentMortalityCount: number;
  monthlyHealthCostBdt: number;
}

export interface AnimalHealthHistoryDto {
  vaccinations: VaccinationEventDto[];
  treatments: MedicalTreatmentDto[];
}

/** Matches the server's DiseaseIncidentDetailDto: only the ids of individually tracked animals are sent. */
export interface DiseaseIncidentDetail extends DiseaseIncidentDto {
  affectedAnimalIds: string[];
}

/** An individually tracked animal on an incident, with display details looked up on the client. */
export interface IncidentAffectedAnimal {
  animalId: string;
  tagNumber: string;
  species?: string;
  breedName?: string;
}

export interface DewormingCalendarDto {
  eventId: string;
  animalId: string;
  animalTag: string;
  vaccineName: string;
  scheduledDate: string;
  status: string;
  dose?: number | null;
  doseUnit?: string | null;
  weightBased?: boolean;
  doseWeightKg?: number | null;
  doseWeightEstimated?: boolean;
  doseStatus?: DoseStatus;
  administeredDate?: string | null;
  meatSafeFrom?: string | null;
  milkSafeFrom?: string | null;
}

export interface MilkWithdrawalDto {
  animalId: string;
  animalTag: string;
  treatmentId: string;
  medicationName: string;
  treatmentStartDate: string;
  milkWithdrawalDays: number;
  safeToMilkDate: string;
  /** The server's name for the days. */
  withdrawalDays?: number;
  /** 'treatment' (logged by hand) or 'task' (a protocol / deworming dose given). */
  source?: 'treatment' | 'task';
  /** A treatment course still running: withheld until it ends. */
  ongoing?: boolean;
}

export type DiseaseIncident = DiseaseIncidentDto;
