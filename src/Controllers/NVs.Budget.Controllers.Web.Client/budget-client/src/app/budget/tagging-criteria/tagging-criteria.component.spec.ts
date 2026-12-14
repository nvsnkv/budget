import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { signal } from '@angular/core';
import { TaggingCriteriaComponent } from './tagging-criteria.component';
import { BudgetApiService } from '../budget-api.service';
import { BudgetResponse } from '../models';

describe('TaggingCriteriaComponent', () => {
  let component: TaggingCriteriaComponent;
  let fixture: ComponentFixture<TaggingCriteriaComponent>;
  let budgets: ReturnType<typeof signal<BudgetResponse[]>>;

  const testBudget: BudgetResponse = {
    id: 'test-id',
    name: 'Test Budget',
    version: '1',
    owners: [],
    taggingCriteria: [
      { tag: 'food', condition: "o => o.Description.Contains('Pizza')" },
      { tag: 'transport', condition: "o => o.Description.Contains('Bus')" }
    ],
    transferCriteria: [],
    logbookCriteria: [{ description: 'Default', isUniversal: true }]
  };

  beforeEach(async () => {
    budgets = signal<BudgetResponse[]>([testBudget]);

    await TestBed.configureTestingModule({
      imports: [TaggingCriteriaComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ budgetId: 'test-id' })) } },
        {
          provide: BudgetApiService,
          useValue: {
            budgets: budgets.asReadonly(),
            budgetsLoading: signal(false),
            budgetsError: signal(null),
            reloadBudgets: () => {},
            updateTaggingCriteria: () => of(void 0)
          }
        }
      ]
    })
    .compileComponents();

    fixture = TestBed.createComponent(TaggingCriteriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should render one table row per tagging criterion', () => {
    const element = fixture.nativeElement as HTMLElement;
    const rows = element.querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);

    const tags = Array.from(element.querySelectorAll('.tag-input')).map(i => (i as HTMLInputElement).value);
    expect(tags).toContain('food');
    expect(tags).toContain('transport');
  });

  it('should add an empty row on demand', () => {
    const element = fixture.nativeElement as HTMLElement;
    const addButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Add Criterion')) as HTMLButtonElement;

    addButton.click();
    fixture.detectChanges();

    expect(element.querySelectorAll('tbody tr').length).toBe(3);
  });

  it('should disable save until the form has valid changes', () => {
    const element = fixture.nativeElement as HTMLElement;
    const saveButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.trim() === 'Save') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);

    const addButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Add Criterion')) as HTMLButtonElement;
    addButton.click();
    fixture.detectChanges();

    // New row is empty and invalid: save must stay disabled.
    expect(saveButton.disabled).toBe(true);

    const row = element.querySelectorAll('tbody tr')[2];
    const tagInput = row.querySelector('input') as HTMLInputElement;
    tagInput.value = 'new-tag';
    tagInput.dispatchEvent(new Event('input'));
    const conditionInput = row.querySelector('textarea') as HTMLTextAreaElement;
    conditionInput.value = 'o => true';
    conditionInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(saveButton.disabled).toBe(false);
  });

  it('should enable save after removing a row without other changes', () => {
    const element = fixture.nativeElement as HTMLElement;
    const saveButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.trim() === 'Save') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);

    const removeButton = element.querySelector('tbody button') as HTMLButtonElement;
    removeButton.click();
    fixture.detectChanges();

    expect(element.querySelectorAll('tbody tr').length).toBe(1);
    expect(saveButton.disabled).toBe(false);
  });
});
