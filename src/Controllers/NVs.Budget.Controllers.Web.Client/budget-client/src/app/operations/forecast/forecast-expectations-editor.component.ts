import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { AbstractControl, FormArray, FormBuilder, FormGroup, FormsModule, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { NotificationService } from '../shared/notification.service';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';
import { TranslatePluralPipe } from '../../i18n/translate-plural.pipe';
import { ExamplesSectionComponent } from '../shared/components/examples-section/examples-section.component';
import { CriteriaExample } from '../shared/models/example.interface';
import { ForecastApiService } from './forecast-api.service';
import { ExpectationModel, ExpectedSpanModel, NamedRangeResponse } from './models';

/** An expectation target: a logbook criterion (any tree level) with its path for display. */
export interface CriterionTarget {
  description: string;
  label: string;
}

/**
 * Manages the budget expectations: lists them, and provides an add/edit flow
 * where spans are generated from a window + cron expression (server-side
 * expansion) and each span gets its own amount and tolerance.
 */
@Component({
  selector: 'app-forecast-expectations-editor',
  standalone: true,
  imports: [
    FormsModule,
    ReactiveFormsModule,
    TuiButton,
    TuiInput,
    TuiLabel,
    TuiLoader,
    TuiTitle,
    ExamplesSectionComponent,
    TranslatePipe,
    TranslatePluralPipe
  ],
  templateUrl: './forecast-expectations-editor.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./forecast-expectations-editor.component.less']
})
export class ForecastExpectationsEditorComponent {
  private readonly api = inject(ForecastApiService);
  private readonly fb = inject(FormBuilder);
  private readonly notifications = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  readonly budgetId = input.required<string>();
  /** Logbook criteria (including nested ones) that are valid expectation targets. */
  readonly criteriaTargets = input<CriterionTarget[]>([]);
  readonly defaultCurrency = input('RUB');
  /** View window (YYYY-MM-DD) the editor pre-populates when adding a new expectation. */
  readonly initialFrom = input('');
  readonly initialTill = input('');

  readonly isLoading = signal(false);
  readonly saving = signal(false);
  readonly generating = signal(false);
  readonly expectations = signal<ExpectationModel[]>([]);
  /** Index of the expectation being edited; null while adding. */
  readonly editingIndex = signal<number | null>(null);
  readonly editorActive = signal(false);

  readonly currencies: string[] = ['RUB', 'USD', 'EUR'];
  useCronPresets = true;
  selectedCronPreset: 'monthly' | 'yearly' = 'monthly';

  private budgetVersion: string | null = null;

  readonly cronExamples = computed<CriteriaExample[]>(() => [
    { label: this.i18n.translate('examples.cronDaily'), code: '0 0 * * *' },
    { label: this.i18n.translate('examples.cronWeeklyMondays'), code: '0 0 * * 1' },
    { label: this.i18n.translate('examples.cronMonthly'), code: '0 0 1 * *' },
    { label: this.i18n.translate('examples.cronBiWeekly'), code: '0 0 1,15 * *' },
    { label: this.i18n.translate('examples.cronQuarterly'), code: '0 0 1 1,4,7,10 *' }
  ]);

  readonly form: FormGroup = this.fb.group({
    targetCriterion: ['', Validators.required],
    note: [''],
    currency: ['RUB', Validators.required],
    windowFrom: ['', Validators.required],
    windowTill: ['', Validators.required],
    cronExpression: ['0 0 1 * *'],
    spans: this.fb.array([], [atLeastOneSpan])
  });

  ngOnInit(): void {
    this.loadExpectations();
  }

  get spansArray(): FormArray {
    return this.form.get('spans') as FormArray;
  }

  get canGenerateSpans(): boolean {
    return this.form.get('windowFrom')?.valid === true && this.form.get('windowTill')?.valid === true;
  }

  protected startAdd(): void {
    this.editingIndex.set(null);
    this.editorActive.set(true);
    this.spansArray.clear();
    this.form.reset({
      targetCriterion: this.criteriaTargets()[0]?.description ?? '',
      note: '',
      currency: this.defaultCurrency(),
      windowFrom: this.initialFrom() || '',
      windowTill: this.initialTill() || '',
      cronExpression: '0 0 1 * *'
    });
    this.useCronPresets = true;
    this.selectedCronPreset = 'monthly';
  }

  protected startEdit(index: number): void {
    const expectation = this.expectations()[index];
    if (!expectation) {
      return;
    }

    this.editingIndex.set(index);
    this.editorActive.set(true);
    this.spansArray.clear();
    for (const span of expectation.spans ?? []) {
      this.spansArray.push(this.createSpanGroup(span.from, span.till, span.amount.value, span.tolerance));
    }

    const first = expectation.spans?.[0];
    const last = expectation.spans?.[expectation.spans.length - 1];
    this.form.reset({
      targetCriterion: expectation.targetCriterion,
      note: expectation.note ?? '',
      currency: first?.amount.currencyCode ?? this.defaultCurrency(),
      windowFrom: first ? first.from.slice(0, 10) : '',
      windowTill: last ? last.till.slice(0, 10) : '',
      cronExpression: this.form.get('cronExpression')?.value ?? '0 0 1 * *'
    });
  }

  protected cancelEdit(): void {
    this.editorActive.set(false);
    this.editingIndex.set(null);
    this.spansArray.clear();
  }

  protected setCronPreset(type: 'monthly' | 'yearly'): void {
    this.form.get('cronExpression')?.setValue(type === 'monthly' ? '0 0 1 * *' : '0 0 1 1 *');
    this.selectedCronPreset = type;
  }

  /**
   * Expands the window + cron into concrete ranges (server-side) and renders
   * one amount + tolerance row per range. Prefills from the expectation's
   * existing span with the same bounds, cascading the previous row's values.
   */
  protected generateSpans(): void {
    const from = this.form.get('windowFrom')?.value;
    const till = this.form.get('windowTill')?.value;
    const cronExpression = this.form.get('cronExpression')?.value;
    if (!from || !till) {
      return;
    }

    this.generating.set(true);
    this.api.getRanges(this.budgetId(), asUtcStart(from), asUtcExclusiveEnd(till), cronExpression || undefined).subscribe({
      next: ranges => {
        this.generating.set(false);
        this.buildSpanRows(ranges ?? []);
      },
      error: error => {
        this.generating.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastExpectations.generateFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  /**
   * Copies the edited row's values into the pristine rows below it, so the
   * "previous span's values" prefill keeps working while typing.
   */
  protected onSpanInput(index: number): void {
    const source = this.spansArray.at(index);
    const amount = source.get('amount')?.value;
    const tolerance = source.get('tolerance')?.value;

    for (let i = index + 1; i < this.spansArray.length; i++) {
      const target = this.spansArray.at(i);
      const amountControl = target.get('amount');
      const toleranceControl = target.get('tolerance');
      if (amountControl?.pristine) {
        amountControl.setValue(amount, { emitEvent: false });
      }
      if (toleranceControl?.pristine) {
        toleranceControl.setValue(tolerance, { emitEvent: false });
      }
    }
  }

  protected spanRangeLabel(index: number): string {
    const group = this.spansArray.at(index);
    return `${shortDate(group.get('from')?.value)} — ${shortDate(group.get('till')?.value)}`;
  }

  protected save(): void {
    if (this.form.invalid || this.saving()) {
      return;
    }
    if (this.budgetVersion === null) {
      this.notifications.showError(this.i18n.translate('forecastExpectations.versionNotLoaded')).subscribe();
      return;
    }

    const model = this.buildExpectationFromForm();
    const list = [...this.expectations()];
    const index = this.editingIndex();
    if (index === null) {
      list.push(model);
    } else {
      list[index] = model;
    }

    this.saveList(list);
  }

  protected removeExpectation(index: number): void {
    const expectation = this.expectations()[index];
    if (!expectation) {
      return;
    }

    const message = this.i18n.translate('forecastExpectations.deleteConfirmation', { target: expectation.targetCriterion });
    this.notifications.confirm(message).subscribe(confirmed => {
      if (!confirmed) {
        return;
      }

      if (this.editingIndex() === index) {
        this.cancelEdit();
      }
      const list = this.expectations().filter((_, i) => i !== index);
      this.saveList(list);
    });
  }

  private saveList(list: ExpectationModel[]): void {
    if (this.budgetVersion === null) {
      this.notifications.showError(this.i18n.translate('forecastExpectations.versionNotLoaded')).subscribe();
      return;
    }

    this.saving.set(true);
    this.api.updateExpectations(this.budgetId(), {
      budgetId: this.budgetId(),
      version: this.budgetVersion,
      expectations: list
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.cancelEdit();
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

  private loadExpectations(): void {
    this.isLoading.set(true);
    this.api.getExpectations(this.budgetId()).subscribe({
      next: response => {
        this.isLoading.set(false);
        this.budgetVersion = response.version;
        this.expectations.set(response.expectations ?? []);
      },
      error: error => {
        this.isLoading.set(false);
        const message = this.notifications.handleError(error, this.i18n.translate('forecastExpectations.loadFailed'));
        this.notifications.showError(message).subscribe();
      }
    });
  }

  private buildSpanRows(ranges: NamedRangeResponse[]): void {
    this.spansArray.clear();

    const editing = this.editingIndex() !== null ? this.expectations()[this.editingIndex()!] ?? null : null;
    // Seed for rows without an exact bounds match: the chronologically last existing span.
    let amount = editing?.spans?.[editing.spans.length - 1]?.amount.value ?? null;
    let tolerance = editing?.spans?.[editing.spans.length - 1]?.tolerance ?? 0;

    for (const range of ranges) {
      const existing = editing?.spans?.find(span => sameBounds(span, range));
      if (existing) {
        amount = existing.amount.value;
        tolerance = existing.tolerance;
      }

      this.spansArray.push(this.createSpanGroup(range.from, range.till, amount, tolerance));
    }
  }

  private createSpanGroup(from: string, till: string, amount: number | null, tolerance: number | null): FormGroup {
    return this.fb.group({
      from: [from],
      till: [till],
      amount: [amount, Validators.required],
      tolerance: [tolerance ?? 0, Validators.min(0)]
    });
  }

  private buildExpectationFromForm(): ExpectationModel {
    const currency = this.form.get('currency')?.value;
    const note = this.form.get('note')?.value;

    const spans: ExpectedSpanModel[] = this.spansArray.controls.map(control => ({
      from: control.get('from')?.value,
      till: control.get('till')?.value,
      amount: { value: control.get('amount')?.value, currencyCode: currency },
      tolerance: control.get('tolerance')?.value ?? 0
    }));

    return {
      targetCriterion: this.form.get('targetCriterion')?.value,
      note: note || null,
      spans
    };
  }
}

function atLeastOneSpan(control: AbstractControl): ValidationErrors | null {
  const array = control as FormArray;
  return array && array.length > 0 ? null : { noSpans: true };
}

function sameBounds(span: ExpectedSpanModel, range: NamedRangeResponse): boolean {
  return Date.parse(span.from) === Date.parse(range.from)
    && Date.parse(span.till) === Date.parse(range.till);
}

function shortDate(iso: string | null | undefined): string {
  return iso ? iso.slice(0, 10) : '';
}

function asUtcStart(dateStr: string): Date {
  const [year, month, day] = dateStr.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day, 0, 0, 0, 0));
}

function asUtcExclusiveEnd(dateStr: string): Date {
  const [year, month, day] = dateStr.split('-').map(Number);
  return new Date(Date.UTC(year, month - 1, day + 1, 0, 0, 0, 0));
}
