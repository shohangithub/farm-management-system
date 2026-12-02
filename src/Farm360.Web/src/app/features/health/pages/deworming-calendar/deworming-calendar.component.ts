import { CanPipe } from '../../../../shared/pipes/can.pipe';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import { Component, inject, ChangeDetectionStrategy, signal, computed, ViewChild, ElementRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { HealthService } from '../../services/health.service';
import { DewormingCalendarDto } from '../../models/health.models';
import { PageHeaderComponent } from '../../../../shared/components/page-header/page-header.component';
import { EmptyStateComponent } from '../../../../shared/components/empty-state/empty-state.component';
import { LoadingComponent } from '../../../../shared/components/loading/loading.component';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { switchMap, catchError, tap } from 'rxjs/operators';
import { of } from 'rxjs';
import { WorkingContextService } from '../../../../core/services/working-context.service';
import { MatDialog } from '@angular/material/dialog';
import { CreateProtocolDialogComponent } from '../../components/dialogs/create-protocol-dialog/create-protocol-dialog.component';
import { AssignProtocolDialog } from '../../components/dialogs/assign-protocol-dialog/assign-protocol-dialog.component';
import { VaccinationProtocolDto } from '../../models/health.models';
import { PdfExportService } from '../../../../shared/services/pdf-export.service';
import { toLocalIsoDate } from '../../../../shared/utils/local-date';
import { ErrorStateComponent } from '../../../../shared/components/error-state/error-state.component';
import { parseApiError } from '../../../../core/utils/error-parser';
import { NotificationService } from '../../../../shared/services/notification.service';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
import { I18nService } from '../../../../core/i18n/i18n.service';

import { HealthNavComponent } from '../../components/health-nav/health-nav.component';
import { AdministerDoseDialogComponent, doseLabel } from '../../components/dialogs/administer-dose-dialog/administer-dose-dialog.component';

@Component({
  selector: 'app-deworming-calendar',
  standalone: true,
  imports: [HasPermissionDirective, CanPipe, ErrorStateComponent, CommonModule, MatIconModule, PageHeaderComponent, EmptyStateComponent, LoadingComponent, TranslatePipe, HealthNavComponent],
  template: `
<app-page-header
  [title]="'Deworming Calendar' | t"
  [description]="'Deworming doses coming up, from your deworming protocols.' | t">
  <div actions class="flex flex-wrap items-center gap-2">
    @if (events().length) {
      <button type="button" (click)="exportPdf()" [disabled]="isExporting()"
        class="inline-flex items-center gap-1.5 h-10 px-4 text-sm font-semibold rounded-xl border border-gray-200 dark:border-gray-700 bg-white dark:bg-gray-800 text-gray-700 dark:text-gray-200 hover:bg-gray-50 dark:hover:bg-gray-700 transition-colors disabled:opacity-50">
        <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">{{ isExporting() ? 'hourglass_empty' : 'download' }}</mat-icon>
        {{ (isExporting() ? 'Preparing PDF...' : 'Download PDF') | t }}
      </button>
    }
    <button type="button" *hasPermission="'health.create'" (click)="openScheduleDialog()"
      class="inline-flex items-center gap-1.5 h-10 px-4 text-sm font-semibold rounded-xl bg-primary-600 hover:bg-primary-700 text-white shadow-sm transition-colors">
      <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">add</mat-icon> {{ 'Schedule Deworming' | t }}
    </button>
  </div>
</app-page-header>

<app-health-nav></app-health-nav>

<!-- Deworming protocols: a protocol only fills this calendar once it is applied to animals -->
@if (dewormingProtocols().length) {
  <section class="mb-5 bg-white dark:bg-gray-800/80 rounded-2xl border border-gray-200/70 dark:border-gray-700/60 shadow-sm p-4" aria-labelledby="dw-protocols-heading">
    <div class="flex flex-wrap items-baseline justify-between gap-2">
      <h2 id="dw-protocols-heading" class="m-0 text-sm font-bold text-gray-900 dark:text-white">{{ 'Your deworming protocols' | t }}</h2>
      <p class="m-0 text-xs text-gray-500 dark:text-gray-400">{{ 'Apply a protocol to animals to put its doses on this calendar.' | t }}</p>
    </div>
    <ul class="m-0 mt-3 p-0 list-none grid grid-cols-1 md:grid-cols-2 gap-2">
      @for (p of dewormingProtocols(); track p.id) {
        <li class="flex items-center gap-3 p-3 rounded-xl bg-gray-50 dark:bg-gray-900/30 border border-gray-100 dark:border-gray-700/60">
          <span class="w-9 h-9 shrink-0 rounded-lg flex items-center justify-center bg-amber-50 text-amber-600 dark:bg-amber-500/10 dark:text-amber-300" aria-hidden="true">
            <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">pest_control</mat-icon>
          </span>
          <div class="min-w-0 flex-1">
            <p class="m-0 text-sm font-semibold text-gray-900 dark:text-white truncate">{{ p.title }}</p>
            <p class="m-0 text-xs text-gray-500 dark:text-gray-400">
              {{ (p.steps.length === 1 ? '{n} dose' : '{n} doses') | t: { n: p.steps.length } }}
              @if (repeatDays(p); as d) { · {{ 'repeats every {days} days' | t: { days: d } }} }
            </p>
          </div>
          <button type="button" *hasPermission="'health.create'" (click)="applyProtocol(p)"
            class="shrink-0 inline-flex items-center gap-1.5 h-9 px-3 rounded-xl text-sm font-semibold bg-primary-600 hover:bg-primary-700 text-white shadow-sm">
            <mat-icon class="!text-[17px] !w-[17px] !h-[17px]" aria-hidden="true">group_add</mat-icon> {{ 'Apply to animals' | t }}
          </button>
        </li>
      }
    </ul>
  </section>
}

<div class="relative min-h-[200px]">
  <app-loading *ngIf="isLoading()" [overlay]="true"></app-loading>
  <app-error-state *ngIf="!isLoading() && loadError()" class="block" [message]="loadError()!" (retry)="retryLoad()"></app-error-state>

  <div *ngIf="!isLoading() && !loadError() && events().length === 0">
    <app-empty-state
      icon="event_note"
      [title]="'No deworming planned' | t"
      [description]="(dewormingProtocols().length ? 'Apply one of your deworming protocols above to your animals, and its doses show up here.' : 'Create a deworming protocol, then apply it to your animals.') | t"
      [actionLabel]="('health.create' | can) ? ('Schedule Deworming' | t) : undefined"
      (action)="openScheduleDialog()">
    </app-empty-state>
  </div>

  <div #reportSheet id="dewormingCalendarContainer" *ngIf="!isLoading() && events().length > 0"
       class="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-3 gap-4">
    <div *ngFor="let ev of events()"
         class="bg-white dark:bg-gray-800/80 rounded-2xl border border-gray-200/70 dark:border-gray-700/60 shadow-sm flex flex-col min-w-0">
      <div class="p-4 flex items-start gap-3">
        <div class="w-10 h-10 shrink-0 rounded-xl flex items-center justify-center bg-orange-50 text-orange-600 dark:bg-orange-500/10 dark:text-orange-400">
          <mat-icon class="!w-5 !h-5 !text-[20px]">pest_control</mat-icon>
        </div>
        <div class="min-w-0 flex-1">
          <h3 class="font-semibold text-[15px] leading-snug text-gray-900 dark:text-white break-words">{{ ev.vaccineName }}</h3>
          <p class="mt-0.5 text-xs text-gray-500 dark:text-gray-400 inline-flex items-center gap-1">
            <mat-icon class="!text-[14px] !w-[14px] !h-[14px]">pets</mat-icon>{{ ev.animalTag }}
          </p>
        </div>
        <span class="shrink-0 inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-semibold"
              [ngClass]="{
                'bg-success-50 text-success-700 dark:bg-success-500/10 dark:text-success-300': ev.status === 'Completed' || ev.status === 'Administered',
                'bg-gray-100 text-gray-600 dark:bg-gray-700 dark:text-gray-300': ev.status === 'Scheduled',
                'bg-rose-50 text-rose-700 dark:bg-rose-500/10 dark:text-rose-300': ev.status === 'Overdue' || ev.status === 'Missed'
              }">
          {{ ev.status | t }}
        </span>
      </div>
      <dl class="px-4 pb-4 text-sm space-y-2">
        <div>
          <dt class="text-[11px] font-medium text-gray-500 dark:text-gray-400">{{ 'Date' | t }}</dt>
          <dd class="font-semibold text-gray-900 dark:text-white">{{ (ev.administeredDate || ev.scheduledDate) | date:'mediumDate' }}</dd>
        </div>
        <div *ngIf="doseText(ev) as dose">
          <dt class="text-[11px] font-medium text-gray-500 dark:text-gray-400">{{ 'Dose' | t }}</dt>
          <dd class="font-semibold" [ngClass]="needsManualDose(ev) ? 'text-amber-800 dark:text-amber-300' : 'text-gray-900 dark:text-white'">
            {{ dose }}<span *ngIf="ev.doseWeightEstimated && !needsManualDose(ev)" class="text-[11px] text-amber-700 dark:text-amber-300"> ({{ 'estimated weight' | t }})</span>
          </dd>
        </div>
        <div *ngIf="ev.meatSafeFrom || ev.milkSafeFrom" class="text-xs text-rose-700 dark:text-rose-300">
          <span *ngIf="ev.meatSafeFrom">{{ 'Safe for meat from {date}' | t: { date: (ev.meatSafeFrom | date:'mediumDate') } }}</span>
          <span *ngIf="ev.meatSafeFrom && ev.milkSafeFrom"> · </span>
          <span *ngIf="ev.milkSafeFrom">{{ 'Safe for milk from {date}' | t: { date: (ev.milkSafeFrom | date:'mediumDate') } }}</span>
        </div>
      </dl>
      <div *ngIf="isPending(ev)" class="mt-auto px-4 py-3 border-t border-gray-100 dark:border-gray-700/60 no-print">
        <button type="button" *hasPermission="taskPermissions" (click)="administer(ev)"
          class="w-full inline-flex items-center justify-center gap-1 h-10 px-3 text-[13px] font-semibold rounded-lg border border-primary-200 dark:border-primary-800 text-primary-700 dark:text-primary-300 bg-white dark:bg-gray-800 hover:bg-primary-50 dark:hover:bg-primary-900/30">
          <mat-icon class="!text-[16px] !w-[16px] !h-[16px]">check_circle</mat-icon> {{ 'Give dose' | t }}
        </button>
      </div>
    </div>
  </div>
</div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DewormingCalendarComponent {
  /** Giving a dose: health.edit or the Worker's health.tasks. */
  readonly taskPermissions = ['health.edit', 'health.tasks'];

  isPending(ev: DewormingCalendarDto): boolean {
    return ev.status === 'Scheduled' || ev.status === 'Overdue';
  }

  needsManualDose(ev: DewormingCalendarDto): boolean {
    return this.isPending(ev) && (ev.doseStatus === 'NoWeight' || ev.doseStatus === 'OutOfRange');
  }

  /** "2 টি (ওজন ২০০ কেজি)", or why the dose must be set by hand. */
  doseText(ev: DewormingCalendarDto): string | null {
    if (this.needsManualDose(ev)) return this.i18n.t('Set the dose by hand or weigh the animal');
    return doseLabel(this.i18n, ev.dose, ev.doseUnit, ev.weightBased ? ev.doseWeightKg : null);
  }

  administer(ev: DewormingCalendarDto): void {
    this.dialog.open(AdministerDoseDialogComponent, {
      width: '480px', maxWidth: '95vw',
      data: {
        eventId: ev.eventId, animalId: ev.animalId, animalTag: ev.animalTag, taskName: ev.vaccineName,
        dose: ev.dose, doseUnit: ev.doseUnit, doseWeightKg: ev.doseWeightKg, doseWeightEstimated: ev.doseWeightEstimated,
        doseStatus: ev.doseStatus,
      },
    }).afterClosed().subscribe(done => { if (done) this.refreshTrigger.update(v => v + 1); });
  }

  private readonly notify = inject(NotificationService);
  private healthService = inject(HealthService);
  private contextService = inject(WorkingContextService);
  private pdfExportService = inject(PdfExportService);
  private dialog = inject(MatDialog);
  private readonly i18n = inject(I18nService);
  
  @ViewChild('reportSheet') reportSheet?: ElementRef<HTMLElement>;
  readonly isExporting = signal(false);

  isLoading = signal(true);
  readonly loadError = signal<string | null>(null);

  retryLoad(): void {
    this.refreshTrigger.update(v => v + 1);
  }

  private refreshTrigger = signal(0);
  private currentFarmId = toSignal(this.contextService.currentFarm$, { initialValue: null });

  private fetchParams = computed(() => ({
    farmId: this.currentFarmId()?.id || '',
    refresh: this.refreshTrigger()
  }));

  private eventsResult = toSignal(
    toObservable(this.fetchParams).pipe(
      tap(() => { this.isLoading.set(true); this.loadError.set(null); }),
      switchMap(({ farmId }) => {
        if (!farmId) return of({ items: [], totalCount: 0 });
        return this.healthService.getDewormingCalendar(farmId).pipe(
          catchError(err => {
            this.loadError.set(parseApiError(err, 'Could not load the deworming calendar.'));
            return of({ items: [], totalCount: 0 });
          })
        );
      }),
      tap(() => this.isLoading.set(false))
    ),
    { initialValue: { items: [], totalCount: 0 } }
  );

  events = computed(() => this.eventsResult().items);

  loadEvents() {
    this.refreshTrigger.update(v => v + 1);
  }

  openScheduleDialog() {
    const dialogRef = this.dialog.open(CreateProtocolDialogComponent, { maxWidth: '95vw', disableClose: true,
      width: '800px',
      data: {
        title: 'Deworming: ',
        isDeworming: true,
        lockIsDeworming: true,
        steps: [{
          stepName: 'First Dose',
          targetAgeDays: 0,
          vaccineName: '',
          dosageInstruction: ''
        }]
      }
    });

    dialogRef.afterClosed().subscribe(result => {
      if (!result) return;
      this.loadProtocols();
      // Step 2 straight away: a new protocol fills the calendar only once it is applied to animals.
      if (result.id) {
        this.applyProtocol({ id: result.id, title: result.title } as VaccinationProtocolDto);
      }
    });
  }

  /** Pick animals and a start date for a deworming protocol; the calendar then shows its doses. */
  applyProtocol(protocol: VaccinationProtocolDto): void {
    this.dialog.open(AssignProtocolDialog, { maxWidth: '95vw', width: '720px', disableClose: true, data: { protocol } })
      .afterClosed().subscribe(assigned => {
        if (assigned) this.loadEvents();
      });
  }

  // ── Deworming protocols (shown above the calendar with "Apply to animals") ─────────────────────
  private readonly protocolsTrigger = signal(0);
  private readonly protocolsResult = toSignal(
    toObservable(this.protocolsTrigger).pipe(
      switchMap(() => this.healthService.getVaccinationProtocols({ pageSize: 100 }).pipe(
        catchError(() => of({ items: [] as VaccinationProtocolDto[], totalCount: 0 }))))),
    { initialValue: { items: [] as VaccinationProtocolDto[], totalCount: 0 } });

  readonly dewormingProtocols = computed(() =>
    (this.protocolsResult().items ?? []).filter(p => p.isDeworming && p.isActive !== false));

  loadProtocols(): void { this.protocolsTrigger.update(v => v + 1); }

  repeatDays(p: VaccinationProtocolDto): number | null {
    const d = p.steps.map(s => s.repeatEveryDays).find(x => !!x);
    return d ?? null;
  }

  async exportPdf(): Promise<void> {
    const el = this.reportSheet?.nativeElement;
    if (!el) return;

    const list = this.events() || [];
    const farm = this.contextService.currentFarmValue;
    const org = this.contextService.currentOrgValue;

    this.isExporting.set(true);
    try {
      await this.pdfExportService.exportElement(el, {
        filename: `Farm360_Deworming_Calendar_${toLocalIsoDate()}`,
        orientation: 'landscape',
        header: {
          title: this.i18n.t('Deworming Calendar'),
          subtitle: this.i18n.t('Deworming doses coming up'),
          farmName: farm?.name || this.i18n.t('Primary Farm'),
          orgName: org?.name || 'Farm360',
          currency: 'BDT (৳)',
          metaFields: [
            { label: this.i18n.t('Doses planned'), value: `${list.length}` }
          ]
        },
        showSignatures: true
      });
    } catch (err) {
      this.notify.error(parseApiError(err, 'Could not export the PDF. Please try again.'));
    } finally {
      this.isExporting.set(false);
    }
  }
}
