// Forecast models matching the forecasting API contract
// (api/v0.1/budget/{budgetId}/forecast). Money, error and range shapes are
// shared with the rest of the API and reused from the budget models.
import { IError, MoneyResponse, NamedRangeResponse } from '../../budget/models';

export type { IError, MoneyResponse, NamedRangeResponse };

/** One typed-in expected value for a concrete date range. */
export interface ExpectedSpanModel {
  from: string;
  till: string;
  amount: MoneyResponse;
  tolerance: number;
}

/** Targets a logbook row (matched by description) and holds per-span expected values. */
export interface ExpectationModel {
  targetCriterion: string;
  note?: string | null;
  spans: ExpectedSpanModel[];
}

export interface ExpectationsResponse {
  budgetId: string;
  version: string;
  expectations: ExpectationModel[];
}

/** Replace-all expectations update; `version` is the budget version for optimistic concurrency. */
export interface UpdateExpectationsRequest {
  budgetId: string;
  version: string;
  expectations: ExpectationModel[];
}

export interface ForecastCellResponse {
  /** Null when an aggregate would mix currencies (snapshot structural rows). */
  actual: MoneyResponse | null;
  /** Null when no expectation span covers the corresponding range. */
  expected: MoneyResponse | null;
  deviation: MoneyResponse | null;
  /** Null when no expectation span covers the corresponding range. */
  isMatched: boolean | null;
}

/** Criteria tree row; `cells[i]` corresponds to `ranges[i]` of the response. */
export interface ForecastRowResponse {
  description: string;
  note?: string | null;
  /** Null when an aggregate would mix currencies. */
  sum: MoneyResponse | null;
  children: ForecastRowResponse[];
  cells: ForecastCellResponse[];
}

export interface ForecastResponse {
  ranges: NamedRangeResponse[];
  rows: ForecastRowResponse[];
  warnings: IError[];
}

export interface SnapshotListItemResponse {
  id: string;
  name: string;
  createdAt: string;
  from: string;
  till: string;
  /** Present when the server exposes the snapshot row version for optimistic deletes. */
  version?: string;
}

export interface SnapshotResponse {
  id: string;
  name: string;
  createdAt: string;
  logbookCriteria: string;
  outputCurrency: string;
  ranges: NamedRangeResponse[];
  rows: ForecastRowResponse[];
}

export interface SaveSnapshotRequest {
  name: string;
  /** When omitted, the server falls back to the bounds of the budget expectations. */
  from?: string;
  till?: string;
  cronExpression?: string;
  logbookCriteria?: string;
  outputCurrency?: string;
}

export interface ComparisonCellResponse {
  range: NamedRangeResponse;
  previousExpected: MoneyResponse | null;
  previousActual: MoneyResponse | null;
  currentExpected: MoneyResponse | null;
  currentActual: MoneyResponse | null;
  actualDrift: MoneyResponse | null;
  wasMatched: boolean | null;
  isMatched: boolean | null;
}

export interface ComparisonRowResponse {
  description: string;
  cells: ComparisonCellResponse[];
}

export interface ForecastComparisonResponse {
  snapshotId: string;
  rows: ComparisonRowResponse[];
  /** Warnings produced while recomputing the current forecast (e.g. criterion no longer found). */
  warnings?: IError[];
}
