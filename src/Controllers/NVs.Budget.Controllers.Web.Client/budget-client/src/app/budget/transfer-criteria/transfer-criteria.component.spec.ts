import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { signal } from '@angular/core';
import { TransferCriteriaComponent } from './transfer-criteria.component';
import { BudgetApiService } from '../budget-api.service';
import { BudgetResponse } from '../models';

describe('TransferCriteriaComponent', () => {
  let component: TransferCriteriaComponent;
  let fixture: ComponentFixture<TransferCriteriaComponent>;
  let budgets: ReturnType<typeof signal<BudgetResponse[]>>;

  const testBudget: BudgetResponse = {
    id: 'test-id',
    name: 'Test Budget',
    version: '1',
    owners: [],
    taggingCriteria: [],
    transferCriteria: [
      { accuracy: 'Exact', comment: 'Card to card', criterion: 'o => o.Amount.Amount < 0' }
    ],
    logbookCriteria: [{ description: 'Default', isUniversal: true }]
  };

  beforeEach(async () => {
    budgets = signal<BudgetResponse[]>([testBudget]);

    await TestBed.configureTestingModule({
      imports: [TransferCriteriaComponent],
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
            updateTransferCriteria: () => of(void 0)
          }
        }
      ]
    })
    .compileComponents();

    fixture = TestBed.createComponent(TransferCriteriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should render existing criteria in read mode', () => {
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Card to card');
    expect(element.textContent).toContain('Exact');
  });

  it('should enter edit mode with a form row per criterion', () => {
    const element = fixture.nativeElement as HTMLElement;
    const editButton = Array.from(element.querySelectorAll('button'))
      .find(b => b.textContent?.includes('Edit Criteria')) as HTMLButtonElement;

    editButton.click();
    fixture.detectChanges();

    expect(element.querySelectorAll('select').length).toBe(1);
  });
});
