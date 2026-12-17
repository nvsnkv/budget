import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withXhr } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ForecastApiService } from './forecast-api.service';
import { AppConfigService } from '../../config/app-config.service';
import { ExpectationModel, SaveSnapshotRequest, UpdateExpectationsRequest } from './models';

describe('ForecastApiService', () => {
  let service: ForecastApiService;
  let httpMock: HttpTestingController;
  const appConfigStub = { apiUrl: 'https://api.test' };
  const budgetId = '123';
  const baseUrl = `${appConfigStub.apiUrl}/api/v0.1`;
  const forecastUrl = `${baseUrl}/budget/${budgetId}/forecast`;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withXhr()),
        provideHttpClientTesting(),
        ForecastApiService,
        { provide: AppConfigService, useValue: appConfigStub }
      ]
    });

    service = TestBed.inject(ForecastApiService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('should expand cron into named ranges with window params', () => {
    service.getRanges(budgetId, new Date('2026-01-01T00:00:00.000Z'), new Date('2026-12-31T00:00:00.000Z'), '0 0 1 * *').subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/ranges`);
    expect(req.request.params.get('from')).toBe('2026-01-01T00:00:00.000Z');
    expect(req.request.params.get('till')).toBe('2026-12-31T00:00:00.000Z');
    expect(req.request.params.get('cronExpression')).toBe('0 0 1 * *');
    expect(req.request.withCredentials).toBe(true);
    req.flush([]);
  });

  it('should omit absent window params when getting ranges', () => {
    service.getRanges(budgetId).subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/ranges`);
    expect(req.request.params.keys()).toEqual([]);
    req.flush([]);
  });

  it('should get expectations', () => {
    const response = { budgetId, version: 'v1', expectations: [] };
    service.getExpectations(budgetId).subscribe(data => expect(data).toEqual(response));

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/expectations`);
    expect(req.request.withCredentials).toBe(true);
    req.flush(response);
  });

  it('should replace all expectations via PUT with the budget version', () => {
    const expectations: ExpectationModel[] = [
      {
        targetCriterion: 'Rent',
        note: null,
        spans: [{ from: '2026-01-01T00:00:00Z', till: '2026-02-01T00:00:00Z', amount: { value: -50000, currencyCode: 'RUB' }, tolerance: 100 }]
      }
    ];
    const request: UpdateExpectationsRequest = { budgetId, version: 'v1', expectations };

    service.updateExpectations(budgetId, request).subscribe();

    const req = httpMock.expectOne(req => req.method === 'PUT' && req.url === `${forecastUrl}/expectations`);
    expect(req.request.body).toEqual(request);
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    expect(req.request.withCredentials).toBe(true);
    req.flush(null);
  });

  it('should get the computed forecast with all filter params', () => {
    service.getForecast(
      budgetId,
      new Date('2026-01-01T00:00:00.000Z'),
      new Date('2026-12-31T23:59:59.999Z'),
      '0 0 1 * *',
      'Expenses',
      'USD'
    ).subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === forecastUrl);
    expect(req.request.params.get('from')).toBe('2026-01-01T00:00:00.000Z');
    expect(req.request.params.get('till')).toBe('2026-12-31T23:59:59.999Z');
    expect(req.request.params.get('cronExpression')).toBe('0 0 1 * *');
    expect(req.request.params.get('logbookCriteria')).toBe('Expenses');
    expect(req.request.params.get('outputCurrency')).toBe('USD');
    expect(req.request.withCredentials).toBe(true);
    req.flush({ ranges: [], rows: [], warnings: [] });
  });

  it('should omit empty forecast params', () => {
    service.getForecast(budgetId).subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === forecastUrl);
    expect(req.request.params.keys()).toEqual([]);
    req.flush({ ranges: [], rows: [], warnings: [] });
  });

  it('should save a snapshot with the current view params', () => {
    const request: SaveSnapshotRequest = {
      name: 'Year end',
      from: '2026-01-01T00:00:00.000Z',
      till: '2026-12-31T23:59:59.999Z',
      cronExpression: '0 0 1 * *',
      logbookCriteria: 'Expenses',
      outputCurrency: 'RUB'
    };
    const response = { id: 's-1', name: 'Year end', createdAt: '2026-12-01T00:00:00Z', logbookCriteria: 'Expenses', outputCurrency: 'RUB', ranges: [], rows: [] };

    service.saveSnapshot(budgetId, request).subscribe(data => expect(data).toEqual(response));

    const req = httpMock.expectOne(req => req.method === 'POST' && req.url === `${forecastUrl}/snapshots`);
    expect(req.request.body).toEqual(request);
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    expect(req.request.withCredentials).toBe(true);
    req.flush(response);
  });

  it('should list snapshots', () => {
    const response = [{ id: 's-1', name: 'Year end', createdAt: '2026-12-01T00:00:00Z', from: '2026-01-01T00:00:00Z', till: '2026-12-31T00:00:00Z' }];
    service.listSnapshots(budgetId).subscribe(data => expect(data).toEqual(response));

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/snapshots`);
    expect(req.request.withCredentials).toBe(true);
    req.flush(response);
  });

  it('should get a single snapshot', () => {
    service.getSnapshot(budgetId, 's-1').subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/snapshots/s-1`);
    expect(req.request.withCredentials).toBe(true);
    req.flush({ id: 's-1', name: 'Year end', createdAt: '2026-12-01T00:00:00Z', logbookCriteria: '', outputCurrency: 'RUB', ranges: [], rows: [] });
  });

  it('should delete a snapshot with its version', () => {
    service.deleteSnapshot(budgetId, 's-1', 'v2').subscribe();

    const req = httpMock.expectOne(req => req.method === 'DELETE' && req.url === `${forecastUrl}/snapshots/s-1`);
    expect(req.request.params.get('version')).toBe('v2');
    expect(req.request.withCredentials).toBe(true);
    req.flush(null);
  });

  it('should omit the version param when deleting without a version', () => {
    service.deleteSnapshot(budgetId, 's-1').subscribe();

    const req = httpMock.expectOne(req => req.method === 'DELETE' && req.url === `${forecastUrl}/snapshots/s-1`);
    expect(req.request.params.keys()).toEqual([]);
    req.flush(null);
  });

  it('should get the snapshot comparison', () => {
    service.getComparison(budgetId, 's-1').subscribe();

    const req = httpMock.expectOne(req => req.method === 'GET' && req.url === `${forecastUrl}/snapshots/s-1/comparison`);
    expect(req.request.withCredentials).toBe(true);
    req.flush({ snapshotId: 's-1', current: { ranges: [], rows: [], warnings: [] }, rows: [] });
  });
});
