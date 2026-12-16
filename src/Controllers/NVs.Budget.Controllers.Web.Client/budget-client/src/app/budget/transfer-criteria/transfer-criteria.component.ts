import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormArray, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { TuiButton, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { TuiChip } from '@taiga-ui/kit';
import { BudgetApiService } from '../budget-api.service';
import { BudgetNotificationsService } from '../shared/budget-notifications.service';
import { TransferCriterionResponse } from '../models';

/** Screen for editing transfer detection criteria of a budget. */
@Component({
  selector: 'app-transfer-criteria',
  standalone: true,
  imports: [ReactiveFormsModule, TuiButton, TuiLoader, TuiTitle, TuiChip, TranslatePipe],
  templateUrl: './transfer-criteria.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../shared/styles/screen.less', './transfer-criteria.component.less']
})
export class TransferCriteriaComponent {
  private readonly api = inject(BudgetApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder);
  private readonly notifications = inject(BudgetNotificationsService);
  private readonly i18n = inject(I18nService);

  protected readonly budgetId = toSignal(
    this.route.paramMap.pipe(map(params => params.get('budgetId') ?? '')),
    { initialValue: '' }
  );

  protected readonly budget = computed(() => this.api.budgets().find(b => b.id === this.budgetId()) ?? null);
  protected readonly loading = computed(() => this.api.budgetsLoading() && !this.budget());
  protected readonly loadFailed = computed(() => !this.loading() && !this.budget() && !!this.api.budgetsError());
  protected readonly notFound = computed(() => !this.loading() && !this.budget() && !this.loadFailed());

  protected retryLoad(): void {
    this.api.reloadBudgets();
  }
  protected readonly saving = signal(false);
  protected readonly isEditMode = signal(false);

  protected readonly accuracyOptions = ['Exact', 'Likely'];

  protected form: FormGroup = this.fb.group({ criteria: this.fb.array([]) });
  private loadedVersion: string | null = null;

  constructor() {
    effect(() => {
      const budget = this.budget();
      if (!this.isEditMode() && budget && budget.version !== this.loadedVersion) {
        this.loadedVersion = budget.version;
        this.resetRows(budget.transferCriteria);
      }
    });
  }

  protected get rows(): FormArray {
    return this.form.get('criteria') as FormArray;
  }

  protected addRow(): void {
    this.rows.push(this.fb.group({
      accuracy: ['Exact', Validators.required],
      comment: ['', Validators.required],
      criterion: ['', Validators.required]
    }));
  }

  protected removeRow(index: number): void {
    this.rows.removeAt(index);
  }

  private resetRows(criteria: TransferCriterionResponse[] | undefined): void {
    this.rows.clear();
    for (const criterion of criteria ?? []) {
      this.rows.push(this.fb.group({
        accuracy: [criterion.accuracy, Validators.required],
        comment: [criterion.comment, Validators.required],
        criterion: [criterion.criterion, Validators.required]
      }));
    }
    this.form.markAsPristine();
  }

  protected startEdit(): void {
    const budget = this.budget();
    if (budget) {
      this.resetRows(budget.transferCriteria);
    }
    this.isEditMode.set(true);
  }

  protected cancelEdit(): void {
    this.isEditMode.set(false);
  }

  protected save(): void {
    const budget = this.budget();
    if (!budget || this.form.invalid) {
      return;
    }

    this.saving.set(true);
    this.api.updateTransferCriteria(budget.id, {
      budgetId: budget.id,
      version: budget.version,
      transferCriteria: this.form.value.criteria ?? []
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.isEditMode.set(false);
        this.notifications.showSuccess(this.i18n.translate('transfer.savedSuccess'));
      },
      error: error => {
        this.saving.set(false);
        this.notifications.handleError(error, this.i18n.translate('transfer.saveFailed'));
      }
    });
  }
}
