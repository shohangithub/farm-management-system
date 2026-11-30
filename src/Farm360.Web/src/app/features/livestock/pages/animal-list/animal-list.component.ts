import { AnimalWithdrawalDto } from '../../models/withdrawal.models';
import { WithdrawalBadgeComponent } from '../../components/withdrawal-badge/withdrawal-badge.component';
import { CanPipe } from '../../../../shared/pipes/can.pipe';
import { HasPermissionDirective } from '../../../../shared/directives/has-permission.directive';
import {
  Component, inject, signal, computed, ChangeDetectionStrategy
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { AnimalService } from '../../services/animal.service';
import { WorkingContextService } from '../../../../core/services/working-context.service';
import {
  AnimalListItemDto, AnimalListParams, AnimalSpecies, AnimalStatus, AnimalSex,
  SPECIES_LABELS, STATUS_LABELS, SEX_LABELS, PagedAnimalListDto, AnimalPresence, isOnFarm
} from '../../models/animal.models';

import { PageHeaderComponent } from '../../../../shared/components/page-header/page-header.component';
import { LoadingComponent } from '../../../../shared/components/loading/loading.component';
import { EmptyStateComponent } from '../../../../shared/components/empty-state/empty-state.component';
import { ConfirmationDialogComponent } from '../../../../shared/components/confirmation-dialog/confirmation-dialog.component';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatButtonModule } from '@angular/material/button';
import { toObservable, toSignal, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { switchMap, catchError, debounceTime, distinctUntilChanged, tap, map } from 'rxjs/operators';
import { SellOrKeepAdvice } from '../../models/sell-or-keep.models';
import { of } from 'rxjs';
import { BatchWeightDialogComponent, BatchWeightDialogData } from '../../components/dialogs/batch-weight-dialog.component';
import { BatchVaccinationDialogComponent, BatchVaccinationDialogData } from '../../components/dialogs/batch-vaccination-dialog.component';
import { RecentlyViewedService } from '../../services/recently-viewed.service';
import { ExportService } from '../../../../shared/services/export.service';
import { PdfExportService } from '../../../../shared/services/pdf-export.service';
import { ReportService } from '../../../reports/services/report.service';
import { formatAnimalAge } from '../../utils/animal-age';

import { toLocalIsoDate } from '../../../../shared/utils/local-date';
import { NotificationService } from '../../../../shared/services/notification.service';
import { parseApiError } from '../../../../core/utils/error-parser';
import { I18nService } from '../../../../core/i18n/i18n.service';
import { TranslatePipe } from '../../../../core/i18n/translate.pipe';
@Component({
  selector: 'app-animal-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [HasPermissionDirective, CanPipe, 
    CommonModule, RouterModule, FormsModule,
    PageHeaderComponent, LoadingComponent, EmptyStateComponent, MatIconModule, MatMenuModule, MatButtonModule, TranslatePipe, WithdrawalBadgeComponent
  ],
  templateUrl: './animal-list.component.html'
})
export class AnimalListComponent {
  private readonly notify = inject(NotificationService);
  private readonly svc = inject(AnimalService);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly contextService = inject(WorkingContextService);
  private readonly recentSvc = inject(RecentlyViewedService);
  private readonly exportSvc = inject(ExportService);
  private readonly pdfService = inject(PdfExportService);
  private readonly reportService = inject(ReportService);
  private readonly i18n = inject(I18nService);

  // ── Signals ──────────────────────────────────────────────────────────────
  readonly isExporting = signal(false);
  readonly recentAnimals = this.recentSvc.recentAnimals;
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly searchTerm = signal('');
  // Default view = animals on the farm (Active/Quarantined). Sold/Dead have left the farm.
  readonly params = signal<AnimalListParams>({ pageNumber: 1, pageSize: 20, presence: 'OnFarm' });
  readonly selectedAnimals = signal<Set<AnimalListItemDto>>(new Set());

  readonly Math = Math;
  readonly AnimalStatus = AnimalStatus;
  readonly AnimalSex = AnimalSex;

  readonly speciesOptions = Object.entries(SPECIES_LABELS).map(([v, l]) => ({ value: v, label: l }));
  readonly statusOptions = Object.entries(STATUS_LABELS).map(([v, l]) => ({ value: v, label: l }));
  readonly sexOptions = Object.entries(SEX_LABELS).map(([v, l]) => ({ value: v, label: l }));

  readonly hasActiveFilters = computed(() => {
    const p = this.params();
    return !!(p.species != null || p.status != null || p.sex != null || p.search || p.presence !== 'OnFarm');
  });

  readonly presenceOptions: { value: AnimalPresence | ''; label: string }[] = [
    { value: 'OnFarm', label: 'On farm' },
    { value: 'LeftFarm', label: 'Left farm (sold / dead)' },
    { value: '', label: 'All animals' },
  ];

  readonly isOnFarm = isOnFarm;

  constructor() {
    // Listen to farm context changes
    this.contextService.currentFarm$.pipe(
      takeUntilDestroyed()
    ).subscribe(farm => {
      this.params.update(p => ({ ...p, farmId: farm?.id || undefined, pageNumber: 1 }));
    });

    // Debounce search input
    toObservable(this.searchTerm).pipe(
      debounceTime(350),
      distinctUntilChanged(),
      takeUntilDestroyed()
    ).subscribe(term => {
      // Only update if it actually changes the search term in params to avoid infinite loops
      // Wait, toObservable(this.searchTerm) is triggered when this.searchTerm.set() is called
      this.params.update(p => ({ ...p, search: term || undefined, pageNumber: 1 }));
    });
  }

  // ── Data ──────────────────────────────────────────────────────────────────
  private fetchParams = computed(() => this.params());
  private refreshTrigger = signal(0);

  private combinedParams = computed(() => ({
    params: this.fetchParams(),
    refresh: this.refreshTrigger()
  }));

  readonly result = toSignal(
    toObservable(this.combinedParams).pipe(
      tap(() => { this.loading.set(true); this.error.set(null); }),
      switchMap(({ params }) => {
        if (!params.farmId) {
          return of({ items: [], totalCount: 0, pageNumber: params.pageNumber ?? 1, pageSize: params.pageSize ?? 20, totalPages: 0, hasPreviousPage: false, hasNextPage: false } as PagedAnimalListDto);
        }
        // A specific status filter overrides the on-farm / left-farm presence filter.
        const query: AnimalListParams = params.status ? { ...params, presence: undefined } : params;
        return this.svc.getList(query).pipe(
          catchError(e => {
            this.error.set(parseApiError(e, this.i18n.t('Could not load animals.')));
            return of(null);
          })
        );
      }),
      tap(() => {
        this.loading.set(false);
        this.selectedAnimals.set(new Set()); // Clear selection on new fetch
      })
    ),
    { initialValue: null }
  );

  refresh(): void { this.refreshTrigger.update(v => v + 1); }

  /**
   * Sell-or-keep verdicts for the whole farm in one call, keyed by animal id, for the card badges.
   * Re-fetched only when the farm changes or the list is refreshed (not on paging or search).
   */
  private readonly sellOrKeepKey = computed(() => `${this.params().farmId ?? ''}|${this.refreshTrigger()}`);
  readonly sellOrKeep = toSignal(
    toObservable(this.sellOrKeepKey).pipe(
      distinctUntilChanged(),
      switchMap(key => {
        const farmId = key.split('|')[0];
        if (!farmId) return of(new Map<string, SellOrKeepAdvice>());
        return this.svc.getFarmSellOrKeep(farmId).pipe(
          map(list => new Map(list.map(a => [a.animalId, a] as const))),
          catchError(() => of(new Map<string, SellOrKeepAdvice>())));
      })
    ),
    { initialValue: new Map<string, SellOrKeepAdvice>() }
  );

  /** Animals whose meat or milk is not safe today (medicine withdrawal), keyed by animal id; same refresh rule. */
  readonly withdrawals = toSignal(
    toObservable(this.sellOrKeepKey).pipe(
      distinctUntilChanged(),
      switchMap(key => {
        const farmId = key.split('|')[0];
        if (!farmId) return of(new Map<string, AnimalWithdrawalDto>());
        return this.svc.getFarmWithdrawals(farmId).pipe(
          map(list => new Map(list.map(w => [w.animalId, w] as const))),
          catchError(() => of(new Map<string, AnimalWithdrawalDto>())));
      })
    ),
    { initialValue: new Map<string, AnimalWithdrawalDto>() }
  );

  /** Badge text and colour for a card; null when there is no advice (left the farm, or not loaded). */
  sellOrKeepBadge(animalId: string): { text: string; params?: Record<string, string | number>; css: string; title: string } | null {
    const a = this.sellOrKeep().get(animalId);
    if (!a) return null;
    const title = this.i18n.isBangla ? a.reasonBn : a.reasonEn;
    switch (a.verdict) {
      case 'SellNow': return { text: 'Sell now', css: 'bg-primary-50 text-primary-800 border-primary-200/70 dark:bg-primary-900/30 dark:text-primary-300 dark:border-primary-800/60', title };
      case 'Keep': return { text: 'Keep ~{days} days', params: { days: a.bestDay ?? 0 }, css: 'bg-gray-50 text-gray-700 border-gray-200 dark:bg-gray-800 dark:text-gray-300 dark:border-gray-700', title };
      case 'LosingMoney': return { text: 'Losing money', css: 'bg-rose-50 text-rose-700 border-rose-200 dark:bg-rose-950/30 dark:text-rose-300 dark:border-rose-900/50', title };
      default: return { text: 'Weigh first', css: 'bg-amber-50 text-amber-800 border-amber-200 dark:bg-amber-950/30 dark:text-amber-300 dark:border-amber-900/50', title };
    }
  }

  /** "Fattening Shed B · B1" for a card; null when the animal has no shed or pen. */
  locationLabel(a: AnimalListItemDto): string | null {
    // The list API sends the shed / pen labels with each row.
    const parts = [a.shedId ? a.shedName : undefined, a.penId ? a.penName : undefined].filter((x): x is string => !!x);
    return parts.length ? parts.join(' · ') : null;
  }

  exportReport(reportKey: string, format: 'pdf' | 'xlsx' | 'csv'): void {
    const farmId = this.contextService.currentFarmValue?.id || this.params().farmId;
    this.isExporting.set(true);

    const params: Record<string, string | null> = {};
    if (farmId) {
      params['farmId'] = farmId;
    }
    if (this.params().batchId) {
      params['batchId'] = this.params().batchId!;
    }

    this.reportService.export(reportKey, format, { parameters: params }).subscribe({
      next: (res) => {
        this.isExporting.set(false);
        if (res.body) {
          const farmName = (this.contextService.currentFarmValue?.name || 'All_Units').replace(/[\s\W]+/g, '_');
          const dateStr = toLocalIsoDate();
          const keyShort = reportKey.split('.').pop() || 'report';
          const defaultName = `Farm360_${keyShort}_${farmName}_${dateStr}.${format}`;
          const fn = this.reportService.fileNameFrom(res.headers, defaultName);
          this.reportService.saveBlob(res.body, fn);
        }
      },
      error: (err) => {
        this.isExporting.set(false);
        console.error('Failed to export report', err);
        this.notify.error(this.i18n.t('Failed to export report. Please try again.'));
      }
    });
  }

  openInReportCenter(reportKey: string = 'livestock.sell-or-keep'): void {
    const farmId = this.contextService.currentFarmValue?.id || this.params().farmId;
    this.router.navigate([`/reports/${reportKey}`], {
      queryParams: farmId ? { farmId } : {}
    });
  }

  exportToCsv(): void {
    this.exportReport('livestock.sell-or-keep', 'csv');
  }

  exportPdf(): void {
    this.exportReport('livestock.sell-or-keep', 'pdf');
  }

  // ── Filters ───────────────────────────────────────────────────────────────
  onSearchChange(term: string): void {
    this.searchTerm.set(term);
  }

  setPresence(event: Event): void {
    const val = (event.target as HTMLSelectElement).value as AnimalPresence | '';
    // Choosing a presence view clears any specific status (status would override it).
    this.params.update(p => ({ ...p, presence: val || undefined, status: undefined, pageNumber: 1 }));
  }

  setFilter(key: keyof AnimalListParams, event: Event): void {
    const val = (event.target as HTMLSelectElement).value;
    this.params.update(p => ({ ...p, [key]: val || undefined, pageNumber: 1 }));
  }

  clearFilters(): void {
    this.searchTerm.set('');
    // Notice how changing searchTerm will also update params due to the observable subscription.
    // However, we want to clear everything else as well.
    // So we manually set params, taking care to preserve the farmId
    const currentFarmId = this.params().farmId;
    this.params.set({ pageNumber: 1, pageSize: 20, farmId: currentFarmId, presence: 'OnFarm' });
  }

  // ── Pagination ─────────────────────────────────────────────────────────────
  prevPage(): void { this.params.update(p => ({ ...p, pageNumber: (p.pageNumber ?? 1) - 1 })); }
  nextPage(): void { this.params.update(p => ({ ...p, pageNumber: (p.pageNumber ?? 1) + 1 })); }

  pageStart = computed(() => {
    const p = this.params();
    return ((p.pageNumber ?? 1) - 1) * (p.pageSize ?? 20) + 1;
  });
  pageEnd = computed(() => {
    const r = this.result();
    if (!r) return 0;
    return Math.min(this.pageStart() + (p => p.pageSize ?? 20)(this.params()) - 1, r.totalCount);
  });

  // ── Display helpers ───────────────────────────────────────────────────────
  speciesLabel(s: AnimalSpecies): string { return this.i18n.t(SPECIES_LABELS[s] ?? '—'); }
  statusLabel(s: AnimalStatus): string { return this.i18n.t(STATUS_LABELS[s] ?? '—'); }
  sexLabel(s: AnimalSex): string { return this.i18n.t(SEX_LABELS[s] ?? '—'); }

  statusClass(status: AnimalStatus): string {
    switch (status) {
      case AnimalStatus.Active: return 'bg-success-50 text-success-700 dark:bg-success-900/20 dark:text-success-400 border border-success-200 dark:border-success-800';
      case AnimalStatus.Quarantined: return 'bg-amber-50 text-amber-700 dark:bg-amber-900/20 dark:text-amber-400 border border-amber-200 dark:border-amber-800';
      case AnimalStatus.Sold: return 'bg-blue-50 text-blue-700 dark:bg-blue-900/20 dark:text-blue-400 border border-blue-200 dark:border-blue-800';
      case AnimalStatus.Dead: return 'bg-red-50 text-red-700 dark:bg-red-900/20 dark:text-red-400 border border-red-200 dark:border-red-800';
      default: return 'bg-gray-50 text-gray-700 dark:bg-gray-900/20 dark:text-gray-400 border border-gray-200 dark:border-gray-800';
    }
  }

  speciesEmoji(s: AnimalSpecies): string {
    return s === AnimalSpecies.Goat ? '🐐' : s === AnimalSpecies.Sheep ? '🐑' : '🐄';
  }

  ageLabel(dob: string): string {
    return formatAnimalAge(dob);
  }

  // ── Actions ───────────────────────────────────────────────────────────────
  onRegister(): void {
    this.router.navigate(['/livestock/register']);
  }

  toggleSelection(animal: AnimalListItemDto, event: Event): void {
    event.stopPropagation();
    // Bulk actions record new facts — only on-farm animals can be selected.
    if (!isOnFarm(animal.status)) return;
    const set = new Set(this.selectedAnimals());
    if (set.has(animal)) {
      set.delete(animal);
    } else {
      set.add(animal);
    }
    this.selectedAnimals.set(set);
  }

  clearSelection(): void {
    this.selectedAnimals.set(new Set());
  }

  openBatchWeightDialog(): void {
    const animals = Array.from(this.selectedAnimals()).filter(a => isOnFarm(a.status));
    if (animals.length === 0) return;

    const dialogRef = this.dialog.open(BatchWeightDialogComponent, { maxWidth: '95vw',
      disableClose: true,
      width: '720px',
      data: { animals } as BatchWeightDialogData
    });

    dialogRef.afterClosed().subscribe(res => {
      if (res) {
        this.clearSelection();
        this.refresh();
      }
    });
  }

  openBatchVaccinationDialog(): void {
    const animals = Array.from(this.selectedAnimals()).filter(a => isOnFarm(a.status));
    if (animals.length === 0) return;

    const dialogRef = this.dialog.open(BatchVaccinationDialogComponent, { maxWidth: '95vw',
      disableClose: true,
      width: '560px',
      data: { animals } as BatchVaccinationDialogData
    });

    dialogRef.afterClosed().subscribe(res => {
      if (res) {
        this.clearSelection();
        this.refresh();
      }
    });
  }

  onDelete(animal: AnimalListItemDto): void {
    const dialogRef = this.dialog.open(ConfirmationDialogComponent, {
      disableClose: true,
      data: {
        title: this.i18n.t('Delete Animal'),
        message: this.i18n.t('Are you sure you want to delete animal {tag}? This action cannot be undone.', { tag: animal.tagId }),
        confirmButtonText: this.i18n.t('Delete'),
        isDestructive: true
      }
    });

    dialogRef.afterClosed().subscribe(res => {
      if (res) {
        this.svc.delete(animal.id).subscribe({
          next: () => this.refresh(),
          error: e => this.notify.error(parseApiError(e, this.i18n.t('Delete failed.'))),
        });
      }
    });
  }
}
