import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReportCell, ReportColumn, ReportDataSet, ReportLanguage } from '../../models/report.models';

interface RenderDetailCell {
  f: string;
  rowSpan: number;
}

interface RenderBand {
  kind: 'group' | 'detail' | 'subtotal' | 'grandtotal';
  label?: string;
  serial?: number;
  cells?: ReportCell[];
  detailCells?: RenderDetailCell[];
  /** Column index (into the visible columns) that carries the band label. */
  labelAt?: number;
}

/** How many summary figures are headline cards; the rest fold under "More figures". */
const HEADLINE_CARDS = 5;

/**
 * Renders a ReportDataSet as an A4 sheet: the plain question as the heading, 3–5 headline cards,
 * then the table — essential columns first, the detail columns behind "Show more columns" — with
 * jargon explained in a tooltip on the heading and in a footnote.
 *
 * The geometry (210 x 297 mm, 10 mm padding, 8pt dense bordered table, grey header fill,
 * right-aligned numerics) matches the server's QuestPDF document band for band. Cells print the
 * server-formatted string, never a re-formatted value. On a phone the sheet becomes the screen's
 * width, the cards stack, and the table scrolls inside its own box.
 */
@Component({
  selector: 'app-report-paper',
  standalone: true,
  imports: [CommonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sheet" [class.landscape]="isLandscape()">
      <!-- Letterhead -->
      <header class="letterhead" [class.with-logo]="showLogo()">
        @if (showLogo()) {
          <div class="logo-slot">
            <img [src]="data().meta.logoUrl" alt="" class="logo" (error)="failedLogo.set(data().meta.logoUrl ?? null)" />
          </div>
        }
        <div class="centre">
          <div class="org">{{ data().meta.organizationName }}</div>
          @if (data().meta.farmName) {
            <div class="farm">{{ data().meta.farmName }}</div>
          }
          @if (data().meta.contactLine) {
            <div class="contact">{{ data().meta.contactLine }}</div>
          }
          <h1 class="title">{{ heading() }}</h1>
          @if (subHeading(); as formal) {
            <div class="formal">{{ formal }}</div>
          }
          @if (data().meta.subject) {
            <div class="subject">{{ data().meta.subject }}</div>
          }
        </div>
        @if (showLogo()) {
          <div class="logo-slot" aria-hidden="true"></div>
        }
      </header>

      <!-- Headline cards -->
      @if (data().summary; as summary) {
        <section class="summary" [attr.aria-label]="summary.title">
          @if (headline().length) {
            <div class="cards">
              @for (fig of headline(); track $index) {
                <div class="card">
                  <div class="card-label">{{ fig.label }}</div>
                  <div class="card-value" [class.good]="fig.tone === 'good'" [class.bad]="fig.tone === 'bad'">{{ fig.value }}</div>
                </div>
              }
            </div>
          }
          @if (moreFigures().length) {
            <button type="button" class="toggle no-print" (click)="showMoreFigures.set(!showMoreFigures())" [attr.aria-expanded]="showMoreFigures()">
              {{ showMoreFigures() ? t('Hide the other figures', 'বাকি হিসাব লুকান') : t('More figures', 'আরও হিসাব') + ' (' + moreFigures().length + ')' }}
            </button>
            <div class="figures" [class.open]="showMoreFigures()">
              @for (fig of moreFigures(); track $index) {
                <div class="figure">
                  <div class="fig-label">{{ fig.label }}</div>
                  <div class="fig-value" [class.good]="fig.tone === 'good'" [class.bad]="fig.tone === 'bad'">{{ fig.value }}</div>
                </div>
              }
            </div>
          }
          @if (summary.insights.length) {
            <div class="insights">
              @if (summary.insightsTitle) {
                <div class="insights-title">{{ summary.insightsTitle }}</div>
              }
              <ul>
                @for (line of summary.insights; track $index) {
                  <li>{{ line }}</li>
                }
              </ul>
            </div>
          }
        </section>
      }

      <!-- Parameter echo: a printed page without its filters is not evidence -->
      @if (metaFields().length) {
        <div class="params-wrap">
          <table class="params">
            <tbody>
              @for (pair of metaPairs(); track $index) {
                <tr>
                  <td class="k">{{ pair[0].label }}</td>
                  <td class="v">{{ pair[0].value }}</td>
                  <td class="k">{{ pair[1]?.label }}</td>
                  <td class="v">{{ pair[1]?.value }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      @if (!data().rows.length) {
        <p class="empty">{{ data().emptyText || t('Nothing was recorded for these choices yet. Try a longer period or clear a filter, then run it again.', 'এই বাছাইয়ে এখনো কিছু লেখা হয়নি। সময়কাল বাড়িয়ে বা কোনো ফিল্টার সরিয়ে আবার চালান।') }}</p>
      } @else {
        @if (hiddenCount() > 0 || showAllColumns()) {
          <div class="column-bar no-print">
            <button type="button" class="toggle" (click)="showAllColumns.set(!showAllColumns())" [attr.aria-pressed]="showAllColumns()">
              {{ showAllColumns() ? t('Show fewer columns', 'কম কলাম দেখান') : t('Show more columns', 'আরও কলাম দেখান') + ' (' + hiddenCount() + ')' }}
            </button>
            <span class="hint">{{ t('Excel always has every column.', 'Excel-এ সব কলাম থাকে।') }}</span>
          </div>
        }
        <div class="table-scroll" tabindex="0" [attr.aria-label]="t('Report table — scroll sideways for more', 'প্রতিবেদনের টেবিল — আরও দেখতে পাশে সরান')">
          <table class="detail">
            <thead>
              <tr>
                <th class="serial">#</th>
                @for (col of visibleColumns(); track col.field) {
                  <th [class]="'a-' + col.align.toLowerCase()" [attr.title]="hint(col)">
                    {{ header(col) }}@if (hint(col)) {<span class="info" aria-hidden="true">ⓘ</span>}
                  </th>
                }
              </tr>
            </thead>
            <tbody>
              @for (band of bands(); track $index) {
                @switch (band.kind) {
                  @case ('group') {
                    <tr class="group">
                      <td [attr.colspan]="visibleColumns().length + 1">{{ band.label }}</td>
                    </tr>
                  }
                  @case ('detail') {
                    <tr>
                      <td class="serial">{{ band.serial }}</td>
                      @for (cell of band.detailCells; track $index; let i = $index) {
                        @if (cell.rowSpan > 0) {
                          <td [class]="'a-' + visibleColumns()[i].align.toLowerCase()"
                              [class.merged-cell]="cell.rowSpan > 1"
                              [attr.rowspan]="cell.rowSpan > 1 ? cell.rowSpan : null">
                            {{ cell.f }}
                          </td>
                        }
                      }
                    </tr>
                  }
                  @case ('subtotal') {
                    <tr class="subtotal">
                      <td class="serial"></td>
                      @for (col of visibleColumns(); track col.field; let i = $index) {
                        <td [class]="'a-' + col.align.toLowerCase()">
                          {{ i === band.labelAt ? band.label : band.cells?.[i]?.f }}
                        </td>
                      }
                    </tr>
                  }
                  @case ('grandtotal') {
                    <tr class="grandtotal">
                      <td class="serial"></td>
                      @for (col of visibleColumns(); track col.field; let i = $index) {
                        <td [class]="'a-' + col.align.toLowerCase()">
                          {{ i === band.labelAt ? band.label : band.cells?.[i]?.f }}
                        </td>
                      }
                    </tr>
                  }
                }
              }
            </tbody>
          </table>
        </div>
      }

      @if (glossary().length) {
        <section class="words">
          <div class="notes-title">{{ t('Words used in this report', 'এই প্রতিবেদনের শব্দের মানে') }}</div>
          <ul>
            @for (line of glossary(); track $index) {
              <li>{{ line }}</li>
            }
          </ul>
        </section>
      }

      @if (data().notes?.length) {
        <section class="notes">
          <div class="notes-title">{{ t('How to read this report', 'প্রতিবেদনটি যেভাবে পড়বেন') }}</div>
          <ul>
            @for (note of data().notes; track $index) {
              <li>{{ note }}</li>
            }
          </ul>
        </section>
      }

      @if (data().page.showSignatureBlock) {
        <div class="signatures">
          <span>{{ t('Prepared by', 'প্রস্তুতকারী') }}</span><span>{{ t('Checked by', 'যাচাইকারী') }}</span><span>{{ t('Approved by', 'অনুমোদনকারী') }}</span>
        </div>
      }

      <footer class="foot">
        <span>{{ data().meta.reportKey }} · {{ t('run', 'রান') }} {{ shortRunId() }}</span>
        <span>{{ data().totalRowCount }} {{ data().totalRowCount === 1 ? t('row', 'সারি') : t('rows', 'সারি') }}</span>
      </footer>
    </div>
  `,
  styles: [`
    /* A4 geometry. The paper is always white, in both themes — a report is a piece of paper. */
    .sheet {
      width: 210mm; min-height: 297mm; padding: 10mm; margin: 0 auto 16px;
      background: #fff; color: #000; box-sizing: border-box;
      font-family: 'Noto Sans Bengali', Arial, Helvetica, sans-serif;
      font-size: 8pt; line-height: 1.35;
      box-shadow: 0 1px 10px rgba(0,0,0,.18);
      -webkit-print-color-adjust: exact; print-color-adjust: exact;
    }
    .sheet.landscape { width: 297mm; min-height: 210mm; }

    .letterhead { text-align: center; border-bottom: 1px solid #000; padding-bottom: 4px; }
    .letterhead.with-logo { display: flex; align-items: center; gap: 4mm; }
    .letterhead .centre { flex: 1; min-width: 0; }
    .letterhead .logo-slot { width: 24mm; flex: 0 0 24mm; display: flex; align-items: center; }
    .letterhead .logo { max-height: 18mm; max-width: 24mm; object-fit: contain; }
    .letterhead .org { font-size: 13pt; font-weight: 700; }
    .letterhead .farm { font-size: 8pt; }
    .letterhead .contact { font-size: 7.5pt; color: #555; }
    .letterhead .title { font-size: 13pt; font-weight: 700; margin: 5px 0 0; line-height: 1.3; }
    .letterhead .formal { font-size: 8.5pt; font-weight: 600; color: #444; }
    .letterhead .subject { font-size: 8pt; color: #555; }

    table { width: 100%; border-collapse: collapse; }

    .params-wrap { overflow-x: auto; }
    .params { border: 1px solid #000; margin: 8px 0; }
    .params td { border: .5px solid #000; padding: 3px 5px; }
    .params .k { font-weight: 700; background: #f0f0f0; width: 15%; }
    .params .v { width: 35%; }

    .table-scroll { overflow-x: auto; -webkit-overflow-scrolling: touch; }
    .table-scroll:focus-visible { outline: 2px solid #7c3aed; outline-offset: 2px; }
    .detail th, .detail td { border: .5px solid #000; padding: 2.5px 4px; vertical-align: top; }
    .detail th { background: #e8e8e8; font-weight: 700; text-align: left; }
    .detail th[title] { cursor: help; }
    .detail .info { font-weight: 400; color: #6d28d9; margin-left: 2px; font-size: 7pt; }
    .detail .serial { width: 10mm; text-align: center; }
    .detail td.merged-cell { vertical-align: middle; text-align: center; font-weight: 600; background: #fafafa; }
    .a-left { text-align: left; }
    .a-center { text-align: center; }
    .a-right { text-align: right; }

    .group td { background: #f2f2f2; font-weight: 700; }
    .subtotal td { background: #f2f2f2; font-weight: 700; }
    .grandtotal td { background: #f2f2f2; font-weight: 700; border-top: 1.5px solid #000; }

    .empty { text-align: center; padding: 30px 12px; color: #555; font-size: 9.5pt; }

    .summary { margin: 8px 0; break-inside: avoid; }
    .cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(30mm, 1fr)); gap: 6px; }
    .card { border: 1px solid #c4b5fd; background: #faf5ff; border-radius: 6px; padding: 6px 8px; min-width: 0; }
    .card-label { font-size: 7.5pt; color: #4b5563; }
    .card-value { font-size: 12pt; font-weight: 700; overflow-wrap: anywhere; }
    .good { color: #15803d; }
    .bad { color: #b91c1c; }

    .toggle {
      margin: 6px 0 0; padding: 4px 10px; min-height: 32px; font: inherit; font-size: 8pt; font-weight: 600;
      color: #6d28d9; background: #fff; border: 1px solid #c4b5fd; border-radius: 999px; cursor: pointer;
    }
    .toggle:hover { background: #f5f3ff; }
    .toggle:focus-visible { outline: 2px solid #7c3aed; outline-offset: 2px; }

    .figures { display: none; grid-template-columns: repeat(auto-fit, minmax(32mm, 1fr)); border: .5px solid #bbb; margin-top: 6px; }
    .figures.open { display: grid; }
    .figure { border-right: .5px solid #ddd; border-bottom: .5px solid #ddd; padding: 3px 6px; }
    .fig-label { font-size: 7pt; color: #555; }
    .fig-value { font-size: 9pt; font-weight: 700; }
    .insights { padding: 6px 2px 0; }
    .insights-title { font-weight: 700; margin-bottom: 2px; }
    .insights ul { margin: 0; padding-left: 14px; }
    .insights li { margin: 1px 0; }

    .column-bar { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin: 4px 0 6px; }
    .column-bar .toggle { margin: 0; }
    .column-bar .hint { font-size: 7.5pt; color: #6b7280; }

    .words { margin-top: 8px; font-size: 7.5pt; color: #333; break-inside: avoid; }
    .words ul { margin: 0; padding-left: 14px; }
    .notes { margin-top: 8px; border: 0.5pt solid #999; padding: 5px 8px; font-size: 7.5pt; color: #333; break-inside: avoid; }
    .notes-title { font-weight: 700; font-size: 8pt; margin-bottom: 2px; color: #000; }
    .notes ul { margin: 0; padding-left: 14px; }
    .notes li { margin: 1px 0; }
    .signatures {
      display: flex; justify-content: space-between; margin-top: 18mm; gap: 12mm;
    }
    .signatures span {
      flex: 1; border-top: .5px solid #000; padding-top: 3px;
      text-align: center; font-size: 7pt;
    }

    .foot {
      display: flex; justify-content: space-between; gap: 8px; flex-wrap: wrap;
      margin-top: 10px; padding-top: 3px; border-top: .5px solid #000;
      font-size: 7pt; color: #666;
    }

    /* Phone and small tablet: the sheet becomes the screen, the cards stack two by two and the
       table scrolls sideways inside its own box instead of pushing the page wider. */
    @media screen and (max-width: 900px) {
      .sheet, .sheet.landscape { width: 100%; min-height: 0; padding: 12px; box-shadow: 0 1px 4px rgba(0,0,0,.12); font-size: 9pt; }
      .letterhead.with-logo { flex-wrap: wrap; justify-content: center; }
      .letterhead .logo-slot { width: auto; flex: 0 0 auto; }
      .letterhead .title { font-size: 14pt; }
      .cards { grid-template-columns: repeat(2, minmax(0, 1fr)); }
      .card-value { font-size: 12pt; }
      .params td { padding: 3px 4px; }
      .params .k { width: auto; }
      .detail { font-size: 8.5pt; }
      .detail th, .detail td { white-space: nowrap; }
      .signatures { gap: 6mm; margin-top: 12mm; }
    }

    @media print {
      .sheet { box-shadow: none; margin: 0; }
      .no-print { display: none !important; }
      .figures { display: grid; }
      .table-scroll { overflow: visible; }
      .detail thead { display: table-header-group; }
      .detail tr { page-break-inside: avoid; }
    }
  `],
})
export class ReportPaperComponent {
  readonly data = input.required<ReportDataSet>();
  readonly language = input<ReportLanguage>('en');

  /** The detail ("more") columns are folded away until the reader asks for them. */
  protected readonly showAllColumns = signal(false);
  protected readonly showMoreFigures = signal(false);

  protected readonly isLandscape = computed(() => this.data().page.orientation === 'Landscape');

  /** A logo URL that failed to load: the letterhead falls back to text only rather than a broken image. */
  protected readonly failedLogo = signal<string | null>(null);

  protected readonly showLogo = computed(() => {
    const url = this.data().meta.logoUrl;
    return !!url && url !== this.failedLogo();
  });

  /** The plain question leads; the formal name sits under it. */
  protected readonly heading = computed(() => this.data().heading || this.data().question || this.data().title);
  protected readonly subHeading = computed(() => {
    const d = this.data();
    const formal = d.subHeading ?? (d.question && d.question !== d.title ? d.title : null);
    return formal && formal !== this.heading() ? formal : null;
  });

  protected readonly headline = computed(() => (this.data().summary?.figures ?? []).slice(0, HEADLINE_CARDS));
  protected readonly moreFigures = computed(() => (this.data().summary?.figures ?? []).slice(HEADLINE_CARDS));
  protected readonly glossary = computed(() => this.data().glossary ?? []);

  /** Indices of the columns on screen: every essential column, plus the detail ones when asked. */
  private readonly visibleIndices = computed(() => {
    const cols = this.data().columns;
    const all = this.showAllColumns();
    const visible = cols.map((c, i) => ({ c, i })).filter(x => all || !x.c.secondary).map(x => x.i);
    return visible.length ? visible : cols.map((_, i) => i);
  });

  protected readonly visibleColumns = computed(() => this.visibleIndices().map(i => this.data().columns[i]));
  protected readonly hiddenCount = computed(() => this.data().columns.filter(c => c.secondary).length);

  protected readonly metaFields = computed(() => this.data().meta.parameters ?? []);

  /** Two label/value pairs per row, matching the server's parameter box. */
  protected readonly metaPairs = computed(() => {
    const meta = this.data().meta;
    const fields = [
      ...this.metaFields(),
      { label: this.t('Generated by', 'প্রস্তুতকারী'), value: meta.generatedByName },
      // The server formats this in the farm's zone ("16-Nov-2026 14:05 BST (UTC+6)"), so the
      // screen, the PDF and the spreadsheet all print the same local time.
      { label: this.t('Generated at', 'প্রস্তুতের সময়'), value: meta.generatedAtDisplay ?? meta.generatedAtLocal ?? this.utcStamp(meta.generatedAtUtc) },
    ];

    const pairs: (typeof fields)[] = [];
    for (let i = 0; i < fields.length; i += 2) {
      pairs.push(fields.slice(i, i + 2));
    }
    return pairs;
  });

  protected readonly shortRunId = computed(() => (this.data().meta.runId ?? '').replace(/-/g, '').slice(0, 8));

  /**
   * Flattens rows into display bands, inserting a group header when the key changes and a
   * sub-total after each group — the same sequence the PDF renderer emits, so the two agree.
   * Only the visible columns' cells are carried.
   */
  protected readonly bands = computed<RenderBand[]>(() => {
    const data = this.data();
    const visible = this.visibleIndices();
    const pick = (cells: ReportCell[] | undefined): ReportCell[] => visible.map(i => cells?.[i] ?? { v: null, f: '' });
    const out: RenderBand[] = [];
    const printed = new Set<string>();
    let currentGroup: string | null = null;
    let serial = 0;

    const currentDetailBlock: RenderBand[] = [];

    const flushDetailBlock = () => {
      if (currentDetailBlock.length === 0) return;
      const numCols = visible.length;
      for (const b of currentDetailBlock) {
        b.detailCells = new Array(numCols);
      }

      for (let c = 0; c < numCols; c++) {
        const isMerge = !!data.columns[visible[c]].mergeRepeating;
        if (!isMerge) {
          for (const b of currentDetailBlock) {
            b.detailCells![c] = { f: b.cells?.[c]?.f ?? '', rowSpan: 1 };
          }
        } else {
          let start = 0;
          while (start < currentDetailBlock.length) {
            const val = currentDetailBlock[start].cells?.[c]?.f ?? '';
            let end = start + 1;
            while (end < currentDetailBlock.length && (currentDetailBlock[end].cells?.[c]?.f ?? '') === val) {
              end++;
            }
            const span = end - start;
            currentDetailBlock[start].detailCells![c] = { f: val, rowSpan: span };
            for (let k = start + 1; k < end; k++) {
              currentDetailBlock[k].detailCells![c] = { f: val, rowSpan: 0 };
            }
            start = end;
          }
        }
      }
      currentDetailBlock.length = 0;
    };

    const pushSubtotal = (key: string) => {
      flushDetailBlock();
      if (printed.has(key)) {
        return;
      }
      printed.add(key);
      const group = data.groups.find(g => g.groupKey === key);
      // A group with nothing to total (a statement section, a status list) gets no empty band.
      if (group && group.totals.some(c => c.v !== null && c.v !== undefined)) {
        const cells = pick(group.totals);
        out.push({
          kind: 'subtotal',
          label: `${this.t('Sub-total', 'উপ-মোট')} — ${group.groupLabel} (${group.rowCount})`,
          cells,
          labelAt: this.firstEmpty(cells),
        });
      }
    };

    for (const row of data.rows) {
      if (row.groupKey && row.groupKey !== currentGroup) {
        if (currentGroup) {
          pushSubtotal(currentGroup);
        } else {
          flushDetailBlock();
        }
        currentGroup = row.groupKey;
        const group = data.groups.find(g => g.groupKey === row.groupKey);
        out.push({ kind: 'group', label: group?.groupLabel ?? row.groupKey });
      }

      const band: RenderBand = { kind: 'detail', serial: ++serial, cells: pick(row.cells) };
      out.push(band);
      currentDetailBlock.push(band);
    }

    flushDetailBlock();

    if (currentGroup) {
      pushSubtotal(currentGroup);
    }

    if (data.hasGrandTotals) {
      const caption = data.grandTotalCaption ?? data.grandTotalLabel ?? this.t('Grand total', 'সর্বমোট');
      const cells = pick(data.grandTotals);
      out.push({
        kind: 'grandtotal',
        label: `${caption} (${data.totalRowCount} ${this.t('rows', 'সারি')})`,
        cells,
        labelAt: this.firstEmpty(cells),
      });
    }

    return out;
  });

  protected header(col: ReportColumn): string {
    return this.language() === 'bn' && col.header.bn ? col.header.bn : col.header.en;
  }

  /** The plain explanation of a heading's jargon, in the report's language. */
  protected hint(col: ReportColumn): string | null {
    const h = col.hint;
    if (!h) return null;
    return (this.language() === 'bn' && h.bn ? h.bn : h.en) || null;
  }

  protected t(en: string, bn: string): string {
    return this.language() === 'bn' ? bn : en;
  }

  /** The label goes in the first column without a figure, so it never covers a total. */
  private firstEmpty(cells: ReportCell[]): number {
    const index = cells.findIndex(c => !c?.f);
    return index < 0 ? 0 : index;
  }

  /** Fallback for datasets from an older server: explicit about being UTC. */
  private utcStamp(iso: string): string {
    const d = new Date(iso);
    return isNaN(d.getTime()) ? iso : d.toISOString().slice(0, 16).replace('T', ' ') + ' UTC';
  }
}
