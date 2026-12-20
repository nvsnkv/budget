import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { provideTaiga } from '@taiga-ui/core';

import { ForecastExpectationsEditorComponent } from './forecast-expectations-editor.component';
import { ForecastApiService } from './forecast-api.service';
import { NotificationService } from '../shared/notification.service';
import { ExpectationsResponse } from './models';

describe('ForecastExpectationsEditorComponent', () => {
  const expectationsResponse: ExpectationsResponse = {
    budgetId: 'b-1',
    version: 'v1',
    expectations: [
      {
        targetCriterion: 'Rent',
        note: 'monthly rent',
        spans: [
          {
            from: '2026-01-01T00:00:00Z',
            till: '2026-02-01T00:00:00Z',
            amount: { value: -50000, currencyCode: 'RUB' },
            tolerance: 0
          },
          {
            from: '2026-02-01T00:00:00Z',
            till: '2026-03-01T00:00:00Z',
            amount: { value: -48000, currencyCode: 'RUB' },
            tolerance: 500
          }
        ]
      }
    ]
  };

  const generatedRanges = [
    { name: '01/03', from: '2026-03-01T00:00:00Z', till: '2026-04-01T00:00:00Z' },
    { name: '01/04', from: '2026-04-01T00:00:00Z', till: '2026-05-01T00:00:00Z' }
  ];

  let forecastApiMock: Record<string, ReturnType<typeof vi.fn>>;
  let notificationMock: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<ForecastExpectationsEditorComponent>;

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

  beforeEach(async () => {
    forecastApiMock = {
      getRanges: vi.fn(() => of(generatedRanges)),
      getExpectations: vi.fn(() => of(expectationsResponse)),
      updateExpectations: vi.fn(() => of(void 0))
    };
    notificationMock = {
      showSuccess: vi.fn(() => of(undefined)),
      showError: vi.fn(() => of(undefined)),
      showWarning: vi.fn(() => of(undefined)),
      confirm: vi.fn(() => of(true)),
      handleError: vi.fn(() => 'Error')
    };

    await TestBed.configureTestingModule({
      imports: [ForecastExpectationsEditorComponent],
      providers: [
        provideTaiga(),
        { provide: ForecastApiService, useValue: forecastApiMock },
        { provide: NotificationService, useValue: notificationMock }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ForecastExpectationsEditorComponent);
    fixture.componentRef.setInput('budgetId', 'b-1');
    fixture.componentRef.setInput('criteriaTargets', [
      { description: 'Spending', label: 'Spending' },
      { description: 'Rent', label: 'Spending — Rent' },
      { description: 'Food', label: 'Spending — Food' }
    ]);
    fixture.componentRef.setInput('initialFrom', '2026-03-01');
    fixture.componentRef.setInput('initialTill', '2026-05-01');
    fixture.detectChanges();
  });

  function rows(): HTMLElement[] {
    return Array.from(fixture.nativeElement.querySelectorAll('tbody tr')) as HTMLElement[];
  }

  function cellInputs(row: number, testId: string): HTMLInputElement[] {
    return Array.from(rows()[row].querySelectorAll(`[data-testid="${testId}"]`)) as HTMLInputElement[];
  }

  function type(input: HTMLInputElement, value: string): void {
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('should render stored expectations as tree rows with a column per stored span', () => {
    const matrix = fixture.nativeElement.querySelector('[data-testid="expectations-matrix"]') as HTMLElement;
    expect(matrix).not.toBeNull();

    // tree rows: Spending, Rent (expectation), Food
    expect(rows().length).toBe(3);
    expect(rows()[1].textContent).toContain('Rent');

    const amounts = cellInputs(1, 'span-amount');
    const tolerances = cellInputs(1, 'span-tolerance');
    expect(amounts.length).toBe(2);
    expect(tolerances.length).toBe(2);
    expect(Number(amounts[0].value)).toBe(-50000);
    expect(Number(amounts[1].value)).toBe(-48000);
    expect(Number(tolerances[1].value)).toBe(500);

    // plain criteria rows have no inputs, but offer targeting
    expect(cellInputs(0, 'span-amount').length).toBe(0);
    expect(rows()[2].querySelector('[data-testid="expectation-add-row"]')).not.toBeNull();
  });

  it('should pre-populate the window from the view dates and generate new columns', () => {
    const from = fixture.nativeElement.querySelector('[data-testid="span-window-from"]') as HTMLInputElement;
    const till = fixture.nativeElement.querySelector('[data-testid="span-window-till"]') as HTMLInputElement;
    expect(from.value).toBe('2026-03-01');
    expect(till.value).toBe('2026-05-01');

    (fixture.nativeElement.querySelector('[data-testid="expectation-generate"]') as HTMLElement).click();
    fixture.detectChanges();

    expect(forecastApiMock['getRanges']).toHaveBeenCalledWith('b-1', expect.any(Date), expect.any(Date), '0 0 1 * *');

    // generated columns replace the stored ones; empty cells are seeded from the row's last values
    const amounts = cellInputs(1, 'span-amount');
    expect(amounts.length).toBe(2);
    expect(Number(amounts[0].value)).toBe(-48000);
  });

  it('should save spans typed into the cells', () => {
    (rows()[2].querySelector('[data-testid="expectation-add-row"]') as HTMLElement).click();
    fixture.detectChanges();

    // Food became an expectation row (last in the tree)
    const foodRow = 2;
    type(cellInputs(foodRow, 'span-amount')[0], '-15000');
    type(cellInputs(foodRow, 'span-tolerance')[0], '250');

    (fixture.nativeElement.querySelector('[data-testid="expectation-save"]') as HTMLElement).click();

    expect(forecastApiMock['updateExpectations']).toHaveBeenCalledWith('b-1', {
      budgetId: 'b-1',
      version: 'v1',
      expectations: expect.arrayContaining([
        expect.objectContaining({
          targetCriterion: 'Food',
          spans: expect.arrayContaining([expect.objectContaining({
            from: '2026-01-01T00:00:00Z',
            amount: expect.objectContaining({ value: -15000, currencyCode: 'RUB' }),
            tolerance: 250
          })])
        }),
        expect.objectContaining({ targetCriterion: 'Rent' })
      ])
    });
  });

  it('should remove an expectation row after confirmation', () => {
    (rows()[1].querySelector('[data-testid="expectation-remove-row"]') as HTMLElement).click();
    fixture.detectChanges();

    expect(fixture.componentInstance.rows().length).toBe(0);
    expect(rows().length).toBe(3);
  });
});
