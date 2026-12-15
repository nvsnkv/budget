import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { TuiChip } from '@taiga-ui/kit';
import { BudgetApiService } from '../budget-api.service';
import { BudgetNotificationsService } from '../shared/budget-notifications.service';
import { ChangeBudgetOwnersRequest, Owner } from '../models';

/**
 * Basic budget details: name, owners, YAML import/export and deletion.
 * Tagging, transfer and logbook criteria live on their dedicated screens.
 */
@Component({
  selector: 'app-budget-detail',
  standalone: true,
  imports: [FormsModule, ReactiveFormsModule, RouterLink, TuiButton, TuiInput, TuiLabel, TuiLoader, TuiTitle, TuiChip],
  templateUrl: './budget-detail.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../shared/styles/screen.less', './budget-detail.component.less']
})
export class BudgetDetailComponent {
  private readonly api = inject(BudgetApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private readonly notifications = inject(BudgetNotificationsService);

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

  protected readonly isLoading = signal(false);
  protected readonly isNameEditMode = signal(false);
  protected readonly isOwnersEditMode = signal(false);
  protected readonly availableOwners = signal<Owner[]>([]);
  protected readonly selectedOwnerIds = signal<Set<string>>(new Set<string>());

  protected nameForm: FormGroup | null = null;

  protected selectedYamlScope: 'full' | 'tagging' | 'transfer' | 'logbook' = 'full';
  protected readonly selectedYamlLogbookName = signal('');

  /** Logbook criterion YAML actions apply to: the user's pick, or the first criterion. */
  protected readonly effectiveYamlLogbookName = computed(() => {
    const criteria = this.budget()?.logbookCriteria ?? [];
    return this.selectedYamlLogbookName() || criteria[0]?.description || '';
  });

  constructor() {
    this.api.getOwners().subscribe({
      next: owners => this.availableOwners.set(owners),
      error: error => {
        console.error('Error fetching owners:', error);
        this.notifications.showError('Failed to load owners list');
      }
    });
  }

  // --- Name editing ---

  protected startNameEdit(): void {
    const budget = this.budget();
    if (!budget) {
      return;
    }

    this.nameForm = this.fb.group({
      name: [budget.name, Validators.required]
    });
    this.isNameEditMode.set(true);
  }

  protected cancelNameEdit(): void {
    this.isNameEditMode.set(false);
    this.nameForm = null;
  }

  protected saveName(): void {
    const budget = this.budget();
    if (!budget || !this.nameForm?.valid) {
      return;
    }

    this.isLoading.set(true);
    this.api.updateBudget(budget.id, {
      name: this.nameForm.value.name,
      version: budget.version
    }).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.cancelNameEdit();
        this.notifications.showSuccess('Budget renamed successfully');
      },
      error: error => {
        this.isLoading.set(false);
        this.notifications.handleError(error, 'Failed to rename budget');
      }
    });
  }

  // --- Owners editing ---

  protected toggleOwnersEdit(): void {
    if (this.isOwnersEditMode()) {
      this.cancelOwnersEdit();
      return;
    }

    const budget = this.budget();
    if (budget) {
      this.selectedOwnerIds.set(new Set(budget.owners.map(owner => owner.id)));
    }
    this.isOwnersEditMode.set(true);
  }

  protected cancelOwnersEdit(): void {
    this.isOwnersEditMode.set(false);
  }

  protected toggleOwnerSelection(ownerId: string, event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    if (checked) {
      this.selectedOwnerIds.update(ids => { ids.add(ownerId); return new Set(ids); });
    } else {
      this.selectedOwnerIds.update(ids => { ids.delete(ownerId); return new Set(ids); });
    }
  }

  protected saveOwners(): void {
    const budget = this.budget();
    if (!budget) {
      return;
    }

    const ownerIds = Array.from(this.selectedOwnerIds());
    if (ownerIds.length === 0) {
      this.notifications.showError('Please select at least one owner.');
      return;
    }

    const request: ChangeBudgetOwnersRequest = {
      budget: {
        id: budget.id,
        version: budget.version
      },
      ownerIds
    };

    this.isLoading.set(true);
    this.api.changeBudgetOwners(request).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.isOwnersEditMode.set(false);
        this.notifications.showSuccess('Budget owners updated successfully');
      },
      error: error => {
        this.isLoading.set(false);
        this.notifications.handleError(error, 'Failed to update budget owners');
      }
    });
  }

  // --- YAML import/export ---

  protected downloadYaml(): void {
    const budget = this.budget();
    if (!budget) {
      return;
    }
    if (this.selectedYamlScope === 'logbook' && !this.effectiveYamlLogbookName()) {
      this.notifications.showError('Please select a logbook criteria to export.');
      return;
    }

    const download$ = this.selectedYamlScope === 'tagging'
      ? this.api.downloadTaggingCriteriaYaml(budget.id)
      : this.selectedYamlScope === 'transfer'
        ? this.api.downloadTransferCriteriaYaml(budget.id)
        : this.selectedYamlScope === 'logbook'
          ? this.api.downloadLogbookCriterionYaml(budget.id, this.effectiveYamlLogbookName())
          : this.api.downloadBudgetYaml(budget.id);

    download$.subscribe({
      next: blob => {
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = this.getYamlFilename();
        document.body.appendChild(a);
        a.click();
        window.URL.revokeObjectURL(url);
        document.body.removeChild(a);
      },
      error: error => {
        this.notifications.handleError(error, 'Failed to download YAML');
      }
    });
  }

  protected uploadYaml(): void {
    const budget = this.budget();
    if (!budget) {
      return;
    }
    if (this.selectedYamlScope === 'logbook' && !this.effectiveYamlLogbookName()) {
      this.notifications.showError('Please select a logbook criteria to import.');
      return;
    }

    const input = document.createElement('input');
    input.type = 'file';
    input.accept = '.yaml,.yml';
    input.onchange = (event: any) => {
      const file = event.target?.files?.[0];
      if (!file) {
        return;
      }

      const reader = new FileReader();
      reader.onload = e => {
        const yamlContent = e.target?.result as string;
        if (!yamlContent) {
          this.notifications.showError('Failed to read file content');
          return;
        }

        this.isLoading.set(true);
        const upload$ = this.selectedYamlScope === 'tagging'
          ? this.api.uploadTaggingCriteriaYaml(budget.id, yamlContent)
          : this.selectedYamlScope === 'transfer'
            ? this.api.uploadTransferCriteriaYaml(budget.id, yamlContent)
            : this.selectedYamlScope === 'logbook'
              ? this.api.uploadLogbookCriterionYaml(budget.id, this.effectiveYamlLogbookName(), yamlContent)
              : this.api.uploadBudgetYaml(budget.id, yamlContent);

        upload$.subscribe({
          next: () => {
            this.isLoading.set(false);
            this.notifications.showSuccess('YAML imported successfully');
          },
          error: error => {
            this.isLoading.set(false);
            this.notifications.handleError(error, 'Failed to upload YAML');
          }
        });
      };
      reader.onerror = () => {
        this.notifications.showError('Failed to read file');
      };
      reader.readAsText(file);
    };
    input.click();
  }

  // --- Deletion ---

  protected deleteBudget(): void {
    const budget = this.budget();
    if (!budget) {
      return;
    }

    const confirmed = confirm('Are you sure you want to delete this budget? This action cannot be undone.');
    if (confirmed) {
      this.isLoading.set(true);
      this.api.removeBudget(budget.id, budget.version).subscribe({
        next: () => {
          this.isLoading.set(false);
          this.notifications.showSuccess('Budget deleted successfully');
          this.router.navigate(['/']);
        },
        error: error => {
          this.isLoading.set(false);
          this.notifications.handleError(error, 'Failed to delete budget');
        }
      });
    }
  }

  private getYamlFilename(): string {
    const budget = this.budget();
    if (!budget) {
      return 'budget.yaml';
    }

    if (this.selectedYamlScope === 'tagging') {
      return `budget-${budget.name}-tagging-criteria.yaml`;
    }

    if (this.selectedYamlScope === 'transfer') {
      return `budget-${budget.name}-transfer-criteria.yaml`;
    }

    if (this.selectedYamlScope === 'logbook') {
      const name = this.effectiveYamlLogbookName().replace(/\s+/g, '-').toLowerCase();
      return `budget-${budget.name}-logbook-${name || 'criteria'}.yaml`;
    }

    return `budget-${budget.name}.yaml`;
  }
}
