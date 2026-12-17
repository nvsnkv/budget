import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { OperationsApiService } from '../operations-api.service';
import { OperationResponse } from '../../budget/models';
import {
  TuiButton,
  TuiLoader,
  TuiTitle
} from '@taiga-ui/core';
import { OperationsTableComponent } from '../operations-table/operations-table.component';
import { NotificationService } from '../shared/notification.service';
import { OperationsHelperService } from '../shared/operations-helper.service';
import { CriteriaFilterComponent } from '../shared/components/criteria-filter/criteria-filter.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';

@Component({
  selector: 'app-duplicates-list',
  standalone: true,
  imports: [
    TuiButton,
    TuiLoader,
    TuiTitle,
    OperationsTableComponent,
    CriteriaFilterComponent
  , TranslatePipe],
  templateUrl: './duplicates-list.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./duplicates-list.component.less']
})
export class DuplicatesListComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly operationsApi = inject(OperationsApiService);
  private readonly notificationService = inject(NotificationService);
  private readonly i18n = inject(I18nService);
  private readonly operationsHelper = inject(OperationsHelperService);

  readonly budgetId: string = this.route.snapshot.params['budgetId'];

  duplicateGroups = signal<OperationResponse[][]>([]);
  isLoading = signal(false);

  readonly criteriaExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.allOperations'), code: 'o => true' },
    { label: this.i18n.translate('examples.specificYear'), code: 'o => o.Timestamp.Year == 2024' },
    { label: this.i18n.translate('examples.negativeAmountsOnly'), code: 'o => o.Amount.Amount < 0' },
    { label: this.i18n.translate('examples.byDescriptionContains'), code: 'o => o.Description.Contains("coffee")' },
    { label: this.i18n.translate('examples.recentOperations'), code: 'o => o.Timestamp > DateTime.Now.AddDays(-30)' }
  ]);

  constructor() {
    this.loadDuplicates('o => true');
  }

  loadDuplicates(criteria: string): void {
    this.isLoading.set(true);

    this.operationsApi.getDuplicates(this.budgetId, criteria || undefined).subscribe({
      next: (groups) => {
        this.duplicateGroups.set(groups);
        this.isLoading.set(false);
      },
      error: (error) => {
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('duplicates.loadFailed'));
        this.notificationService.showError(errorMessage).subscribe();
        this.isLoading.set(false);
      }
    });
  }

  onCriteriaSubmitted(criteria: string): void {
    this.loadDuplicates(criteria);
  }

  onCriteriaCleared(): void {
    this.loadDuplicates('o => true');
  }

  clearFilters(): void {
    this.onCriteriaCleared();
  }

  navigateToOperations(): void {
    this.router.navigate(['/budget', this.budgetId]);
  }

  navigateToBudget(): void {
    this.router.navigate(['/budget', this.budgetId, 'details']);
  }

  getTotalDuplicates(): number {
    return this.duplicateGroups().reduce((total, group) => total + group.length, 0);
  }

  onDeleteOperations(operations: OperationResponse[]): void {
    const count = operations.length;
    if (count === 0) return;

    const confirmMessage = this.i18n.translatePlural('operationsList.deleteConfirmation', count);

    if (!confirm(confirmMessage)) {
      return;
    }

    this.isLoading.set(true);

    this.operationsHelper.deleteOperations(this.budgetId, operations.map(operation => operation.id)).subscribe({
      next: (result) => {
        this.isLoading.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map((e: any) => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.deleteFailedWith', { message: errorMessage })).subscribe();
        } else {
          this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.deleted', count)).subscribe();
          this.loadDuplicates('o => true');
        }
      },
      error: (error) => {
        this.isLoading.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.deleteFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onUpdateOperations(operations: OperationResponse[]): void {
    this.isLoading.set(true);

    this.operationsHelper.updateOperations(this.budgetId, operations).subscribe({
      next: (result) => {
        this.isLoading.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map(e => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.updateFailedWith', { message: errorMessage })).subscribe();
        } else {
          const count = result.updatedOperations?.length ?? operations.length;
          this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.updated', count)).subscribe();
          this.loadDuplicates('o => true');
        }
      },
      error: (error) => {
        this.isLoading.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.updateFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onUpdateOperationNote(operation: OperationResponse): void {
    const current = this.findOperation(operation.id);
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

        const updatedOperation = result.updatedOperations?.[0] ?? operation;
        this.replaceOperation(updatedOperation);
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

  private replaceOperation(updated: OperationResponse): void {
    this.duplicateGroups.update(groups =>
      groups.map(group =>
        group.map(item => item.id === updated.id ? updated : item)
      )
    );
  }

  private findOperation(operationId: string): OperationResponse | undefined {
    return this.duplicateGroups().flat().find(operation => operation.id === operationId);
  }
}
