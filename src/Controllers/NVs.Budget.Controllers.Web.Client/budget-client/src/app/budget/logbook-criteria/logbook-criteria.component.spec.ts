import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { signal } from '@angular/core';
import { LogbookCriteriaComponent } from './logbook-criteria.component';
import { BudgetApiService } from '../budget-api.service';
import { BudgetNotificationsService } from '../shared/budget-notifications.service';
import { BudgetResponse, UpdateBudgetRequest } from '../models';

describe('LogbookCriteriaComponent', () => {
  let component: LogbookCriteriaComponent;
  let fixture: ComponentFixture<LogbookCriteriaComponent>;
  let budgets: ReturnType<typeof signal<BudgetResponse[]>>;
  let updateBudget: ReturnType<typeof vi.fn>;

  const testBudget: BudgetResponse = {
    id: 'test-id',
    name: 'Test Budget',
    version: '1',
    owners: [],
    taggingCriteria: [],
    transferCriteria: [],
    logbookCriteria: [
      {
        description: 'Expenses',
        note: 'Day-to-day spending, transfers excluded',
        subcriteria: [
          { description: 'Food', type: 'Including', tags: ['food'], note: 'Groceries and restaurants' },
          { description: 'Anything', isUniversal: true }
        ]
      },
      { description: 'Default', isUniversal: true }
    ]
  };

  beforeEach(async () => {
    budgets = signal<BudgetResponse[]>([testBudget]);
    updateBudget = vi.fn(() => of(void 0));

    await TestBed.configureTestingModule({
      imports: [LogbookCriteriaComponent],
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
            updateBudget
          }
        },
        {
          provide: BudgetNotificationsService,
          useValue: {
            showSuccess: vi.fn(),
            showError: vi.fn(),
            handleError: vi.fn()
          }
        }
      ]
    })
    .compileComponents();

    fixture = TestBed.createComponent(LogbookCriteriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should render selected criteria with nested subcriteria in read mode', () => {
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Expenses');
    expect(element.textContent).toContain('Food');
    expect(element.textContent).toContain('Universal (matches all operations)');
  });

  it('should render criteria descriptions in read mode', () => {
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Day-to-day spending, transfers excluded');
    expect(element.textContent).toContain('Groceries and restaurants');
  });

  it('should render recursive editor for the selected criterion', () => {
    const element = fixture.nativeElement as HTMLElement;
    const editButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Edit Criteria')) as HTMLButtonElement;

    editButton.click();
    fixture.detectChanges();

    expect(element.querySelectorAll('.logbook-node').length).toBeGreaterThan(0);
    // Top-level node plus one node per subcriterion.
    expect(element.querySelectorAll('.subcriterion-card').length).toBe(2);
  });

  it('should populate the description field from the stored note', () => {
    const element = fixture.nativeElement as HTMLElement;
    const editButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Edit Criteria')) as HTMLButtonElement;

    editButton.click();
    fixture.detectChanges();

    // The description textarea is the first textarea of the edited node
    const rootNote = element.querySelector('textarea') as HTMLTextAreaElement;
    expect(rootNote.value).toBe('Day-to-day spending, transfers excluded');

    const foodCard = element.querySelector('.subcriterion-card') as HTMLElement;
    const foodNote = foodCard.querySelector('textarea') as HTMLTextAreaElement;
    expect(foodNote.value).toBe('Groceries and restaurants');
  });

  it('should include descriptions in the save payload', () => {
    const element = fixture.nativeElement as HTMLElement;
    const editButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Edit Criteria')) as HTMLButtonElement;

    editButton.click();
    fixture.detectChanges();

    const saveButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Save')) as HTMLButtonElement;
    saveButton.click();

    expect(updateBudget).toHaveBeenCalled();
    const request = updateBudget.mock.calls[0][1] as UpdateBudgetRequest;
    expect(request.logbookCriteria).toBeDefined();
    const expenses = request.logbookCriteria!.find(c => c.description === 'Expenses');
    expect(expenses?.note).toBe('Day-to-day spending, transfers excluded');
    const food = expenses?.subcriteria?.find(c => c.description === 'Food');
    expect(food?.note).toBe('Groceries and restaurants');
    const anything = expenses?.subcriteria?.find(c => c.description === 'Anything');
    expect(anything?.note).toBeUndefined();
  });
});
