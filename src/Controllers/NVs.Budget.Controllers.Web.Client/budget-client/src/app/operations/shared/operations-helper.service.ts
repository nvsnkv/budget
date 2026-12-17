import { Injectable, inject } from '@angular/core';
import { Observable, switchMap, throwError } from 'rxjs';
import { I18nService } from '../../i18n/i18n.service';
import { OperationsApiService } from '../operations-api.service';
import { BudgetApiService } from '../../budget/budget-api.service';
import { OperationResponse, BudgetResponse, UpdateResultResponse, DeleteResultResponse } from '../../budget/models';

@Injectable({
  providedIn: 'root'
})
export class OperationsHelperService {
  private readonly i18n = inject(I18nService);

  constructor(
    private operationsApi: OperationsApiService,
    private budgetApi: BudgetApiService
  ) {}

  /**
   * Delete a single operation by ID
   */
  deleteOperation(budgetId: string, operationId: string): Observable<DeleteResultResponse> {
    return this.deleteOperations(budgetId, [operationId]);
  }

  /**
   * Delete multiple operations by IDs
   */
  deleteOperations(budgetId: string, operationIds: string[]): Observable<DeleteResultResponse> {
    const criteria = operationIds.length === 1
      ? `o => o.Id == Guid.Parse("${operationIds[0]}")`
      : `o => ${operationIds.map(id => `o.Id == Guid.Parse("${id}")`).join(' || ')}`;
    return this.operationsApi.removeOperations(budgetId, { criteria });
  }

  /**
   * Update a single operation
   */
  updateOperation(budgetId: string, operation: OperationResponse): Observable<UpdateResultResponse> {
    return this.updateOperations(budgetId, [operation]);
  }

  /**
   * Update multiple operations
   */
  updateOperations(budgetId: string, operations: OperationResponse[]): Observable<UpdateResultResponse> {
    return this.budgetApi.getAllBudgets().pipe(
      switchMap((budgetList: BudgetResponse[]) => {
        const budget = budgetList.find((b: BudgetResponse) => b.id === budgetId);
        
        if (!budget) {
          return throwError(() => new Error(this.i18n.translate('common.budgetNotFound')));
        }

        const request = {
          operations,
          budgetVersion: budget.version,
          transferConfidenceLevel: undefined,
          taggingMode: 'Skip'
        };

        return this.operationsApi.updateOperations(budgetId, request);
      })
    );
  }
}

