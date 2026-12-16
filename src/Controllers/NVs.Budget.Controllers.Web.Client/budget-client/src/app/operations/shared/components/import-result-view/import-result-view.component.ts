import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { TuiButton, TuiTitle } from '@taiga-ui/core';
import { ImportResultResponse, OperationResponse, RegisterTransferRequest, TransferResponse } from '../../../../budget/models';
import { OperationsTableComponent } from '../../../operations-table/operations-table.component';
import { TransfersTableComponent } from '../../../transfers-table/transfers-table.component';
import { NotificationService } from '../../notification.service';
import { OperationsHelperService } from '../../operations-helper.service';
import { OperationsApiService } from '../../../operations-api.service';
import { OperationResultComponent } from '../operation-result/operation-result.component';
import { I18nService } from '../../../../i18n/i18n.service';
import { TranslatePipe } from '../../../../i18n/translate.pipe';
import { TranslatePluralPipe } from '../../../../i18n/translate-plural.pipe';

@Component({
  selector: 'app-import-result-view',
  standalone: true,
  imports: [TuiButton, TuiTitle, OperationsTableComponent, TransfersTableComponent, OperationResultComponent, TranslatePipe, TranslatePluralPipe],
  templateUrl: './import-result-view.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['./import-result-view.component.less']
})
export class ImportResultViewComponent {
  readonly budgetId = input.required<string>();
  readonly result = input<ImportResultResponse | null>(null);

  readonly registeredOperations = signal<OperationResponse[]>([]);
  readonly registeredTransfers = signal<TransferResponse[]>([]);
  readonly unregisteredTransfers = signal<TransferResponse[]>([]);
  readonly duplicatesList = signal<OperationResponse[][]>([]);

  readonly hasTransfers = computed(() => this.registeredTransfers().length > 0 || this.unregisteredTransfers().length > 0);

  isMutating = signal(false);
  showDuplicates = false;

  private readonly operationsApi = inject(OperationsApiService);
  private readonly operationsHelper = inject(OperationsHelperService);
  private readonly notificationService = inject(NotificationService);
  private readonly i18n = inject(I18nService);

  constructor() {
    effect(() => {
      const result = this.result();
      this.registeredOperations.set(result?.registeredOperations ? [...result.registeredOperations] : []);
      this.registeredTransfers.set(result?.registeredTransfers ? [...result.registeredTransfers] : []);
      this.unregisteredTransfers.set(result?.unregisteredTransfers ? [...result.unregisteredTransfers] : []);
      this.duplicatesList.set(result?.duplicates ? [...result.duplicates] : []);
      this.showDuplicates = false;
    });
  }

  toggleDuplicates(): void {
    this.showDuplicates = !this.showDuplicates;
  }

  onUpdateOperations(operations: OperationResponse[]): void {
    this.isMutating.set(true);

    this.operationsHelper.updateOperations(this.budgetId(), operations).subscribe({
      next: result => {
        this.isMutating.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map(e => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.updateFailedWith', { message: errorMessage })).subscribe();
          return;
        }

        this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.updated', operations.length)).subscribe();
        this.operationsApi.triggerRefresh(this.budgetId());
      },
      error: error => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.updateFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onDeleteOperations(operations: OperationResponse[]): void {
    const count = operations.length;
    if (count === 0) {
      return;
    }

    const confirmMessage = this.i18n.translatePlural('operationsList.deleteConfirmation', count);
    if (!confirm(confirmMessage)) {
      return;
    }

    this.isMutating.set(true);

    this.operationsHelper.deleteOperations(this.budgetId(), operations.map(operation => operation.id)).subscribe({
      next: result => {
        this.isMutating.set(false);

        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map((e: any) => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.deleteFailedWith', { message: errorMessage })).subscribe();
          return;
        }

        this.notificationService.showSuccess(this.i18n.translatePlural('operationsList.deleted', count)).subscribe();
        const deletedIds = new Set(operations.map(operation => operation.id));
        this.registeredOperations.update(operations => operations.filter(operation => !deletedIds.has(operation.id)));
        this.operationsApi.triggerRefresh(this.budgetId());
      },
      error: error => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.deleteFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onUpdateOperationNote(operation: OperationResponse): void {
    const current = this.registeredOperations().find(o => o.id === operation.id);
    const previousNotes = current?.notes ?? '';

    this.operationsHelper.updateOperation(this.budgetId(), operation).subscribe({
      next: result => {
        if (result.errors && result.errors.length > 0) {
          const errorMessage = result.errors.map(e => e.message || this.i18n.translate('common.unknownError')).join('; ');
          this.notificationService.showError(this.i18n.translate('operationsList.notesFailedWith', { message: errorMessage })).subscribe();
          if (current) {
            current.notes = previousNotes;
          }
          return;
        }

        this.operationsApi.triggerRefresh(this.budgetId());
      },
      error: error => {
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('operationsList.notesFailed'));
        this.notificationService.showError(errorMessage).subscribe();
        if (current) {
          current.notes = previousNotes;
        }
      }
    });
  }

  onTransferRegistered(transfer: TransferResponse): void {
    this.isMutating.set(true);

    const request: RegisterTransferRequest = {
      sourceId: transfer.sourceId,
      sinkId: transfer.sinkId,
      comment: transfer.comment,
      accuracy: transfer.accuracy,
      fee: transfer.fee
    };

    this.operationsApi.registerTransfers(this.budgetId(), { transfers: [request] }).subscribe({
      next: () => {
        this.isMutating.set(false);
        this.notificationService.showSuccess(this.i18n.translate('importResult.transferRegistered')).subscribe();
        this.unregisteredTransfers.update(transfers => transfers.filter(t => t.sourceId !== transfer.sourceId));
        this.registeredTransfers.update(transfers => [...transfers, transfer]);
        this.operationsApi.triggerRefresh(this.budgetId());
      },
      error: error => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('importResult.transferRegisterFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }

  onTransferDeleted(transfer: TransferResponse): void {
    const confirmMessage = this.i18n.translate('importResult.unregisterTransferConfirm', {
      source: transfer.source.description,
      sink: transfer.sink.description,
      fee: `${transfer.fee.value} ${transfer.fee.currencyCode}`
    });

    if (!confirm(confirmMessage)) {
      return;
    }

    this.isMutating.set(true);

    this.operationsApi.removeTransfers(this.budgetId(), {
      sourceIds: [transfer.sourceId],
      all: false
    }).subscribe({
      next: () => {
        this.isMutating.set(false);
        this.notificationService.showSuccess(this.i18n.translate('importResult.transferUnregistered')).subscribe();
        this.registeredTransfers.update(transfers => transfers.filter(t => t.sourceId !== transfer.sourceId));
        this.unregisteredTransfers.update(transfers => [...transfers, transfer]);
        this.operationsApi.triggerRefresh(this.budgetId());
      },
      error: error => {
        this.isMutating.set(false);
        const errorMessage = this.notificationService.handleError(error, this.i18n.translate('importResult.transferUnregisterFailed'));
        this.notificationService.showError(errorMessage).subscribe();
      }
    });
  }
}
