import { Injectable, inject } from '@angular/core';
import { TuiDialogService } from '@taiga-ui/core';

import { I18nService } from '../../i18n/i18n.service';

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
  private readonly i18n = inject(I18nService);

  showError(message: string): void {
    this.dialogService
      .open(message, { label: this.i18n.translate('notifications.error'), size: 'm', closable: true, dismissible: true })
      .subscribe();
  }

  showSuccess(message: string): void {
    this.dialogService
      .open(message, { label: this.i18n.translate('notifications.success'), size: 's', closable: true, dismissible: true })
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
