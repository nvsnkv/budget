import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators, FormArray } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable, map } from 'rxjs';
import { BudgetApiService } from '../budget-api.service';
import { FileReadingSettingResponse, ValidationRuleResponse } from '../models';
import { TuiButton, TuiDialogService, TuiLoader, TuiTitle, TuiLabel, TuiDataList, TuiInput, TuiExpand } from '@taiga-ui/core';
import {
  TuiAccordion
} from '@taiga-ui/kit';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';

@Component({
  selector: 'app-reading-settings',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    TuiButton,
    TuiLoader,
    TuiInput,
    TuiLabel,
    TuiAccordion,
    TuiTitle,
    TuiDataList,
    TuiExpand,
    TranslatePipe
  ],
  templateUrl: './reading-settings.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./reading-settings.component.less']
})
export class ReadingSettingsComponent {
  budgetId$!: Observable<string>;
  budgetId: string = '';
  settings = signal<Record<string, FileReadingSettingResponse>>({});
  
  settingsForm!: FormGroup;
  isEditMode = signal(false);
  isLoading = signal(false);
  editingPattern = signal<string | null>(null);
  isAddingNew = signal(false);

  readonly dateTimeKindOptions = ['Local', 'Utc', 'Unspecified'];
  readonly validationConditionOptions = ['Equals', 'NotEquals'];
  
  // Make Object available in template
  readonly Object = Object;

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private apiService: BudgetApiService,
    private fb: FormBuilder,
    private dialogService: TuiDialogService,
    private i18n: I18nService
  ) {}

  ngOnInit(): void {
    this.budgetId$ = this.route.params.pipe(map(params => params['budgetId']));
    
    this.budgetId$.subscribe(id => {
      this.budgetId = id;
      this.loadSettings();
    });
  }

  loadSettings(): void {
    this.isLoading.set(true);
    this.apiService.getReadingSettings(this.budgetId).subscribe({
      next: (response) => {
        this.settings.set(response || {});
        this.isLoading.set(false);
      },
      error: (error) => {
        this.isLoading.set(false);
        this.handleError(error, this.i18n.translate('readingSettings.loadFailed'));
      }
    });
  }

  getPatterns(): string[] {
    return Object.keys(this.settings());
  }

  startEdit(pattern: string): void {
    this.editingPattern.set(pattern);
    const setting = this.settings()[pattern];
    this.settingsForm = this.createSettingForm(pattern, setting);
    this.isEditMode.set(true);
  }

  startAddNew(): void {
    this.isAddingNew.set(true);
    this.editingPattern.set(null);
    this.settingsForm = this.createSettingForm('', {
      culture: 'en-US',
      encoding: 'utf-8',
      dateTimeKind: 'Local',
      fields: {},
      attributes: {},
      validation: []
    });
    this.isEditMode.set(true);
  }

  createSettingForm(pattern: string, setting: FileReadingSettingResponse): FormGroup {
    return this.fb.group({
      pattern: [pattern, Validators.required],
      culture: [setting.culture, Validators.required],
      encoding: [setting.encoding, Validators.required],
      dateTimeKind: [setting.dateTimeKind, Validators.required],
      fields: this.fb.array(
        Object.entries(setting.fields).map(([key, value]) => 
          this.fb.group({
            key: [key, Validators.required],
            value: [value, Validators.required]
          })
        )
      ),
      attributes: this.fb.array(
        Object.entries(setting.attributes).map(([key, value]) => 
          this.fb.group({
            key: [key, Validators.required],
            value: [value, Validators.required]
          })
        )
      ),
      validation: this.fb.array(
        setting.validation.map(v => 
          this.fb.group({
            pattern: [v.pattern, Validators.required],
            condition: [v.condition, Validators.required],
            value: [v.value, Validators.required],
            errorMessage: [v.errorMessage, Validators.required]
          })
        )
      )
    });
  }

  get fields(): FormArray {
    return this.settingsForm?.get('fields') as FormArray;
  }

  get attributes(): FormArray {
    return this.settingsForm?.get('attributes') as FormArray;
  }

  get validationRules(): FormArray {
    return this.settingsForm?.get('validation') as FormArray;
  }

  addField(): void {
    this.fields.push(this.fb.group({
      key: ['', Validators.required],
      value: ['', Validators.required]
    }));
  }

  removeField(index: number): void {
    this.fields.removeAt(index);
  }

  addAttribute(): void {
    this.attributes.push(this.fb.group({
      key: ['', Validators.required],
      value: ['', Validators.required]
    }));
  }

  removeAttribute(index: number): void {
    this.attributes.removeAt(index);
  }

  addValidationRule(): void {
    this.validationRules.push(this.fb.group({
      pattern: ['', Validators.required],
      condition: ['Equals', Validators.required],
      value: ['', Validators.required],
      errorMessage: ['', Validators.required]
    }));
  }

  removeValidationRule(index: number): void {
    this.validationRules.removeAt(index);
  }

  saveSettings(): void {
    if (!this.settingsForm.valid) return;

    this.isLoading.set(true);
    const formValue = this.settingsForm.value;
    
    // Convert arrays to dictionaries
    const fields: Record<string, string> = {};
    formValue.fields.forEach((f: any) => {
      fields[f.key] = f.value;
    });

    const attributes: Record<string, string> = {};
    formValue.attributes.forEach((a: any) => {
      attributes[a.key] = a.value;
    });

    const validation: ValidationRuleResponse[] = formValue.validation.map((v: any) => ({
      pattern: v.pattern,
      condition: v.condition,
      value: v.value,
      errorMessage: v.errorMessage
    }));

    const newSetting: FileReadingSettingResponse = {
      culture: formValue.culture,
      encoding: formValue.encoding,
      dateTimeKind: formValue.dateTimeKind,
      fields,
      attributes,
      validation
    };

    // Create updated settings
    const updatedSettings = { ...this.settings() };
    
    // If editing and pattern changed, remove old pattern
    const editingPattern = this.editingPattern();
    if (editingPattern && editingPattern !== formValue.pattern) {
      delete updatedSettings[editingPattern];
    }
    
    updatedSettings[formValue.pattern] = newSetting;

    this.apiService.updateReadingSettings(this.budgetId, updatedSettings).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.isEditMode.set(false);
        this.isAddingNew.set(false);
        this.editingPattern.set(null);
        this.showSuccess(this.i18n.translate('readingSettings.savedSuccess'));
        this.loadSettings();
      },
      error: (error) => {
        this.isLoading.set(false);
        this.handleError(error, this.i18n.translate('readingSettings.saveFailed'));
      }
    });
  }

  deletePattern(pattern: string): void {
    if (!confirm(this.i18n.translate('readingSettings.deletePatternConfirmation', { pattern }))) {
      return;
    }

    this.isLoading.set(true);
    const updatedSettings = { ...this.settings() };
    delete updatedSettings[pattern];

    this.apiService.updateReadingSettings(this.budgetId, updatedSettings).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.showSuccess(this.i18n.translate('readingSettings.patternDeleted'));
        this.loadSettings();
      },
      error: (error) => {
        this.isLoading.set(false);
        this.handleError(error, this.i18n.translate('readingSettings.deletePatternFailed'));
      }
    });
  }

  cancelEdit(): void {
    this.isEditMode.set(false);
    this.isAddingNew.set(false);
    this.editingPattern.set(null);
    this.settingsForm = null as any;
  }

  goBack(): void {
    this.router.navigate(['/budget', this.budgetId]);
  }

  downloadYaml(): void {
    this.isLoading.set(true);
    this.apiService.downloadReadingSettingsYaml(this.budgetId).subscribe({
      next: (blob) => {
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `reading-settings-${this.budgetId}.yaml`;
        document.body.appendChild(a);
        a.click();
        window.URL.revokeObjectURL(url);
        document.body.removeChild(a);
        this.isLoading.set(false);
      },
      error: (error) => {
        this.isLoading.set(false);
        this.handleError(error, this.i18n.translate('budgetDetail.downloadYamlFailed'));
      }
    });
  }

  uploadYaml(): void {
    const input = document.createElement('input');
    input.type = 'file';
    input.accept = '.yaml,.yml';
    input.onchange = (event: any) => {
      const file = event.target?.files?.[0];
      if (!file) return;

      const reader = new FileReader();
      reader.onload = (e) => {
        const yamlContent = e.target?.result as string;
        if (!yamlContent) {
          this.handleError({}, this.i18n.translate('budgetDetail.readFileFailed'));
          return;
        }

        this.isLoading.set(true);
        this.apiService.uploadReadingSettingsYaml(this.budgetId, yamlContent).subscribe({
          next: () => {
            this.isLoading.set(false);
            this.showSuccess(this.i18n.translate('readingSettings.yamlImported'));
            this.loadSettings();
          },
          error: (error) => {
            this.isLoading.set(false);
            this.handleError(error, this.i18n.translate('budgetDetail.uploadYamlFailed'));
          }
        });
      };
      reader.readAsText(file);
    };
    input.click();
  }

  private showSuccess(message: string): void {
    this.dialogService
      .open(message, { label: this.i18n.translate('notifications.success'), size: 's' })
      .subscribe();
  }

  private handleError(error: any, defaultMessage: string): void {
    let errorMessage = defaultMessage;
    
    if (error?.error) {
      if (Array.isArray(error.error)) {
        const errors = error.error.map((e: any) => e.message || e).join(', ');
        errorMessage = `${defaultMessage}: ${errors}`;
      } else if (typeof error.error === 'string') {
        errorMessage = `${defaultMessage}: ${error.error}`;
      } else if (error.error.message) {
        errorMessage = `${defaultMessage}: ${error.error.message}`;
      }
    }

    this.dialogService
      .open(errorMessage, { label: this.i18n.translate('notifications.error'), size: 'm' })
      .subscribe();
  }
}

