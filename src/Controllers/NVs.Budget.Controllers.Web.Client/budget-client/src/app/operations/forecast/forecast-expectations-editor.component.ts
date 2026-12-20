import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiCheckbox, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { NotificationService } from '../shared/notification.service';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { ExamplesSectionComponent } from '../shared/components/examples-section/examples-section.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { ForecastApiService } from './forecast-api.service';
import { ExpectationModel, NamedRangeResponse } from './models';

/** An expectation target: a logbook criterion (any tree level) with its path for display. */
export interface CriterionTarget {
  description: string;
  label: string;
}

/** One editable cell of the matrix: the expected amount and tolerance for one (row, column). */
export interface SpanCell {
  from: string;
  till: string;
  amount: number | null;
  tolerance: number | null;
}

/** An expectation row of the matrix. */
export interface EditorRow {
  target: string;
  label: string;
  level: number;
  note: string;
  currency: string;
  cells: SpanCell[];
}

/** A tree row for display: either an editable expectation row or a plain criterion. */
export interface DisplayRow {
  description: string;
  label: string;
  level: number;
  row: EditorRow | null;
}

/**
 * Manages the budget expectations as a logbook-like matrix: criteria tree rows x
 * generated span columns, with the expected amount and tolerance typed directly
 * into the cells. Saving replaces the whole expectations list.
 */
@Component({
  selector: 'app-forecast-expectations-editor',
  standalone: true,
  imports: [
    FormsModule,
    TuiButton,
    TuiCheckbox,
    TuiInput,
    TuiLabel,
    TuiLoader,
    TuiTitle,
    ExamplesSectionComponent,
    TranslatePipe
  ],
  templateUrl: './forecast-expectations-editor.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./forecast-expectations-editor.component.less']
})
export class ForecastExpectationsEditorComponent {
  private readonly api = inject(ForecastApiService);
  private readonly notifications = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  readonly budgetId = input.required<string>();
  /** Logbook criteria (including nested ones) that are valid expectation targets. */
  readonly criteriaTargets = input<CriterionTarget[]>([]);
  readonly defaultCurrency = input('RUB');
  /** View window (YYYY-MM-DD) the editor pre-populates its column generator with. */
  readonly initialFrom = input('');
  readonly initialTill = input('');

  readonly isLoading = signal(false);
  readonly saving = signal(false);
  readonly generating = signal(false);
  readonly columns = signal<NamedRangeResponse[]>([]);
  readonly rows = signal<EditorRow[]>([]);

  readonly currencies: string[] = ['RUB', 'USD', 'EUR'];
  windowFrom = '';
  windowTill = '';
  useCronPresets = true;
  selectedCronPreset: 'monthly' | 'yearly' = 'monthly';
  cronExpression = '0 0 1 * *';

  private budgetVersion: string | null = null;

  readonly cronExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.cronDaily'), code: '0 0 * * *' },
    { label: this.i18n.translate('examples.cronWeeklyMondays'), code: '0 0 * * 1' },
    { label: this.i18n.translate('examples.cronMonthly'), code: '0 0 1 * *' },
    { label: this.i18n.translate('examples.cronBiWeekly'), code: '0 0 1,15 * *' },
    { label: this.i18n.translate('examples.cronQuarterly'), code: '0 0 1 1,4,7,10 *' }
  ]);

  /** Tree rows in criteria order; expectations without a matching criterion go last (orphans). */
  readonly displayRows = computed<DisplayRow[]>(() => {
    const rowsByTarget = new Map(this.rows().map(row => [row.target.toLowerCase(), row]));
    const display: DisplayRow[] = [];
    const matched = new Set<string>();

    for (const target of this.criteriaTargets()) {
      const row = rowsByTarget.get(target.description.toLowerCase()) ?? null;
      if (row) {
        matched.add(row.target.toLowerCase());
      }
      display.push({ description: target.description, label: target.label, level: depthOf(target.label), row });
    }

    for (const row of this.rows()) {
      if (!matched.has(row.target.toLowerCase())) {
        display.push({ description: row.target, label: row.label, level: row.level, row });
      }
    }

    return display;
  });

  readonly canGenerate = computed(() => !!this.windowFrom && !!this.windowTill);
  readonly hasEdits = computed(() => this.rows().some(row => row.cells.some(cell => cell.amount !== null)));

  ngOnInit(): void {
    this.windowFrom = this.initialFrom() || '';
    this.windowTill = this.initialTill() || '';
    this.loadExpectations();
  }

  setCronPreset(type: 'monthly' | 'yearly'): void {
    this.cronExpression = type === 'monthly' ? '0 0 1 * *' : '0 0 1 1 *';
    this.selectedCronPreset = type;
  }

  addTarget(target: DisplayRow): void {
    if (target.row) {
      return;
    }

    this.rows.update(rows => [...rows, {
      target: target.description,
      label: target.label,
      level: target.level,
      note: '',
      currency: this.defaultCurrency(),
      cells: this.columns().map(column => ({ from: column.from, till: column.till, amount: null, tolerance: null }))
    }]);
  }

  removeRow(row: EditorRow): void {
    const message = this.i18n.translate('forecastExpectations.deleteConfirmation', { target: row.target });
    this.notifications.confirm(message).subscribe(confirmed => {
      if (!confirmed) {
        return;
      }
      this.rows.update(rows => rows.filter(candidate => candidate !== row));
    });
  }

  generateColumns(): void {
    if (!this.canGenerate() || this.generating()) {
      return;
    }

    this.generating.set(true);
    this.api.getRanges(this.budgetId(), asUtcStart(this.windowFrom), asUtcExclusiveEnd(this.windowTill), this.cronExpression || undefined).subscribe({
      next: ranges => {
        this.generating.set(false);
        this.setColumns(ranges ?? []);
      },
      error: error => {
        this.generating.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastExpectations.generateFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  /**
   * Copies the edited cell's values into the pristine cells to its right, so the
   * "previous span's values" prefill keeps working while typing.
   */
  private cascade(row: EditorRow, cellIndex: number): void {
    const source = row.cells[cellIndex];
    for (let i = cellIndex + 1; i < row.cells.length; i++) {
      const target = row.cells[i];
      if (target.amount === null) {
        target.amount = source.amount;
      }
      if (target.tolerance === null || target.tolerance === 0) {
        target.tolerance = source.tolerance;
      }
    }
  }

  setCellAmount(row: EditorRow, cellIndex: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    row.cells[cellIndex].amount = value === '' ? null : Number(value);
    this.cascade(row, cellIndex);
  }

  setCellTolerance(row: EditorRow, cellIndex: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    row.cells[cellIndex].tolerance = value === '' ? null : Number(value);
    this.cascade(row, cellIndex);
  }

  save(): void {
    if (this.saving()) {
      return;
    }
    if (this.budgetVersion === null) {
      this.notifications.showError(this.i18n.translate('forecastExpectations.versionNotLoaded')).subscribe();
      return;
    }

    const expectations = this.rows()
      .map(row => ({
        targetCriterion: row.target,
        note: row.note || null,
        spans: row.cells
          .filter(cell => cell.amount !== null)
          .map(cell => ({
            from: cell.from,
            till: cell.till,
            amount: { value: cell.amount as number, currencyCode: row.currency },
            tolerance: cell.tolerance ?? 0
          }))
      }))
      .filter(expectation => expectation.spans.length > 0);

    this.saving.set(true);
    this.api.updateExpectations(this.budgetId(), {
      budgetId: this.budgetId(),
      version: this.budgetVersion,
      expectations
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.notifications.showSuccess(this.i18n.translate('forecastExpectations.savedSuccess')).subscribe();
        this.loadExpectations();
      },
      error: error => {
        this.saving.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastExpectations.saveFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  private setColumns(ranges: NamedRangeResponse[]): void {
    this.columns.set(ranges);

    this.rows.update(rows => rows.map(row => {
      // Seed for empty cells: the chronologically last known value of the row,
      // so freshly generated columns start from the row's latest expectation.
      const filled = row.cells.filter(cell => cell.amount !== null);
      let amount: number | null = filled.length > 0 ? filled[filled.length - 1].amount : null;
      let tolerance: number | null = filled.length > 0 ? filled[filled.length - 1].tolerance : null;

      const cells = ranges.map(range => {
        const existing = row.cells.find(cell => cell.from === range.from && cell.till === range.till);
        if (existing && existing.amount !== null) {
          amount = existing.amount;
          tolerance = existing.tolerance;
          return { ...existing };
        }
        return { from: range.from, till: range.till, amount, tolerance };
      });

      return { ...row, cells };
    }));
  }

  private loadExpectations(): void {
    this.isLoading.set(true);
    this.api.getExpectations(this.budgetId()).subscribe({
      next: response => {
        this.isLoading.set(false);
        this.budgetVersion = response.version;
        this.rows.set(this.toRows(response.expectations ?? []));

        // keep the cells aligned with the visible columns; derive them from the
        // stored spans when no columns have been generated yet
        if (this.columns().length > 0) {
          this.setColumns(this.columns());
        } else {
          const bounds = (response.expectations ?? [])
            .flatMap(expectation => expectation.spans ?? [])
            .map(span => ({ from: span.from, till: span.till }));
          if (bounds.length > 0) {
            this.setColumns(dedupeBounds(bounds));
          }
        }
      },
      error: error => {
        this.isLoading.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastExpectations.loadFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  protected lastSegment(label: string): string {
    return label.split(' — ').pop() ?? label;
  }

  private toRows(expectations: ExpectationModel[]): EditorRow[] {
    const labels = new Map(this.criteriaTargets().map(target => [target.description.toLowerCase(), target.label]));

    return expectations.map(expectation => {
      const label = labels.get(expectation.targetCriterion.toLowerCase()) ?? expectation.targetCriterion;
      return {
        target: expectation.targetCriterion,
        label,
        level: depthOf(label),
        note: expectation.note ?? '',
        currency: expectation.spans?.[0]?.amount.currencyCode ?? this.defaultCurrency(),
        cells: (expectation.spans ?? []).map(span => ({
          from: span.from,
          till: span.till,
          amount: span.amount.value,
          tolerance: span.tolerance
        }))
      };
    });
  }
}

function depthOf(label: string): number {
  return Math.max(0, label.split(' — ').length - 1);
}

function dedupeBounds(bounds: { from: string; till: string }[]): NamedRangeResponse[] {
  const seen = new Set<string>();
  const ranges: NamedRangeResponse[] = [];
  for (const bound of bounds.sort((left, right) => left.from.localeCompare(right.from))) {
    const key = `${bound.from}|${bound.till}`;
    if (seen.has(key)) {
      continue;
    }
    seen.add(key);
    ranges.push({ name: bound.from.slice(0, 10), from: bound.from, till: bound.till });
  }
  return ranges;
}

function asUtcStart(dateStr: string): Date {
  const [year, month, day] = dateStr.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day, 0, 0, 0, 0));
}

function asUtcExclusiveEnd(dateStr: string): Date {
  const [year, month, day] = dateStr.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day + 1, 0, 0, 0, 0));
}
