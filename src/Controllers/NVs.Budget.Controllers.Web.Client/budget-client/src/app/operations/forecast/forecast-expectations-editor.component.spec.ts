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
          }
        ]
      }
    ]
  };

  const ranges = [
    { name: '01/01', from: '2026-01-01T00:00:00Z', till: '2026-02-01T00:00:00Z' },
    { name: '01/02', from: '2026-02-01T00:00:00Z', till: '2026-03-01T00:00:00Z' }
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
      getRanges: vi.fn(() => of(ranges)),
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
      { description: 'Rent', label: 'Spending — Rent' },
      { description: 'Food', label: 'Spending — Food — Groceries' }
    ]);
    fixture.detectChanges();
  });

  function click(testId: string): void {
    (fixture.nativeElement.querySelector(`[data-testid="${testId}"]`) as HTMLElement).click();
    fixture.detectChanges();
  }

  function setControlValue(testId: string, value: string): void {
    const input = fixture.nativeElement.querySelector(`[data-testid="${testId}"]`) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('should create and list existing expectations', () => {
    expect(fixture.componentInstance).toBeTruthy();
    expect(forecastApiMock['getExpectations']).toHaveBeenCalledWith('b-1');

    const list = fixture.nativeElement.querySelector('.expectations-list') as HTMLElement;
    expect(list.textContent).toContain('Rent');
  });

  it('should render an amount and tolerance input for every generated span', () => {
    click('expectation-add');

    const form = fixture.nativeElement.querySelector('[data-testid="expectation-editor"]') as HTMLElement;
    expect(form).not.toBeNull();

    setControlValue('span-window-from', '2026-01-01');
    setControlValue('span-window-till', '2026-03-01');
    click('expectation-generate');

    const amounts = Array.from(fixture.nativeElement.querySelectorAll('[data-testid="span-amount"]')) as HTMLInputElement[];
    const tolerances = Array.from(fixture.nativeElement.querySelectorAll('[data-testid="span-tolerance"]')) as HTMLInputElement[];
    expect(amounts.length).toBe(2);
    expect(tolerances.length).toBe(2);
  });

  it('should prefill generated spans from an edited expectation with the same bounds', () => {
    click('expectation-edit');
    click('expectation-generate');

    const amounts = Array.from(fixture.nativeElement.querySelectorAll('[data-testid="span-amount"]')) as HTMLInputElement[];
    expect(Number(amounts[0].value)).toBe(-50000);
    expect(Number(amounts[1].value)).toBe(-50000);
  });

  it('should save the full expectations list on submit', () => {
    click('expectation-edit');
    click('expectation-generate');
    click('expectation-save');

    expect(forecastApiMock['updateExpectations']).toHaveBeenCalledWith('b-1', {
      budgetId: 'b-1',
      version: 'v1',
      expectations: expect.any(Array)
    });
  });
  it('should pre-populate the window from the view dates when adding', () => {
    fixture.componentRef.setInput('initialFrom', '2026-01-01');
    fixture.componentRef.setInput('initialTill', '2026-12-31');
    fixture.detectChanges();
    click('expectation-add');

    expect(fixture.componentInstance.form.get('windowFrom')?.value).toBe('2026-01-01');
    expect(fixture.componentInstance.form.get('windowTill')?.value).toBe('2026-12-31');
  });
});
