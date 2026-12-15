import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { signal } from '@angular/core';
import { LogbookCriteriaComponent } from './logbook-criteria.component';
import { BudgetApiService } from '../budget-api.service';
import { BudgetResponse } from '../models';

describe('LogbookCriteriaComponent', () => {
  let component: LogbookCriteriaComponent;
  let fixture: ComponentFixture<LogbookCriteriaComponent>;
  let budgets: ReturnType<typeof signal<BudgetResponse[]>>;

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
        subcriteria: [
          { description: 'Food', type: 'Including', tags: ['food'] },
          { description: 'Anything', isUniversal: true }
        ]
      },
      { description: 'Default', isUniversal: true }
    ]
  };

  beforeEach(async () => {
    budgets = signal<BudgetResponse[]>([testBudget]);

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
            updateBudget: () => of(void 0)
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
});
