import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { provideTaiga } from '@taiga-ui/core';

import { ForecastViewComponent } from './forecast-view.component';
import { ForecastApiService } from './forecast-api.service';
import { BudgetApiService } from '../../budget/budget-api.service';
import { NotificationService } from '../shared/notification.service';
import { BudgetResponse } from '../../budget/models';
import { ForecastResponse } from './models';

describe('ForecastViewComponent', () => {
  const money = (value: number) => ({ value, currencyCode: 'RUB' });

  const budget: BudgetResponse = {
    id: 'b-1',
    name: 'Test budget',
    version: 'v1',
    owners: [],
    taggingCriteria: [],
    transferCriteria: [],
    logbookCriteria: [
      {
        description: 'Expenses',
        subcriteria: [
          { description: 'Food', subcriteria: [{ description: 'Groceries' }] },
          { description: 'Transport' }
        ]
      },
      { description: 'Default' }
    ]
  };

  const forecast: ForecastResponse = {
    ranges: [
      { name: '01/01', from: '2026-01-01T00:00:00Z', till: '2026-02-01T00:00:00Z' },
      { name: '01/02', from: '2026-02-01T00:00:00Z', till: '2026-03-01T00:00:00Z' }
    ],
    rows: [
      {
        description: 'Expenses',
        note: null,
        sum: money(-150000),
        children: [
          {
            description: 'Rent',
            note: null,
            sum: money(-100000),
            children: [],
            cells: [
              { actual: money(-100000), expected: money(-50000), deviation: money(50000), isMatched: false },
              { actual: money(-50000), expected: money(-50000), deviation: money(0), isMatched: true }
            ]
          },
          {
            description: 'Food',
            note: null,
            sum: money(-50000),
            children: [],
            cells: [
              { actual: money(-50000), expected: null, deviation: null, isMatched: null },
              { actual: money(0), expected: null, deviation: null, isMatched: null }
            ]
          }
        ],
        cells: [
          { actual: money(-150000), expected: null, deviation: null, isMatched: null },
          { actual: money(-100000), expected: null, deviation: null, isMatched: null }
        ]
      }
    ],
    warnings: []
  };

  let forecastApiMock: Record<string, ReturnType<typeof vi.fn>>;
  let notificationMock: Record<string, ReturnType<typeof vi.fn>>;

  beforeAll(() => {
    Object.defineProperty(window, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        onchange: null,
        addListener: vi.fn(),
        removeListener: vi.fn(),
        addEventListener: vi.fn(),
        removeEventListener: vi.fn(),
        dispatchEvent: vi.fn(),
      }),
    });
  });

  function createComponent(
    forecastResponse: ForecastResponse = forecast,
    queryParams: Record<string, string> = {}
  ): ComponentFixture<ForecastViewComponent> {
    forecastApiMock = {
      getForecast: vi.fn(() => of(forecastResponse)),
      getRanges: vi.fn(() => of([])),
      getExpectations: vi.fn(() => of({ budgetId: 'b-1', version: 'v1', expectations: [] })),
      updateExpectations: vi.fn(() => of(void 0)),
      saveSnapshot: vi.fn(() => of(null)),
      listSnapshots: vi.fn(() => of([])),
      getSnapshot: vi.fn(() => of(null)),
      deleteSnapshot: vi.fn(() => of(void 0)),
      getComparison: vi.fn(() => of(null))
    };
    notificationMock = {
      showSuccess: vi.fn(() => of(undefined)),
      showError: vi.fn(() => of(undefined)),
      showWarning: vi.fn(() => of(undefined)),
      confirm: vi.fn(() => of(true)),
      handleError: vi.fn(() => 'Error')
    };

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [ForecastViewComponent],
      providers: [
        provideTaiga(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { params: { budgetId: 'b-1' }, queryParams } }
        },
        { provide: ForecastApiService, useValue: forecastApiMock },
        { provide: BudgetApiService, useValue: { getBudgetById: vi.fn(() => of(budget)) } },
        { provide: NotificationService, useValue: notificationMock }
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(ForecastViewComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('should create and load the forecast for the route budget', () => {
    const fixture = createComponent();
    const component = fixture.componentInstance;

    expect(component).toBeTruthy();
    expect(component.budgetId).toBe('b-1');
    expect(forecastApiMock['getForecast']).toHaveBeenCalledWith(
      'b-1',
      expect.any(Date),
      expect.any(Date),
      '0 0 1 * *',
      'Expenses',
      'RUB'
    );
  });

  it('should flatten criteria tree rows with levels', () => {
    const fixture = createComponent();
    const component = fixture.componentInstance;

    expect(component.rows().map(row => row.level)).toEqual([0, 1, 1]);
    expect(component.rows().map(row => row.path)).toEqual(['Expenses', 'Expenses/Rent', 'Expenses/Food']);
  });

  it('should collapse child rows until the parent is expanded', () => {
    const fixture = createComponent();
    const component = fixture.componentInstance;

    component.toggleRow('Expenses');
    expect(component.rows().map(row => row.description)).toEqual(['Expenses']);

    component.toggleRow('Expenses');
    expect(component.rows().map(row => row.description)).toEqual(['Expenses', 'Rent', 'Food']);
  });

  it('should apply the mismatch class exactly when isMatched is false and highlighting is on', () => {
    const fixture = createComponent();
    const component = fixture.componentInstance;
    fixture.detectChanges();

    const rows = Array.from(fixture.nativeElement.querySelectorAll('tbody tr')) as HTMLTableRowElement[];
    expect(rows.map(row => row.getAttribute('data-level'))).toEqual(['0', '1', '1']);

    const rootCells = Array.from(rows[0].querySelectorAll('td.data-cell'));
    const rentCells = Array.from(rows[1].querySelectorAll('td.data-cell'));
    const foodCells = Array.from(rows[2].querySelectorAll('td.data-cell'));

    // Toggle is on by default: the unmatched cell is red, the matched one is green.
    expect(rentCells[0].classList.contains('mismatch')).toBe(true);
    expect(rentCells[0].classList.contains('matched')).toBe(false);
    expect(rentCells[1].classList.contains('matched')).toBe(true);
    expect(rentCells[1].classList.contains('mismatch')).toBe(false);

    // Cells without an expectation covering the range get no accent at all.
    expect(rootCells[0].classList.contains('mismatch')).toBe(false);
    expect(rootCells[0].classList.contains('matched')).toBe(false);
    expect(foodCells[0].classList.contains('mismatch')).toBe(false);
    expect(foodCells[0].classList.contains('matched')).toBe(false);

    // Turning the toggle off removes only the red accent.
    component.highlightMismatch.set(false);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('td.data-cell.mismatch').length).toBe(0);
    const rentCellsAfter = Array.from(
      (fixture.nativeElement.querySelectorAll('tbody tr')[1] as HTMLTableRowElement).querySelectorAll('td.data-cell')
    );
    expect(rentCellsAfter[1].classList.contains('matched')).toBe(true);
  });

  it('should render the expected amount only when present', () => {
    const fixture = createComponent();
    fixture.detectChanges();

    const rows = Array.from(fixture.nativeElement.querySelectorAll('tbody tr')) as HTMLTableRowElement[];
    const rentCells = Array.from(rows[1].querySelectorAll('td.data-cell'));
    const foodCells = Array.from(rows[2].querySelectorAll('td.data-cell'));

    const expectedValue = rentCells[0].querySelector('.expected-value');
    expect(expectedValue?.textContent?.trim()).toBe('-50 000.00');
    expect(rentCells[0].querySelector('.sum-value')?.textContent?.trim()).toBe('-100 000.00');

    expect(foodCells[0].querySelector('.expected-value')).toBeNull();
  });

  it('should render range columns from the response', () => {
    const fixture = createComponent();
    fixture.detectChanges();

    const headers = Array.from(fixture.nativeElement.querySelectorAll('thead th')) as HTMLTableCellElement[];
    expect(headers.map(th => th.textContent?.trim())).toEqual(['Category', '01/01', '01/02']);
  });

  it('should render warnings in an in-page panel', () => {
    const withWarnings: ForecastResponse = {
      ...forecast,
      warnings: [{ message: 'Unknown target criterion: Rent' }]
    };

    const fixture = createComponent(withWarnings);
    fixture.detectChanges();

    const panel = fixture.nativeElement.querySelector('[data-testid="forecast-warnings"]') as HTMLElement;
    expect(panel).toBeTruthy();
    expect(panel.textContent).toContain('Unknown target criterion: Rent');
    expect(notificationMock['showWarning']).toHaveBeenCalled();
  });

  it('should restore filters from query params', () => {
    const fixture = createComponent(forecast, {
      from: '2025-01-01',
      till: '2025-12-31',
      cronExpression: '0 0 1 1 *',
      logbookCriteria: 'Default',
      outputCurrency: 'USD'
    });
    const component = fixture.componentInstance;

    expect(component.fromDate).toBe('2025-01-01');
    expect(component.tillDate).toBe('2025-12-31');
    expect(component.cronExpression).toBe('0 0 1 1 *');
    expect(component.selectedLogbookCriteria).toBe('Default');
    expect(component.outputCurrency).toBe('USD');
    expect(forecastApiMock['getForecast']).toHaveBeenCalledWith(
      'b-1',
      expect.any(Date),
      expect.any(Date),
      '0 0 1 1 *',
      'Default',
      'USD'
    );
  });

  it('should offer nested logbook criteria as expectation targets with path labels', () => {
    const fixture = createComponent(forecast, {});
    const component = fixture.componentInstance;

    expect(component.criteriaTargets()).toEqual([
      { description: 'Expenses', label: 'Expenses' },
      { description: 'Food', label: 'Expenses — Food' },
      { description: 'Groceries', label: 'Expenses — Food — Groceries' },
      { description: 'Transport', label: 'Expenses — Transport' },
      { description: 'Default', label: 'Default' }
    ]);
  });

  it('should save a snapshot of the current view', () => {
    const fixture = createComponent(forecast, {});
    const nameInput = fixture.nativeElement.querySelector('[data-testid="snapshot-name-input"]') as HTMLInputElement;
    nameInput.value = 'Year end';
    nameInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const saveButton = fixture.nativeElement.querySelector('[data-testid="snapshot-save-button"]') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(false);
    saveButton.click();
    fixture.detectChanges();

    expect(forecastApiMock['saveSnapshot']).toHaveBeenCalledWith(
      fixture.componentInstance.budgetId,
      expect.objectContaining({ name: 'Year end' })
    );
  });

  it('should link to the snapshots page', () => {
    const fixture = createComponent(forecast, {});
    const link = fixture.nativeElement.querySelector('[data-testid="all-snapshots-link"]') as HTMLAnchorElement;
    expect(link).not.toBeNull();
    expect(link.getAttribute('href')).toContain('/operations/forecast/snapshots');
  });

  it('should tolerate cleared dates when building snapshot filters', () => {
    const fixture = createComponent(forecast, {});
    const component = fixture.componentInstance;

    component.fromDate = '';
    component.tillDate = '';

    expect(() => component.currentFilters).not.toThrow();
    expect(component.currentFilters.from).toBeUndefined();
    expect(component.currentFilters.till).toBeUndefined();
  });
});
