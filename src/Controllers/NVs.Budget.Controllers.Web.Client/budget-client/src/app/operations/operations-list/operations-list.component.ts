import { ChangeDetectionStrategy, Component, computed, inject, resource, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom, of } from 'rxjs';
import { catchError } from 'rxjs';
import { OperationsApiService } from '../operations-api.service';
import { OperationResponse } from '../../budget/models';
import { TuiButton, TuiLoader, TuiTitle } from '@taiga-ui/core';
import {TuiChevron, TuiDataListWrapper, TuiSelect} from '@taiga-ui/kit';
import { OperationsTableComponent } from '../operations-table/operations-table.component';
import { NotificationService } from '../shared/notification.service';
import { OperationsHelperService } from '../shared/operations-helper.service';
import { CriteriaFilterComponent } from '../shared/components/criteria-filter/criteria-filter.component';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { TranslatePluralPipe } from '../../i18n/translate-plural.pipe';

interface OperationsFilters {
  criteria: string;
  outputCurrency: string;
  excludeTransfers: boolean;
}

@Component({
  selector: 'app-operations-list',
  standalone: true,
  imports: [
    FormsModule,
    TuiButton,
    TuiLoader,
    TuiChevron,
    TuiDataListWrapper,
    TuiTitle,
    OperationsTableComponent,
    CriteriaFilterComponent,
    TuiSelect,
    TranslatePipe,
    TranslatePluralPipe
  ],
  templateUrl: './operations-list.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./operations-list.component.less']
})
export class OperationsListComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly operationsApi = inject(OperationsApiService);
  private readonly notificationService = inject(NotificationService);
  private readonly operationsHelper = inject(OperationsHelperService);
  private readonly i18n = inject(I18nService);

  readonly budgetId: string = this.route.snapshot.params['budgetId'];

  currentCriteria = signal(`o => o.Timestamp.Year == ${new Date().getFullYear()} && o.Timestamp.Month >= ${new Date().getMonth()}`);
  outputCurrency = signal('');
  excludeTransfers = signal(true);
  isMutating = signal(false);

  readonly items: string[] = ["RUB", "USD", "EUR"];

  private readonly operationsResource = resource<OperationResponse[], OperationsFilters>({
    params: () => ({
      criteria: this.currentCriteria(),
      outputCurrency: this.outputCurrency(),
      excludeTransfers: this.excludeTransfers(),
    }),
    loader: ({ params }) => firstValueFrom(
      this.operationsApi.getOperations(
        this.budgetId,
        params.criteria || undefined,
        params.outputCurrency || undefined,
        params.excludeTransfers
      ).pipe(
        catchError(error => {
          const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.loadFailed'));
          this.notificationService.showError(errorMessage).subscribe();
          return of<OperationResponse[]>([]);
        })
      )
    ),
  });

  readonly operations = computed(() => this.operationsResource.value() ?? []);

  onCriteriaSubmitted(criteria: string): void {
    this.currentCriteria.set(criteria);
  }

  onCriteriaCleared(): void {
    this.currentCriteria.set('o => true');
    this.outputCurrency.set('');
    this.excludeTransfers.set(false);
  }

  navigateToImport(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'import']);
  }

  navigateToManualImport(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'manual-import']);
  }

  navigateToBudget(): void {
    this.router.navigate(['/budget', this.budgetId, 'details']);
  }

  navigateToDelete(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'delete']);
  }

  navigateToDuplicates(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'duplicates']);
  }

  navigateToRetag(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'retag']);
  }

  navigateToBulkChanges(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'bulk-changes']);
  }

  navigateToLogbook(): void {
    this.router.navigate(['/budget', this.budgetId, 'operations', 'logbook']);
  }

  navigateToTransfers(): void {
    this.router.navigate(['/budget', this.budgetId, 'transfers']);
  }

  onDeleteOperations(operations: OperationResponse[]): void {
    const count = operations.length;
    if (count === 0) return;

    const confirmMessage = this.i18n.translatePlural('operationsList.deleteConfirmation', count);
    if (!confirm(confirmMessage)) {
      return;
    }

    this.isMutating.set(true);

    this.operationsHelper.deleteOperations(this.budgetId, operations.map(operation => operation.id)).subscribe({
      next: (result) => {
        this.isMutating.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map((e: any) => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.deleteFailedWith', { message: errorMessage })).subscribe();
        } else {
          this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.deleted', count)).subscribe();
          this.operationsResource.reload();
        }
      },
      error: (error) => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.deleteFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onUpdateOperations(operations: OperationResponse[]): void {
    this.isMutating.set(true);

    this.operationsHelper.updateOperations(this.budgetId, operations).subscribe({
      next: (result) => {
        this.isMutating.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map(e => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.updateFailedWith', { message: errorMessage })).subscribe();
        } else {
          const count = result.updatedOperations?.length ?? operations.length;
          this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.updated', count)).subscribe();
          this.operationsResource.reload();
        }
      },
      error: (error) => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.updateFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onUpdateOperationNote(operation: OperationResponse): void {
    const current = this.operations().find(o => o.id === operation.id);
    const previousNotes = current?.notes ?? '';

    this.operationsHelper.updateOperation(this.budgetId, operation).subscribe({
      next: (result) => {
        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map(e => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.notesFailedWith', { message: errorMessage })).subscribe();
          if (current) {
            current.notes = previousNotes;
          }
          return;
        }

        this.operationsResource.reload();
      },
      error: (error) => {
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.notesFailed'));
        this.notificationService.showError(errorMessage).subscribe();
        if (current) {
          current.notes = previousNotes;
        }
      }
    });
  }
}
