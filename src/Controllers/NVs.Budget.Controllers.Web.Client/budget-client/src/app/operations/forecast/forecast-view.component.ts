import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TuiButton, TuiCheckbox, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { TuiChevron, TuiDataListWrapper, TuiSelect } from '@taiga-ui/kit';
import { NotificationService } from '../shared/notification.service';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { DateFormatPipe } from '../shared/pipes/date-format.pipe';
import { CurrencyFormatPipe } from '../shared/pipes/currency-format.pipe';
import { ExamplesSectionComponent } from '../shared/components/examples-section/examples-section.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { BudgetApiService } from '../../budget/budget-api.service';
import type { LogbookCriteriaResponse } from '../../budget/models';
import { calendarDateToUtcExclusiveEnd, calendarDateToUtcStart } from '../../shared/date-api.utils';
import { ForecastApiService } from './forecast-api.service';
import { ForecastCellResponse, ForecastResponse, ForecastRowResponse, MoneyResponse, NamedRangeResponse } from './models';
import { ForecastExpectationsEditorComponent, CriterionTarget } from './forecast-expectations-editor.component';

/** View parameters captured when saving a snapshot of the current forecast screen. */
export interface SnapshotViewFilters {
  from?: string;
  till?: string;
  cronExpression?: string;
  logbookCriteria?: string;
  outputCurrency?: string;
}

/** A criteria tree row flattened for the matrix table. */
interface ForecastViewRow {
  description: string;
  note: string | null;
  path: string;
  level: number;
  cells: ForecastCellResponse[];
  hasChildren: boolean;
  children: ForecastViewRow[];
}

/**
 * Forecast screen: expected amounts (expectations) side by side with actual
 * operations per criteria row and cron-generated range.
 */
@Component({
  selector: 'app-forecast-view',
  standalone: true,
  imports: [
    FormsModule,
    TuiButton,
    TuiLoader,
    TuiTitle,
    TuiInput,
    TuiLabel,
    TuiCheckbox,
    TuiChevron,
    TuiDataListWrapper,
    TuiSelect,
    ExamplesSectionComponent,
    ForecastExpectationsEditorComponent,
    RouterLink,
    DateFormatPipe,
    CurrencyFormatPipe,
    TranslatePipe
  ],
  templateUrl: './forecast-view.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./forecast-view.component.less']
})
export class ForecastViewComponent {
  budgetId!: string;
  isLoading = signal(false);
  forecast = signal<ForecastResponse | null>(null);
  /** Gates the red mismatch accent; the success tint is always shown. */
  readonly highlightMismatch = signal(true);

  readonly items: string[] = ['RUB', 'USD', 'EUR'];

  fromDate: string = '';
  tillDate: string = '';
  cronExpression = '';
  outputCurrency = this.items[0];
  selectedLogbookCriteria = '';
  availableLogbookCriteria = signal<string[]>([]);
  /** Every criterion of every logbook criteria tree (nested included), as expectation targets. */
  readonly criteriaTargets = signal<CriterionTarget[]>([]);
  useDatePresets = true;
  useCronPresets = true;
  selectedDatePreset: 'lastYear' | 'currentYear' | 'lastMonth' | 'currentMonth' | null = 'currentYear';
  selectedCronPreset: 'monthly' | 'yearly' | null = 'monthly';
  showFilters = true;

  ranges = signal<NamedRangeResponse[]>([]);
  rows = signal<ForecastViewRow[]>([]);
  private criteriaTree: ForecastViewRow[] = [];
  expandedRows = new Set<string>();

  readonly cronExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.cronDaily'), code: '0 0 * * *' },
    { label: this.i18n.translate('examples.cronWeeklyMondays'), code: '0 0 * * 1' },
    { label: this.i18n.translate('examples.cronMonthly'), code: '0 0 1 * *' },
    { label: this.i18n.translate('examples.cronBiWeekly'), code: '0 0 1,15 * *' },
    { label: this.i18n.translate('examples.cronQuarterly'), code: '0 0 1 1,4,7,10 *' }
  ]);

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private forecastApi: ForecastApiService,
    private budgetApi: BudgetApiService,
    private notificationService: NotificationService,
    private i18n: I18nService
  ) {
    this.setDateRange('currentYear');
    this.setCronPreset('monthly');
  }

  ngOnInit(): void {
    this.budgetId = this.route.snapshot.params['budgetId'];

    // Restore filter parameters from query params if present
    const queryParams = this.route.snapshot.queryParams;
    if (queryParams['from']) {
      this.fromDate = queryParams['from'];
      this.selectedDatePreset = null;
    }
    if (queryParams['till']) {
      this.tillDate = queryParams['till'];
    }
    if (queryParams['cronExpression']) {
      this.cronExpression = queryParams['cronExpression'];
      this.selectedCronPreset = null;
      this.useCronPresets = false;
    }
    if (queryParams['logbookCriteria']) {
      this.selectedLogbookCriteria = queryParams['logbookCriteria'];
    }
    if (queryParams['outputCurrency']) {
      this.outputCurrency = queryParams['outputCurrency'];
    }

    this.loadBudgetCriterias();
  }

  /** Current view parameters, in the shape the snapshots panel needs for saving. */
  get currentFilters(): SnapshotViewFilters {
    return {
      from: this.fromDate ? calendarDateToUtcStart(this.fromDate).toISOString() : undefined,
      till: this.tillDate ? calendarDateToUtcExclusiveEnd(this.tillDate).toISOString() : undefined,
      cronExpression: this.cronExpression || undefined,
      logbookCriteria: this.selectedLogbookCriteria || undefined,
      outputCurrency: this.outputCurrency || undefined
    };
  }

  readonly savingSnapshot = signal(false);
  newSnapshotName = '';

  saveSnapshot(): void {
    const name = this.newSnapshotName.trim();
    if (!name || this.savingSnapshot()) {
      return;
    }

    this.savingSnapshot.set(true);
    this.forecastApi.saveSnapshot(this.budgetId, { name, ...this.currentFilters }).subscribe({
      next: () => {
        this.savingSnapshot.set(false);
        this.newSnapshotName = '';
        this.notificationService.showSuccess(this.i18n.translate('forecastSnapshots.savedSuccess')).subscribe();
      },
      error: error => {
        this.savingSnapshot.set(false);
        const message = this.notificationService.handleError(error, this.i18n.translate('forecastSnapshots.saveFailed'));
        this.notificationService.showError(message).subscribe();
      }
    });
  }

  applyFilters(): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        from: this.fromDate || undefined,
        till: this.tillDate || undefined,
        logbookCriteria: this.selectedLogbookCriteria || undefined,
        cronExpression: this.cronExpression || undefined,
        outputCurrency: this.outputCurrency || undefined
      },
      queryParamsHandling: 'merge'
    });

    this.loadForecast();
  }

  loadForecast(): void {
    this.isLoading.set(true);
    this.forecast.set(null);
    this.ranges.set([]);
    this.rows.set([]);
    this.criteriaTree = [];

    const from = this.fromDate ? calendarDateToUtcStart(this.fromDate) : undefined;
    const till = this.tillDate ? calendarDateToUtcExclusiveEnd(this.tillDate) : undefined;

    this.forecastApi.getForecast(
      this.budgetId,
      from,
      till,
      this.cronExpression || undefined,
      this.selectedLogbookCriteria || undefined,
      this.outputCurrency || undefined
    ).subscribe({
      next: result => {
        this.isLoading.set(false);
        this.forecast.set(result);

        this.ranges.set(result.ranges ?? []);
        this.criteriaTree = this.buildTree(result.rows ?? []);
        this.expandAllRows();
        this.rows.set(this.flattenRows(this.criteriaTree));

        if ((result.warnings ?? []).length > 0) {
          const message = this.i18n.translate('forecastView.loadedWithWarnings', { count: result.warnings.length });
          this.notificationService.showWarning(message).subscribe();
        }
      },
      error: error => {
        this.isLoading.set(false);
        const message = this.notificationService.handleError(error, this.i18n.translate('forecastView.loadFailed'));
        this.notificationService.showError(message).subscribe();
      }
    });
  }

  getCell(row: ForecastViewRow, rangeIndex: number): ForecastCellResponse | undefined {
    return row.cells?.[rangeIndex];
  }

  isMismatched(cell: ForecastCellResponse | undefined): boolean {
    return this.highlightMismatch() && cell?.isMatched === false;
  }

  isMatched(cell: ForecastCellResponse | undefined): boolean {
    return cell?.isMatched === true && cell.expected !== null;
  }

  cellTooltip(cell: ForecastCellResponse): string {
    if (!cell.expected) {
      return '';
    }
    return this.i18n.translate('forecastView.deviationTooltip', {
      expected: this.formatMoney(cell.expected),
      actual: this.formatMoney(cell.actual),
      deviation: this.formatMoney(cell.deviation)
    });
  }

  private formatMoney(money: MoneyResponse | null): string {
    return money ? `${money.value.toFixed(2)} ${money.currencyCode}` : '—';
  }

  private buildTree(rowModels: ForecastRowResponse[]): ForecastViewRow[] {
    return rowModels.map(row => this.buildNode(row, '', 0));
  }

  private buildNode(row: ForecastRowResponse, parentPath: string, level: number): ForecastViewRow {
    const currentPath = parentPath ? `${parentPath}/${row.description}` : row.description;
    const children = (row.children ?? []).map(child => this.buildNode(child, currentPath, level + 1));

    return {
      description: row.description,
      note: row.note ?? null,
      path: currentPath,
      level,
      cells: row.cells ?? [],
      hasChildren: children.length > 0,
      children
    };
  }

  toggleRow(path: string): void {
    if (this.expandedRows.has(path)) {
      this.expandedRows.delete(path);
    } else {
      this.expandedRows.add(path);
    }
    this.rows.set(this.flattenRows(this.criteriaTree));
  }

  isRowExpanded(path: string): boolean {
    return this.expandedRows.has(path);
  }

  isRowVisible(row: ForecastViewRow): boolean {
    if (row.level === 0) {
      return true;
    }

    const pathParts = row.path.split('/');
    for (let i = 1; i < pathParts.length; i++) {
      const parentPath = pathParts.slice(0, i).join('/');
      if (!this.expandedRows.has(parentPath)) {
        return false;
      }
    }
    return true;
  }

  get isAllExpanded(): boolean {
    const expandable = this.getExpandablePaths();
    return expandable.length > 0 && expandable.every(path => this.expandedRows.has(path));
  }

  toggleExpandAll(): void {
    if (this.isAllExpanded) {
      this.expandedRows.clear();
    } else {
      this.expandAllRows();
    }
    this.rows.set(this.flattenRows(this.criteriaTree));
  }

  private expandAllRows(): void {
    this.expandedRows = new Set(this.getExpandablePaths());
  }

  private getExpandablePaths(): string[] {
    const paths: string[] = [];
    const walk = (row: ForecastViewRow) => {
      if (row.hasChildren) {
        paths.push(row.path);
        row.children.forEach(walk);
      }
    };
    this.criteriaTree.forEach(walk);
    return paths;
  }

  private flattenRows(tree: ForecastViewRow[]): ForecastViewRow[] {
    const flattened: ForecastViewRow[] = [];
    for (const root of tree) {
      this.addFlattenedRow(root, flattened);
    }
    return flattened;
  }

  private addFlattenedRow(row: ForecastViewRow, rows: ForecastViewRow[]): void {
    rows.push(row);
    if (!row.hasChildren || !this.expandedRows.has(row.path)) {
      return;
    }
    for (const child of row.children) {
      this.addFlattenedRow(child, rows);
    }
  }

  setDateRange(type: 'currentMonth' | 'lastMonth' | 'currentYear' | 'lastYear'): void {
    const now = new Date();
    let from: Date;
    let till: Date;

    switch (type) {
      case 'currentMonth':
        from = new Date(now.getFullYear(), now.getMonth(), 1);
        till = new Date(now.getFullYear(), now.getMonth() + 1, 0);
        break;
      case 'lastMonth':
        from = new Date(now.getFullYear(), now.getMonth() - 1, 1);
        till = new Date(now.getFullYear(), now.getMonth(), 0);
        break;
      case 'currentYear':
        from = new Date(now.getFullYear(), 0, 1);
        till = new Date(now.getFullYear(), 11, 31);
        break;
      case 'lastYear':
        from = new Date(now.getFullYear() - 1, 0, 1);
        till = new Date(now.getFullYear() - 1, 11, 31);
        break;
    }

    this.fromDate = this.toDateInputValue(from);
    this.tillDate = this.toDateInputValue(till);
    this.selectedDatePreset = type;
  }

  setCronPreset(type: 'monthly' | 'yearly'): void {
    this.cronExpression = type === 'monthly' ? '0 0 1 * *' : '0 0 1 1 *';
    this.selectedCronPreset = type;
  }

  private toDateInputValue(date: Date): string {
    const year = date.getFullYear();
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  }

  hasMetadata(error: any): boolean {
    return error.metadata && Object.keys(error.metadata).length > 0;
  }

  getMetadataKeys(metadata: Record<string, any>): string[] {
    return Object.keys(metadata);
  }

  formatMetadataValue(value: any): string {
    if (value === null || value === undefined) {
      return 'null';
    }
    if (typeof value === 'object') {
      try {
        return JSON.stringify(value, null, 2);
      } catch {
        return String(value);
      }
    }
    return String(value);
  }

  hasNestedReasons(error: any): boolean {
    return error.reasons && error.reasons.length > 0;
  }

  private loadBudgetCriterias(): void {
    this.budgetApi.getBudgetById(this.budgetId).subscribe({
      next: budget => {
        const names = (budget?.logbookCriteria ?? [])
          .map(c => c.description)
          .filter(name => !!name);
        this.availableLogbookCriteria.set(Array.from(new Set(names)));

        if (!this.selectedLogbookCriteria && this.availableLogbookCriteria().length > 0) {
          this.selectedLogbookCriteria = this.availableLogbookCriteria()[0];
        }

        this.criteriaTargets.set(this.buildCriteriaTargets(budget?.logbookCriteria ?? []));

        this.loadForecast();
      },
      error: () => {
        this.availableLogbookCriteria.set([]);
        this.criteriaTargets.set([]);
        this.loadForecast();
      }
    });
  }

  /**
   * Flattens every logbook criteria tree into expectation targets: any node (root or nested)
   * can be targeted - the forecast matches by description. Labels carry the full path so
   * equally named rows from different branches stay distinguishable; descriptions are
   * deduplicated case-insensitively (matching picks the first node anyway).
   */
  private buildCriteriaTargets(roots: LogbookCriteriaResponse[]): CriterionTarget[] {
    const targets: CriterionTarget[] = [];
    const seen = new Set<string>();

    const visit = (node: LogbookCriteriaResponse, path: string[]): void => {
      const description = node.description?.trim();
      if (description) {
        const key = description.toLowerCase();
        if (!seen.has(key)) {
          seen.add(key);
          targets.push({ description, label: [...path, description].join(' — ') });
        }
      }

      for (const child of node.subcriteria ?? []) {
        visit(child, description ? [...path, description] : path);
      }
    };

    for (const root of roots) {
      visit(root, []);
    }

    return targets;
  }
}
