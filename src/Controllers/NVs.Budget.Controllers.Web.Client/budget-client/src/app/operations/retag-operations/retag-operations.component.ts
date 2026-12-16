import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { OperationsApiService } from '../operations-api.service';
import { BudgetApiService } from '../../budget/budget-api.service';
import { TuiButton, TuiLoader, TuiTitle, TuiLabel, TuiCheckbox } from '@taiga-ui/core';
import { FormsModule } from '@angular/forms';
import { NotificationService } from '../shared/notification.service';
import { CriteriaFilterComponent } from '../shared/components/criteria-filter/criteria-filter.component';
import { OperationResultComponent } from '../shared/components/operation-result/operation-result.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { OperationResult } from '../shared/models/result.interface';

@Component({
  selector: 'app-retag-operations',
  standalone: true,
  imports: [
    FormsModule,
    TuiButton,
    TuiLoader,
    TuiTitle,
    TuiLabel,
    TuiCheckbox,
    CriteriaFilterComponent,
    OperationResultComponent
  , TranslatePipe],
  templateUrl: './retag-operations.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./retag-operations.component.less']
})
export class RetagOperationsComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly operationsApi = inject(OperationsApiService);
  private readonly budgetApi = inject(BudgetApiService);
  private readonly notificationService = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  readonly budgetId: string = this.route.snapshot.params['budgetId'];

  budgetVersion = signal('');
  isLoading = signal(false);
  retagResult = signal<OperationResult | null>(null);
  currentCriteria = 'o => true';
  fromScratch = false;

  readonly criteriaExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.allOperations'), code: 'o => true' },
    { label: this.i18n.translate('examples.specificYear'), code: 'o => o.Timestamp.Year == 2023' },
    { label: this.i18n.translate('examples.containsText'), code: 'o => o.Description.Contains("groceries")' },
    { label: this.i18n.translate('examples.missingTags'), code: 'o => o.Tags.Count == 0' },
    { label: this.i18n.translate('examples.dateRange'), code: 'o => o.Timestamp >= DateTime.Parse("2023-01-01") && o.Timestamp < DateTime.Parse("2024-01-01")' },
    { label: this.i18n.translate('examples.byAmountRange'), code: 'o => o.Amount.Amount >= -1000 && o.Amount.Amount <= -100' },
    { label: this.i18n.translate('examples.specificAttribute'), code: 'o => o.Attributes.ContainsKey("category") && o.Attributes["category"] == "food"' }
  ]);

  constructor() {
    this.loadBudgetVersion();
  }

  loadBudgetVersion(): void {
    this.budgetApi.getAllBudgets().subscribe({
      next: (budgets: any) => {
        const budget = budgets.find((b: any) => b.id === this.budgetId);
        if (budget) {
          this.budgetVersion.set(budget.version);
        }
      },
      error: (error: any) => {
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('import.loadBudgetFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  retagOperations(criteria: string): void {
    this.currentCriteria = criteria;
    const confirmMessage = this.fromScratch
      ? this.i18n.translate('retag.confirmFromScratch', { criteria })
      : this.i18n.translate('retag.confirm', { criteria });

    const confirmed = confirm(confirmMessage);
    if (!confirmed) return;

    if (!this.budgetVersion()) {
      this.notificationService.showError(this.i18n.translate('retag.versionNotLoaded')).subscribe();
      return;
    }

    this.isLoading.set(true);
    this.retagResult.set(null);

    const request = {
      budgetVersion: this.budgetVersion(),
      criteria: criteria,
      fromScratch: this.fromScratch
    };

    this.operationsApi.retagOperations(this.budgetId, request).subscribe({
      next: (result) => {
        this.isLoading.set(false);
        this.retagResult.set({
          errors: result.errors,
          successes: result.successes
        });

        if (result.errors.length === 0) {
          this.notificationService.showSuccess(this.i18n.translate('retag.success')).subscribe();
          this.operationsApi.triggerRefresh(this.budgetId);
          // Reload budget version after successful retag
          this.loadBudgetVersion();
        } else {
          const errorMessage = result.errors.length > 5
            ? this.i18n.translate('retag.completedWithErrorsCount', { count: result.errors.length })
            : this.i18n.translate('retag.completedWithErrors');
          this.notificationService.showError(errorMessage).subscribe();
        }
      },
      error: (error) => {
        this.isLoading.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('retag.failed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  viewOperations(): void {
    this.router.navigate(['/budget', this.budgetId]);
  }

  resetResult(): void {
    this.retagResult.set(null);
  }
}
