import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { signal } from '@angular/core';
import { BudgetDetailComponent } from './budget-detail.component';
import { BudgetApiService } from '../budget-api.service';
import { BudgetResponse } from '../models';

describe('BudgetDetailComponent', () => {
  let component: BudgetDetailComponent;
  let fixture: ComponentFixture<BudgetDetailComponent>;
  let budgets: ReturnType<typeof signal<BudgetResponse[]>>;

  const testBudget: BudgetResponse = {
    id: 'test-id',
    name: 'Test Budget',
    version: '1',
    owners: [{ id: 'owner-1', name: 'Owner One' }],
    taggingCriteria: [{ tag: 'food', condition: "o => true" }],
    transferCriteria: [],
    logbookCriteria: [{ description: 'Default', isUniversal: true }]
  };

  beforeEach(async () => {
    budgets = signal<BudgetResponse[]>([testBudget]);

    await TestBed.configureTestingModule({
      imports: [BudgetDetailComponent],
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
            getOwners: () => of([]),
            updateBudget: () => of(void 0),
            removeBudget: () => of(void 0),
            changeBudgetOwners: () => of(void 0),
            downloadBudgetYaml: () => of(new Blob()),
            uploadBudgetYaml: () => of(void 0),
            downloadTaggingCriteriaYaml: () => of(new Blob()),
            uploadTaggingCriteriaYaml: () => of(void 0),
            downloadTransferCriteriaYaml: () => of(new Blob()),
            uploadTransferCriteriaYaml: () => of(void 0),
            downloadLogbookCriterionYaml: () => of(new Blob()),
            uploadLogbookCriterionYaml: () => of(void 0)
          }
        }
      ]
    })
    .compileComponents();

    fixture = TestBed.createComponent(BudgetDetailComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should show basic budget information', () => {
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Test Budget');
    expect(element.textContent).toContain('test-id');
    expect(element.textContent).toContain('Owner One');
  });

  it('should link to criteria screens', () => {
    const element = fixture.nativeElement as HTMLElement;
    const links = Array.from(element.querySelectorAll('a.criteria-link'));
    const hrefs = links.map(link => link.getAttribute('href'));

    expect(hrefs).toContain('/budget/test-id/details/tagging');
    expect(hrefs).toContain('/budget/test-id/details/transfers');
    expect(hrefs).toContain('/budget/test-id/details/logbook');
  });
});
