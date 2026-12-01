import { Component, HostListener, ViewChild, ElementRef, inject, signal, computed, ChangeDetectionStrategy, OnInit, DestroyRef } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule, ReactiveFormsModule, FormControl } from '@angular/forms';
import { Router } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { AnimalService } from '../../../features/livestock/services/animal.service';
import { InventoryService } from '../../../features/inventory/services/inventory.service';
import { WorkingContextService } from '../../../core/services/working-context.service';
import { debounceTime, distinctUntilChanged, switchMap, catchError, map, filter, tap } from 'rxjs/operators';
import { of, forkJoin } from 'rxjs';
import { AnimalListItemDto } from '../../../features/livestock/models/animal.models';
import { InventoryItem } from '../../../features/inventory/models/inventory.models';
import { I18nService } from '../../../core/i18n/i18n.service';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';

interface SearchResultGroup {
  name: string;
  items: { id: string, title: string, subtitle: string, icon: string, route: string }[];
}

@Component({
  selector: 'app-global-search',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, MatIconModule, TranslatePipe],
  template: `
    <div class="relative w-full group" (clickOutside)="close()">
      <div class="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
        <mat-icon class="!text-[18px] !w-[18px] !h-[18px] text-gray-400 dark:text-gray-500 group-focus-within:text-primary-500 transition-colors" aria-hidden="true">search</mat-icon>
      </div>
      <input #searchInput type="text" [formControl]="searchControl" [placeholder]="'Search everywhere...' | t"
             [attr.aria-label]="'Search everywhere...' | t" [attr.aria-keyshortcuts]="isMac ? 'Meta+K' : 'Control+K'"
             (focus)="isOpen.set(true)"
             class="search-input block w-full h-9 pl-10 pr-20 rounded-full border border-gray-200 dark:border-gray-700 bg-gray-50 dark:bg-white/5 text-[13px] text-gray-900 dark:text-white placeholder-gray-400 dark:placeholder-gray-500 outline-none hover:border-primary-200 dark:hover:border-primary-800 focus:bg-white dark:focus:bg-gray-800 focus:border-primary-400 focus:ring-4 focus:ring-primary-500/10 transition-all duration-200">

      <div class="absolute inset-y-0 right-0 pr-2 flex items-center pointer-events-none">
        <span *ngIf="isLoading()" class="mr-1 flex">
          <mat-icon class="animate-spin text-primary-500 !text-[16px] !w-[16px] !h-[16px]">autorenew</mat-icon>
        </span>
        <kbd *ngIf="!isLoading()" class="inline-flex items-center gap-0.5 h-6 px-2 rounded-full bg-white dark:bg-gray-800 ring-1 ring-gray-200 dark:ring-gray-700 text-[11px] font-semibold font-sans text-gray-500 dark:text-gray-400 shadow-sm group-focus-within:opacity-0 transition-opacity">{{ isMac ? '⌘' : 'Ctrl' }} K</kbd>
      </div>

      <!-- Dropdown Results -->
      <div *ngIf="isOpen() && (hasResults() || isLoading() || searchControl.value)" 
           class="search-panel absolute top-full left-0 right-0 mt-2 bg-white dark:bg-gray-800 rounded-2xl shadow-2xl border border-gray-100 dark:border-gray-700 max-h-96 overflow-y-auto z-50">
        
        <div *ngIf="isLoading()" class="p-4 text-center text-sm text-gray-500 dark:text-gray-400">
          {{ 'Searching...' | t }}
        </div>

        <div *ngIf="!isLoading() && !hasResults() && searchControl.value" class="p-4 text-center text-sm text-gray-500 dark:text-gray-400">
          {{ 'No results found for "{term}"' | t: { term: searchControl.value } }}
        </div>

        <ng-container *ngIf="!isLoading() && hasResults()">
          <div *ngFor="let group of results()" class="py-2">
            <h3 class="px-4 py-1 text-xs font-semibold text-gray-400 dark:text-gray-500 uppercase tracking-wider">{{ group.name | t }}</h3>
            <ul>
              <li *ngFor="let item of group.items">
                <a (click)="navigate(item.route)" class="flex items-center gap-3 px-4 py-2 hover:bg-gray-50 dark:hover:bg-gray-700/50 cursor-pointer transition-colors">
                  <div class="flex-shrink-0 w-8 h-8 bg-gray-100 dark:bg-gray-900 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400">
                    <mat-icon class="!text-[18px] !w-[18px] !h-[18px]">{{ item.icon }}</mat-icon>
                  </div>
                  <div class="min-w-0 flex-1">
                    <p class="text-sm font-medium text-gray-900 dark:text-white truncate">{{ item.title }}</p>
                    <p class="text-xs text-gray-500 dark:text-gray-400 truncate">{{ item.subtitle }}</p>
                  </div>
                </a>
              </li>
            </ul>
          </div>
        </ng-container>

      </div>
    </div>
  `
})
export class GlobalSearchComponent implements OnInit {
  @ViewChild('searchInput') searchInput!: ElementRef<HTMLInputElement>;
  
  private readonly router = inject(Router);
  private readonly animalSvc = inject(AnimalService);
  private readonly inventorySvc = inject(InventoryService);
  private readonly contextService = inject(WorkingContextService);
  private readonly i18n = inject(I18nService);

  readonly searchControl = new FormControl('');
  readonly isOpen = signal(false);
  readonly isLoading = signal(false);
  readonly results = signal<SearchResultGroup[]>([]);
  readonly hasResults = computed(() => this.results().length > 0);

  /** Mac shows ⌘K; Windows / Linux / phones show Ctrl K (both shortcuts work everywhere). */
  readonly isMac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/i.test(navigator.platform || navigator.userAgent);

  @HostListener('window:keydown', ['$event'])
  handleKeyboardEvent(event: KeyboardEvent) {
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      if (this.searchInput && this.searchInput.nativeElement) {
        this.searchInput.nativeElement.focus();
      }
    }
    if (event.key === 'Escape' && this.isOpen()) {
      this.close();
    }
  }

  @HostListener('document:click', ['$event'])
  clickout(event: Event) {
    if (this.searchInput && this.searchInput.nativeElement && this.searchInput.nativeElement.parentElement) {
      if (!this.searchInput.nativeElement.parentElement.contains(event.target as Node)) {
        this.close();
      }
    }
  }

  private readonly destroyRef = inject(DestroyRef);

  ngOnInit() {
    this.searchControl.valueChanges.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      tap(() => {
        this.isLoading.set(true);
        if (!this.searchControl.value) {
          this.results.set([]);
          this.isLoading.set(false);
        }
      }),
      filter(val => !!val),
      switchMap(term => {
        const currentFarmId = this.contextService.currentFarmValue?.id ?? '';

        if (!currentFarmId) return of([]);

        const animals$ = this.animalSvc.getList({ search: term!, farmId: currentFarmId, pageSize: 5 }).pipe(
          map(res => res.items),
          catchError(() => of([]))
        );

        const inventory$ = this.inventorySvc.getItems({ search: term!, farmId: currentFarmId, pageSize: 5 }).pipe(
          map(res => res.items),
          catchError(() => of([]))
        );

        return forkJoin({ animals: animals$, inventory: inventory$ });
      }),
      takeUntilDestroyed(this.destroyRef)
    ).subscribe((data: any) => {
      if (!data) return;
      
      const groups: SearchResultGroup[] = [];
      
      if (data.animals && data.animals.length > 0) {
        groups.push({
          name: 'Animals',
          items: data.animals.map((a: AnimalListItemDto) => ({
            id: a.id,
            title: this.i18n.t('Tag: {tag}', { tag: a.tagId }),
            // Global search keeps all animals (incl. Sold/Dead) but always shows the status.
            subtitle: `${this.i18n.t(a.species)} - ${a.breedName} · ${this.i18n.t(a.status)}`,
            icon: 'pets',
            route: `/livestock/${a.id}`
          }))
        });
      }

      if (data.inventory && data.inventory.length > 0) {
        groups.push({
          name: 'Inventory',
          items: data.inventory.map((i: InventoryItem) => ({
            id: i.id,
            title: i.name,
            subtitle: this.i18n.t('Category: {category}', { category: this.i18n.t(i.category) }),
            icon: 'inventory_2',
            // There is no item detail page: open the item list filtered to this item.
            route: `/inventory/items?search=${encodeURIComponent(i.name)}`
          }))
        });
      }

      this.results.set(groups);
      this.isLoading.set(false);
      this.isOpen.set(true);
    });
  }

  navigate(route: string) {
    this.router.navigateByUrl(route);
    this.close();
  }

  close() {
    this.isOpen.set(false);
  }
}
