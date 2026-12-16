import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { OperationsApiService } from '../operations-api.service';
import { 
  TuiButton, 
  TuiLoader,
  TuiTitle
} from '@taiga-ui/core';
import { NotificationService } from '../shared/notification.service';
import { CriteriaFilterComponent } from '../shared/components/criteria-filter/criteria-filter.component';
import { OperationResultComponent } from '../shared/components/operation-result/operation-result.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { OperationResult } from '../shared/models/result.interface';

@Component({
  selector: 'app-delete-operations',
  standalone: true,
  imports: [
    TuiButton,
    TuiLoader,
    TuiTitle,
    CriteriaFilterComponent,
    OperationResultComponent
  , TranslatePipe],
  templateUrl: './delete-operations.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./delete-operations.component.less']
})
export class DeleteOperationsComponent {
  readonly budgetId: string;
  isLoading = signal(false);
  deleteResult = signal<OperationResult | null>(null);
  currentCriteria = 'o => true';
  
  readonly criteriaExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.allOperations'), code: 'o => true' },
    { label: this.i18n.translate('examples.negativeAmounts'), code: 'o => o.Amount.Amount < 0' },
    { label: this.i18n.translate('examples.specificYear'), code: 'o => o.Timestamp.Year == 2023' },
    { label: this.i18n.translate('examples.containsText'), code: 'o => o.Description.Contains("test")' },
    { label: this.i18n.translate('examples.byTag'), code: 'o => o.Tags.Any(t => t.Value == "unwanted")' },
    { label: this.i18n.translate('examples.byAttribute'), code: 'o => o.Attributes.ContainsKey("error")' },
    { label: this.i18n.translate('examples.amountRange'), code: 'o => o.Amount.Amount >= -100 && o.Amount.Amount <= -10' }
  ]);

  constructor(
    private router: Router,
    private operationsApi: OperationsApiService,
    private notificationService: NotificationService,
    private i18n: I18nService,
    route: ActivatedRoute
  ) {
    this.budgetId = route.snapshot.params['budgetId'];
  }

  onCriteriaSubmitted(criteria: string): void {
    this.currentCriteria = criteria;
    this.deleteOperations(criteria);
  }

  deleteOperations(criteria: string): void {
    const confirmMessage = this.i18n.translate('deleteOps.confirm', { criteria });
    
    const confirmed = confirm(confirmMessage);
    if (!confirmed) return;

    this.isLoading.set(true);
    this.deleteResult.set(null);

    this.operationsApi.removeOperations(this.budgetId, { criteria }).subscribe({
      next: (result) => {
        this.isLoading.set(false);
        this.deleteResult.set({
          errors: result.errors,
          successes: result.successes
        });
        
        if (result.errors.length === 0) {
          this.notificationService.showSuccess(this.i18n.translate('deleteOps.success')).subscribe();
          this.operationsApi.triggerRefresh(this.budgetId);
        } else {
          const errorMessage = result.errors.length > 5
            ? this.i18n.translate('deleteOps.completedWithErrorsCount', { count: result.errors.length })
            : this.i18n.translate('deleteOps.completedWithErrors');
          this.notificationService.showError(errorMessage).subscribe();
        }
      },
      error: (error) => {
        this.isLoading.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.deleteFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  viewOperations(): void {
    this.router.navigate(['/budget', this.budgetId]);
  }

  resetResult(): void {
    this.deleteResult.set(null);
  }
}

