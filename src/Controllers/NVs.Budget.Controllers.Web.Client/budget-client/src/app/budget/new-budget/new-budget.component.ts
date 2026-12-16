import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { BudgetApiService } from '../budget-api.service';
import { RegisterBudgetRequest } from '../models';

import { TUI_VALIDATION_ERRORS, TuiButton, TuiError, TuiNotification, TuiInput, TuiCheckbox } from '@taiga-ui/core';
import { TuiForm } from '@taiga-ui/layout';
import { Router } from '@angular/router';
import { I18nService } from '../../i18n/i18n.service';
import { TranslatePipe } from '../../i18n/translate.pipe';

@Component({
  selector: 'app-new-budget',
  templateUrl: './new-budget.component.html',
  styleUrls: ['./new-budget.component.less'],
  imports: [FormsModule, ReactiveFormsModule, TuiNotification, TuiInput, TuiButton, TuiError, TuiForm, TuiCheckbox, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [
    {
      provide: TUI_VALIDATION_ERRORS,
      useFactory: (i18n: I18nService) => ({
        required: computed(() => i18n.translate('newBudget.nameRequired')),
      }),
      deps: [I18nService],
    },
  ],
})
export class NewBudgetComponent {
  nameGroup = new FormGroup({
    name: new FormControl('', [Validators.required]),
    generateDemoBudget: new FormControl(false),
  });

  errorMessage = signal<string | null>(null);

  private readonly i18n = inject(I18nService);

  constructor(private budgetService: BudgetApiService, private router: Router) {}

  onSubmit() {
    if (!this.nameGroup.controls.name.valid) {
      this.errorMessage.set(this.i18n.translate('newBudget.nameRequired'));
      return;
    }

    const request: RegisterBudgetRequest = {
      name: this.nameGroup.controls.name.value ?? '',
      generateDemoBudget: this.nameGroup.controls.generateDemoBudget.value ?? false,
    };

    this.budgetService.createBudget(request).subscribe({
      next: (response) => {
        this.resetForm();
        this.router.navigate(['/budget', response.id, 'operations']);
      },
      error: (error) => {
        this.handleError(error);
      }
    });
  }

  resetForm() {
    this.nameGroup.controls.name.setValue('');
    this.nameGroup.controls.generateDemoBudget.setValue(false);
    this.errorMessage.set(null);
  }

  handleError(error: any) {
    if (error.status === 400 && Array.isArray(error.error)) {
      this.errorMessage.set(error.error.map((err: any) => err.message).join(', '));
    } else {
      this.errorMessage.set(this.i18n.translate('newBudget.createFailed'));
    }
  }
}