import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormArray,
  FormBuilder,
  FormGroup,
  FormsModule,
  ReactiveFormsModule,
  ValidationErrors,
  Validators
} from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { TuiChip, TuiTextarea } from '@taiga-ui/kit';
import { BudgetApiService } from '../budget-api.service';
import { BudgetNotificationsService } from '../shared/budget-notifications.service';
import { LogbookCriteriaResponse } from '../models';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';

/** Screen for editing logbook (aggregation) criteria of a budget. */
@Component({
  selector: 'app-logbook-criteria',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle, TuiChip, TuiTextarea, TranslatePipe],
  templateUrl: './logbook-criteria.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../shared/styles/screen.less', './logbook-criteria.component.less']
})
export class LogbookCriteriaComponent {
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

  protected readonly selectedLogbookCriteriaIndex = signal(0);
  protected readonly selectedReadOnlyLogbookCriteriaDescription = signal('');

  /** Description shown in the read-mode selector: the user's pick, or the first criterion. */
  protected readonly displayedReadOnlyLogbookCriteriaDescription = computed(() => {
    const criteria = this.budget()?.logbookCriteria ?? [];
    return this.selectedReadOnlyLogbookCriteriaDescription() || criteria[0]?.description || '';
  });

  // LogbookCriteria type options
  protected readonly tagBasedCriterionTypes = ['Including', 'Excluding', 'OneOf'];

  protected form: FormGroup = this.fb.group({ logbookCriteria: this.fb.array([]) });
  private loadedVersion: string | null = null;

  constructor() {
    effect(() => {
      const budget = this.budget();
      if (!this.isEditMode() && budget && budget.version !== this.loadedVersion) {
        this.loadedVersion = budget.version;
        this.initForm(budget.logbookCriteria);
      }
    });
  }

  protected get logbookCriteriaCollection(): FormArray {
    return this.form.get('logbookCriteria') as FormArray;
  }

  /** The criteria group currently selected for editing. */
  protected get selectedCriteria(): FormGroup {
    const array = this.logbookCriteriaCollection;
    const index = Math.min(Math.max(this.selectedLogbookCriteriaIndex(), 0), array.length - 1);
    return array.at(index) as FormGroup;
  }

  protected setSelectedLogbookCriteriaIndex(index: number): void {
    if (!Number.isFinite(index)) {
      return;
    }

    const bounded = Math.max(0, Math.min(index, this.logbookCriteriaCollection.length - 1));
    this.selectedLogbookCriteriaIndex.set(bounded);
  }

  protected startEdit(): void {
    const budget = this.budget();
    if (budget) {
      this.initForm(budget.logbookCriteria);
    }
    this.isEditMode.set(true);
  }

  protected cancelEdit(): void {
    this.isEditMode.set(false);
  }

  protected addLogbookCriteria(): void {
    this.logbookCriteriaCollection.push(this.createLogbookCriteriaGroup({
      description: '',
      subcriteria: []
    }));
    this.logbookCriteriaCollection.updateValueAndValidity();
    this.selectedLogbookCriteriaIndex.set(this.logbookCriteriaCollection.length - 1);
  }

  protected removeLogbookCriteria(index: number): void {
    if (this.logbookCriteriaCollection.length <= 1) {
      this.notifications.showError(this.i18n.translate('logbookCriteria.atLeastOneRequired'));
      return;
    }

    this.logbookCriteriaCollection.removeAt(index);
    this.logbookCriteriaCollection.updateValueAndValidity();
    if (this.selectedLogbookCriteriaIndex() >= this.logbookCriteriaCollection.length) {
      this.selectedLogbookCriteriaIndex.set(this.logbookCriteriaCollection.length - 1);
    }
  }

  protected createLogbookCriteriaGroup(criteria: Partial<LogbookCriteriaResponse>): FormGroup {
    // Determine criteria type
    let criteriaType = 'group';
    let isUniversal = false;

    if (criteria.type && criteria.tags) {
      criteriaType = 'tag-based';
    } else if (criteria.criteria && (!criteria.subcriteria || criteria.subcriteria.length === 0)) {
      // It's criteria-based only if it has criteria expression but no subcriteria
      criteriaType = 'criteria-based';
    } else {
      // It's a group (has subcriteria or is universal)
      criteriaType = 'group';
      isUniversal = criteria.isUniversal || false;
    }

    return this.fb.group({
      criteriaType: [criteriaType],
      description: [criteria.description || '', Validators.required],
      note: [criteria.note || ''],
      isUniversal: [isUniversal],
      type: [criteria.type || ''],
      tags: [criteria.tags ? criteria.tags.join(', ') : ''],
      substitution: [criteria.substitution || ''],
      precondition: [criteria.precondition || ''],
      criteria: [criteria.criteria || ''],
      subcriteria: this.fb.array(
        criteria.subcriteria?.map((sub: Partial<LogbookCriteriaResponse>) => this.createLogbookCriteriaGroup(sub)) || []
      )
    });
  }

  protected getSubcriteria(criteriaGroup: FormGroup): FormArray {
    return criteriaGroup.get('subcriteria') as FormArray;
  }

  protected addSubcriterion(criteriaGroup: FormGroup): void {
    this.getSubcriteria(criteriaGroup).push(this.createLogbookCriteriaGroup({
      description: '',
      subcriteria: []
    }));
  }

  protected removeSubcriterion(criteriaGroup: FormGroup, index: number): void {
    this.getSubcriteria(criteriaGroup).removeAt(index);
  }

  protected moveSubcriterion(criteriaGroup: FormGroup, index: number, shift: number): void {
    const subcriteria = this.getSubcriteria(criteriaGroup);
    const targetIndex = index + shift;

    if (
      index < 0 ||
      index >= subcriteria.length ||
      targetIndex < 0 ||
      targetIndex >= subcriteria.length
    ) {
      return;
    }

    const item = subcriteria.at(index);
    subcriteria.removeAt(index);
    subcriteria.insert(targetIndex, item);
    subcriteria.markAsDirty();
  }

  protected canMoveSubcriterion(criteriaGroup: FormGroup, index: number, shift: number): boolean {
    const subcriteria = this.getSubcriteria(criteriaGroup);
    const targetIndex = index + shift;
    return targetIndex >= 0 && targetIndex < subcriteria.length;
  }

  protected buildLogbookCriteriaFromForm(formGroup: FormGroup): LogbookCriteriaResponse {
    const criteriaType = formGroup.get('criteriaType')?.value;
    const description = formGroup.get('description')?.value;
    const note = formGroup.get('note')?.value;
    const substitution = formGroup.get('substitution')?.value;
    const precondition = formGroup.get('precondition')?.value;
    const subcriteriaArray = formGroup.get('subcriteria') as FormArray;
    const isUniversal = formGroup.get('isUniversal')?.value;

    const baseCriteria: Partial<LogbookCriteriaResponse> = {
      description,
      note: note || undefined,
      substitution: substitution || undefined
    };

    if (criteriaType === 'group') {
      // Group type
      if (isUniversal) {
        baseCriteria.isUniversal = true;
      }
    } else if (criteriaType === 'tag-based') {
      const tags = formGroup.get('tags')?.value;
      baseCriteria.type = formGroup.get('type')?.value;
      baseCriteria.tags = tags ? tags.split(',').map((t: string) => t.trim()).filter((t: string) => t) : undefined;
    } else if (criteriaType === 'criteria-based') {
      baseCriteria.criteria = formGroup.get('criteria')?.value;
    }

    if (precondition) {
      baseCriteria.precondition = precondition;
    }

    // Recursively build subcriteria
    if (subcriteriaArray && subcriteriaArray.length > 0) {
      baseCriteria.subcriteria = subcriteriaArray.controls.map(ctrl =>
        this.buildLogbookCriteriaFromForm(ctrl as FormGroup)
      );
    }

    return baseCriteria as LogbookCriteriaResponse;
  }

  protected save(): void {
    const budget = this.budget();
    if (!budget || this.form.invalid) {
      return;
    }

    this.saving.set(true);
    const logbookCriteria = this.logbookCriteriaCollection.controls.map(ctrl =>
      this.buildLogbookCriteriaFromForm(ctrl as FormGroup)
    );

    this.api.updateBudget(budget.id, {
      name: budget.name,
      version: budget.version,
      logbookCriteria
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.isEditMode.set(false);
        this.notifications.showSuccess(this.i18n.translate('logbookCriteria.savedSuccess'));
      },
      error: error => {
        this.saving.set(false);
        this.notifications.handleError(error, this.i18n.translate('logbookCriteria.saveFailed'));
      }
    });
  }

  protected getSelectedReadOnlyLogbookCriteria(): LogbookCriteriaResponse | null {
    const criteria = this.budget()?.logbookCriteria ?? [];
    if (criteria.length === 0) {
      return null;
    }

    return criteria.find(c => c.description === this.selectedReadOnlyLogbookCriteriaDescription())
      ?? criteria[0];
  }

  private initForm(criteria: LogbookCriteriaResponse[] | undefined): void {
    const existingLogbookCriteria = criteria?.length
      ? criteria
      : [{ description: 'Default', isUniversal: true }];

    this.form = this.fb.group({
      logbookCriteria: this.fb.array(
        existingLogbookCriteria.map(c => this.createLogbookCriteriaGroup(c)),
        [this.uniqueLogbookCriteriaNamesValidator]
      )
    });

    this.selectedLogbookCriteriaIndex.set(0);
  }

  private readonly uniqueLogbookCriteriaNamesValidator = (control: AbstractControl): ValidationErrors | null => {
    const array = control as FormArray;
    if (!array || array.length === 0) {
      return null;
    }

    const normalized = array.controls
      .map(group => String(group.get('description')?.value ?? '').trim().toLowerCase())
      .filter(Boolean);

    const unique = new Set(normalized);
    return unique.size === normalized.length ? null : { duplicateLogbookCriteriaNames: true };
  };
}
