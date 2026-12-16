import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormArray, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { TuiButton, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { BudgetApiService } from '../budget-api.service';
import { BudgetNotificationsService } from '../shared/budget-notifications.service';
import { TaggingCriterionResponse } from '../models';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';

/**
 * Screen for editing budget tagging criteria as a compact table:
 * a short tag expression next to a longer condition expression.
 */
@Component({
  selector: 'app-tagging-criteria',
  standalone: true,
  imports: [ReactiveFormsModule, TuiButton, TuiLoader, TuiTitle, TranslatePipe],
  templateUrl: './tagging-criteria.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../shared/styles/screen.less', './tagging-criteria.component.less']
})
export class TaggingCriteriaComponent {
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

  protected form: FormGroup = this.fb.group({ criteria: this.fb.array([]) });
  private loadedVersion: string | null = null;

  constructor() {
    effect(() => {
      const budget = this.budget();
      if (budget && budget.version !== this.loadedVersion) {
        this.loadedVersion = budget.version;
        this.resetRows(budget.taggingCriteria);
      }
    });
  }

  protected get rows(): FormArray {
    return this.form.get('criteria') as FormArray;
  }

  protected addRow(): void {
    this.rows.push(this.fb.group({
      tag: ['', Validators.required],
      condition: ['', Validators.required]
    }));
    this.rows.markAsDirty();
  }

  protected removeRow(index: number): void {
    this.rows.removeAt(index);
    this.rows.markAsDirty();
  }

  protected resetRows(criteria: TaggingCriterionResponse[] | undefined): void {
    this.rows.clear();
    for (const criterion of criteria ?? []) {
      this.rows.push(this.fb.group({
        tag: [criterion.tag, Validators.required],
        condition: [criterion.condition, Validators.required]
      }));
    }
    this.form.markAsPristine();
  }

  protected discardChanges(): void {
    const budget = this.budget();
    if (budget) {
      this.resetRows(budget.taggingCriteria);
    }
  }

  protected save(): void {
    const budget = this.budget();
    if (!budget || this.form.invalid) {
      return;
    }

    this.saving.set(true);
    this.api.updateTaggingCriteria(budget.id, {
      budgetId: budget.id,
      version: budget.version,
      taggingCriteria: this.form.value.criteria ?? []
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.notifications.showSuccess(this.i18n.translate('tagging.savedSuccess'));
      },
      error: error => {
        this.saving.set(false);
        this.notifications.handleError(error, this.i18n.translate('tagging.saveFailed'));
      }
    });
  }
}
