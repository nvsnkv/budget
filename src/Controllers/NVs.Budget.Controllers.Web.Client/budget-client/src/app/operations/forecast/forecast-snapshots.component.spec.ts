import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { provideTaiga } from '@taiga-ui/core';

import { ForecastSnapshotsComponent } from './forecast-snapshots.component';
import { ForecastApiService } from './forecast-api.service';
import { NotificationService } from '../shared/notification.service';
import { ComparisonCellResponse, ForecastComparisonResponse, SnapshotListItemResponse } from './models';

describe('ForecastSnapshotsComponent', () => {
  const money = (value: number) => ({ value, currencyCode: 'RUB' });

  const snapshots: SnapshotListItemResponse[] = [
    { id: 's-1', name: 'Year start', createdAt: '2026-01-01T10:00:00Z', from: '2026-01-01T00:00:00Z', till: '2026-12-31T00:00:00Z' }
  ];

  const comparison: ForecastComparisonResponse = {
    snapshotId: 's-1',
    rows: [
      {
        description: 'Rent',
        cells: [
          {
            range: { name: '01/01', from: '2026-01-01T00:00:00Z', till: '2026-02-01T00:00:00Z' },
            previousExpected: money(-50000),
            previousActual: money(-50000),
            currentExpected: money(-50000),
            currentActual: money(-60000),
            actualDrift: money(-10000),
            wasMatched: true,
            isMatched: false
          },
          {
            range: { name: '01/02', from: '2026-02-01T00:00:00Z', till: '2026-03-01T00:00:00Z' },
            previousExpected: money(-50000),
            previousActual: money(-50000),
            currentExpected: money(-50000),
            currentActual: money(-50000),
            actualDrift: money(0),
            wasMatched: true,
            isMatched: true
          },
          {
            range: { name: '01/03', from: '2026-03-01T00:00:00Z', till: '2026-04-01T00:00:00Z' },
            previousExpected: null,
            previousActual: null,
            currentExpected: null,
            currentActual: null,
            actualDrift: null,
            wasMatched: null,
            isMatched: null
          }
        ]
      }
    ]
  };

  let forecastApiMock: Record<string, ReturnType<typeof vi.fn>>;
  let notificationMock: Record<string, ReturnType<typeof vi.fn>>;
  let fixture: ComponentFixture<ForecastSnapshotsComponent>;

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
      getRanges: vi.fn(() => of([])),
      getExpectations: vi.fn(() => of(null)),
      updateExpectations: vi.fn(() => of(void 0)),
      getForecast: vi.fn(() => of(null)),
      saveSnapshot: vi.fn(() => of(null)),
      listSnapshots: vi.fn(() => of(snapshots)),
      getSnapshot: vi.fn(() => of(null)),
      deleteSnapshot: vi.fn(() => of(void 0)),
      getComparison: vi.fn(() => of(comparison))
    };
    notificationMock = {
      showSuccess: vi.fn(() => of(undefined)),
      showError: vi.fn(() => of(undefined)),
      showWarning: vi.fn(() => of(undefined)),
      confirm: vi.fn(() => of(true)),
      handleError: vi.fn(() => 'Error')
    };

    await TestBed.configureTestingModule({
      imports: [ForecastSnapshotsComponent],
      providers: [
        provideTaiga(),
        { provide: ForecastApiService, useValue: forecastApiMock },
        { provide: NotificationService, useValue: notificationMock }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ForecastSnapshotsComponent);
    fixture.componentRef.setInput('budgetId', 'b-1');
    fixture.componentRef.setInput('filters', {
      from: '2026-01-01T00:00:00.000Z',
      till: '2026-12-31T00:00:00.000Z',
      cronExpression: '0 0 1 * *',
      logbookCriteria: 'Expenses',
      outputCurrency: 'RUB'
    });
    fixture.detectChanges();
  });

  it('should create and list snapshots', () => {
    expect(fixture.componentInstance).toBeTruthy();
    expect(forecastApiMock['listSnapshots']).toHaveBeenCalledWith('b-1');

    const list = fixture.nativeElement.querySelector('[data-testid="snapshots-list"]') as HTMLElement;
    expect(list.textContent).toContain('Year start');
  });

  it('should mark mismatched and drifted cells red, matched cells green', () => {
    fixture.componentInstance.compareSnapshot(snapshots[0]);
    fixture.detectChanges();

    const cells = Array.from(fixture.nativeElement.querySelectorAll('[data-testid="comparison-cell"]')) as HTMLTableCellElement[];
    expect(cells.length).toBe(3);

    // Current value mismatches the expectation.
    expect(cells[0].classList.contains('mismatch')).toBe(true);
    expect(cells[0].classList.contains('matched')).toBe(false);

    // Matched with zero drift.
    expect(cells[1].classList.contains('matched')).toBe(true);
    expect(cells[1].classList.contains('mismatch')).toBe(false);

    // No data on either side — no accent.
    expect(cells[2].classList.contains('mismatch')).toBe(false);
    expect(cells[2].classList.contains('matched')).toBe(false);
  });

  it('should render warnings emitted with the comparison', () => {
    forecastApiMock['getComparison'] = vi.fn(() => of({
      ...comparison,
      warnings: [{ message: 'Criterion targeted by an expectation was not found in the logbook' }]
    }));

    fixture.componentInstance.compareSnapshot(snapshots[0]);
    fixture.detectChanges();

    const warnings = fixture.nativeElement.querySelector('[data-testid="comparison-warnings"]') as HTMLElement;
    expect(warnings).not.toBeNull();
    expect(warnings.textContent).toContain('Criterion targeted by an expectation was not found');
  });

  it('should mark matched cells red when the actual sum drifted', () => {
    const drifted: ComparisonCellResponse = {
      ...comparison.rows[0].cells[1],
      currentActual: money(-55000),
      actualDrift: money(-5000),
      isMatched: true
    };

    expect(fixture.componentInstance.cellState(drifted)).toBe('mismatch');
  });

  it('should render previous and current expected and actual values with drift', () => {
    fixture.componentInstance.compareSnapshot(snapshots[0]);
    fixture.detectChanges();

    const cell = (fixture.nativeElement.querySelectorAll('[data-testid="comparison-cell"]')[0]) as HTMLTableCellElement;
    const text = cell.textContent ?? '';

    expect(text).toContain('-50 000.00');
    expect(text).toContain('-60 000.00');
    expect(text).toContain('-10 000.00');

    const headers = Array.from(fixture.nativeElement.querySelectorAll('thead th')) as HTMLTableCellElement[];
    expect(headers.map(th => th.textContent?.trim())).toEqual(['Category', '01/01', '01/02', '01/03']);
  });

  it('should save a snapshot with the current view filters', () => {
    const nameInput = fixture.nativeElement.querySelector('[data-testid="snapshot-name-input"]') as HTMLInputElement;
    nameInput.value = 'Year end';
    nameInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const saveButton = fixture.nativeElement.querySelector('[data-testid="snapshot-save-button"]') as HTMLButtonElement;
    expect(saveButton.disabled).toBe(false);
    saveButton.click();
    fixture.detectChanges();

    expect(forecastApiMock['saveSnapshot']).toHaveBeenCalledWith('b-1', {
      name: 'Year end',
      from: '2026-01-01T00:00:00.000Z',
      till: '2026-12-31T00:00:00.000Z',
      cronExpression: '0 0 1 * *',
      logbookCriteria: 'Expenses',
      outputCurrency: 'RUB'
    });
    expect(notificationMock['showSuccess']).toHaveBeenCalled();
  });
});
