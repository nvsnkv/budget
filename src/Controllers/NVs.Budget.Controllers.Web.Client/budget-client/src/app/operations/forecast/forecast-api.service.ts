import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
import { AppConfigService } from '../../config/app-config.service';
import {
  ExpectationsResponse,
  ForecastComparisonResponse,
  ForecastResponse,
  NamedRangeResponse,
  SaveSnapshotRequest,
  SnapshotListItemResponse,
  SnapshotResponse,
  UpdateExpectationsRequest
} from './models';

/**
 * Client for the forecasting API: api/v0.1/budget/{budgetId}/forecast.
 * Expectations are budget configuration replaced as a whole (optimistic
 * concurrency via the budget version); snapshots are stored history.
 */
@Injectable({
  providedIn: 'root'
})
export class ForecastApiService {
  public readonly baseUrl: string;

  private static readonly jsonHeaders = new HttpHeaders().set('Content-Type', 'application/json');

  constructor(
    private http: HttpClient,
    private configService: AppConfigService
  ) {
    this.baseUrl = this.configService.apiUrl + '/api/v0.1';
  }

  /**
   * Cron-expanded named ranges for a window; powers the span editor preview.
   */
  getRanges(
    budgetId: string,
    from?: Date,
    till?: Date,
    cronExpression?: string
  ): Observable<NamedRangeResponse[]> {
    return this.http.get<NamedRangeResponse[]>(
      `${this.baseUrl}/budget/${budgetId}/forecast/ranges`,
      { params: this.buildWindowParams(from, till, cronExpression), withCredentials: true }
    );
  }

  /**
   * Current expectations of the budget (with the budget version for updates).
   */
  getExpectations(budgetId: string): Observable<ExpectationsResponse> {
    return this.http.get<ExpectationsResponse>(
      `${this.baseUrl}/budget/${budgetId}/forecast/expectations`,
      { withCredentials: true }
    );
  }

  /**
   * Replace all expectations of the budget (204 on success).
   */
  updateExpectations(budgetId: string, request: UpdateExpectationsRequest): Observable<void> {
    return this.http.put<void>(
      `${this.baseUrl}/budget/${budgetId}/forecast/expectations`,
      request,
      { headers: ForecastApiService.jsonHeaders, withCredentials: true }
    );
  }

  /**
   * Computed forecast: ranges, criteria tree rows with expected/actual/deviation cells, warnings.
   */
  getForecast(
    budgetId: string,
    from?: Date,
    till?: Date,
    cronExpression?: string,
    logbookCriteria?: string,
    outputCurrency?: string
  ): Observable<ForecastResponse> {
    const params: Record<string, string> = this.buildWindowParams(from, till, cronExpression);
    if (logbookCriteria) {
      params['logbookCriteria'] = logbookCriteria;
    }
    if (outputCurrency) {
      params['outputCurrency'] = outputCurrency;
    }

    return this.http.get<ForecastResponse>(
      `${this.baseUrl}/budget/${budgetId}/forecast`,
      { params, withCredentials: true }
    );
  }

  /**
   * Compute the forecast for the given view parameters and store it as a snapshot (201).
   */
  saveSnapshot(budgetId: string, request: SaveSnapshotRequest): Observable<SnapshotResponse> {
    return this.http.post<SnapshotResponse>(
      `${this.baseUrl}/budget/${budgetId}/forecast/snapshots`,
      request,
      { headers: ForecastApiService.jsonHeaders, withCredentials: true }
    );
  }

  listSnapshots(budgetId: string): Observable<SnapshotListItemResponse[]> {
    return this.http.get<SnapshotListItemResponse[]>(
      `${this.baseUrl}/budget/${budgetId}/forecast/snapshots`,
      { withCredentials: true }
    );
  }

  getSnapshot(budgetId: string, snapshotId: string): Observable<SnapshotResponse> {
    return this.http.get<SnapshotResponse>(
      `${this.baseUrl}/budget/${budgetId}/forecast/snapshots/${snapshotId}`,
      { withCredentials: true }
    );
  }

  /**
   * Remove a snapshot; `version` is the snapshot row version when the server
   * exposes one (omitted otherwise).
   */
  deleteSnapshot(budgetId: string, snapshotId: string, version?: string): Observable<void> {
    return this.http.delete<void>(
      `${this.baseUrl}/budget/${budgetId}/forecast/snapshots/${snapshotId}`,
      { params: version ? { version } : undefined, withCredentials: true }
    );
  }

  /**
   * Snapshot vs freshly recomputed forecast over the snapshot's stored ranges.
   */
  getComparison(budgetId: string, snapshotId: string): Observable<ForecastComparisonResponse> {
    return this.http.get<ForecastComparisonResponse>(
      `${this.baseUrl}/budget/${budgetId}/forecast/snapshots/${snapshotId}/comparison`,
      { withCredentials: true }
    );
  }

  private buildWindowParams(from?: Date, till?: Date, cronExpression?: string): Record<string, string> {
    const params: Record<string, string> = {};
    if (from) {
      params['from'] = from.toISOString();
    }
    if (till) {
      params['till'] = till.toISOString();
    }
    if (cronExpression) {
      params['cronExpression'] = cronExpression;
    }
    return params;
  }
}
