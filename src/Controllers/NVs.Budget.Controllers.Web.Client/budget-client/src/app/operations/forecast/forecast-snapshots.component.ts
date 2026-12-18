import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { NotificationService } from '../shared/notification.service';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { DateFormatPipe } from '../shared/pipes/date-format.pipe';
import { CurrencyFormatPipe } from '../shared/pipes/currency-format.pipe';
import { ForecastApiService } from './forecast-api.service';
import { ComparisonCellResponse, ForecastComparisonResponse, NamedRangeResponse, SnapshotListItemResponse } from './models';

/** View parameters the parent forecast passes down for saving snapshots. */
export interface SnapshotViewFilters {
  from?: string;
  till?: string;
  cronExpression?: string;
  logbookCriteria?: string;
  outputCurrency?: string;
}

/**
 * Snapshots of the forecast: save the current view, list stored snapshots,
 * delete them and compare one against the freshly recomputed forecast.
 */
@Component({
  selector: 'app-forecast-snapshots',
  standalone: true,
  imports: [
    FormsModule,
    TuiButton,
    TuiInput,
    TuiLabel,
    TuiLoader,
    TuiTitle,
    DateFormatPipe,
    CurrencyFormatPipe,
    TranslatePipe
  ],
  templateUrl: './forecast-snapshots.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./forecast-snapshots.component.less']
})
export class ForecastSnapshotsComponent {
  private readonly api = inject(ForecastApiService);
  private readonly notifications = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  readonly budgetId = input.required<string>();
  readonly filters = input<SnapshotViewFilters | null>(null);

  readonly isLoading = signal(false);
  readonly saving = signal(false);
  readonly snapshots = signal<SnapshotListItemResponse[]>([]);
  readonly comparison = signal<ForecastComparisonResponse | null>(null);
  readonly comparisonLoading = signal(false);
  readonly comparingSnapshotName = signal('');

  newName = '';

  /** Range columns of the comparison table; every row shares the stored ranges. */
  readonly comparisonRanges = computed<NamedRangeResponse[]>(() =>
    this.comparison()?.rows?.[0]?.cells.map(cell => cell.range) ?? []
  );

  ngOnInit(): void {
    this.loadSnapshots();
  }

  saveSnapshot(): void {
    const name = this.newName.trim();
    const filters = this.filters();
    if (!name || !filters) {
      return;
    }

    this.saving.set(true);
    this.api.saveSnapshot(this.budgetId(), { name, ...filters }).subscribe({
      next: () => {
        this.saving.set(false);
        this.newName = '';
        this.notifications.showSuccess(this.i18n.translate('forecastSnapshots.savedSuccess')).subscribe();
        this.loadSnapshots();
      },
      error: error => {
        this.saving.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastSnapshots.saveFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  deleteSnapshot(snapshot: SnapshotListItemResponse): void {
    const message = this.i18n.translate('forecastSnapshots.deleteConfirmation', { name: snapshot.name });
    this.notifications.confirm(message).subscribe(confirmed => {
      if (!confirmed) {
        return;
      }

      this.isLoading.set(true);
      this.api.deleteSnapshot(this.budgetId(), snapshot.id, snapshot.version).subscribe({
        next: () => {
          this.notifications.showSuccess(this.i18n.translate('forecastSnapshots.deleted')).subscribe();
          this.loadSnapshots();
        },
        error: error => {
          this.isLoading.set(false);
          const message = this.notifications.handleError(error, this.i18n.translate('forecastSnapshots.deleteFailed'));
          this.notifications.showError(message).subscribe();
        }
      });
    });
  }

  compareSnapshot(snapshot: SnapshotListItemResponse): void {
    this.comparisonLoading.set(true);
    this.comparison.set(null);
    this.comparingSnapshotName.set(snapshot.name);

    this.api.getComparison(this.budgetId(), snapshot.id).subscribe({
      next: comparison => {
        this.comparisonLoading.set(false);
        this.comparison.set(comparison);
      },
      error: error => {
        this.comparisonLoading.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastSnapshots.comparisonFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  /**
   * Red when the current value mismatches or the actual drift is non-zero;
   * green when the current cell is matched; no tint otherwise.
   */
  cellState(cell: ComparisonCellResponse): 'mismatch' | 'matched' | 'none' {
    if (cell.isMatched === false) {
      return 'mismatch';
    }
    const drift = cell.actualDrift?.value;
    if (drift !== null && drift !== undefined && drift !== 0) {
      return 'mismatch';
    }
    if (cell.isMatched === true) {
      return 'matched';
    }
    return 'none';
  }

  windowLabel(snapshot: SnapshotListItemResponse): string {
    return `${snapshot.from.slice(0, 10)} — ${snapshot.till.slice(0, 10)}`;
  }

  private loadSnapshots(): void {
    this.isLoading.set(true);
    this.api.listSnapshots(this.budgetId()).subscribe({
      next: snapshots => {
        this.isLoading.set(false);
        this.snapshots.set(snapshots ?? []);
      },
      error: error => {
        this.isLoading.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastSnapshots.loadFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }
}
