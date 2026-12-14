import { Injectable, inject } from '@angular/core';
import { TuiDialogService } from '@taiga-ui/core';

interface HttpLikeError {
  status?: number;
  error?: unknown;
}

interface MessageLikeError {
  message?: string;
}

/** Dialog-based user feedback shared by the budget management screens. */
@Injectable({ providedIn: 'root' })
export class BudgetNotificationsService {
  private readonly dialogService = inject(TuiDialogService);

  showError(message: string): void {
    this.dialogService
      .open(message, { label: 'Error', size: 'm', closable: true, dismissible: true })
      .subscribe();
  }

  showSuccess(message: string): void {
    this.dialogService
      .open(message, { label: 'Success', size: 's', closable: true, dismissible: true })
      .subscribe();
  }

  handleError(error: unknown, defaultMessage: string): void {
    this.showError(this.resolveMessage(error, defaultMessage));
  }

  private resolveMessage(error: unknown, defaultMessage: string): string {
    const httpError = error as HttpLikeError | null;

    if (httpError?.status === 400 && Array.isArray(httpError.error)) {
      const errors = httpError.error as MessageLikeError[];
      const message = errors.map(e => e.message ?? JSON.stringify(e)).join('; ');
      if (message) {
        return message;
      }
    }

    const nestedMessage = (httpError?.error as MessageLikeError | undefined)?.message;
    return nestedMessage ?? defaultMessage;
  }
}
