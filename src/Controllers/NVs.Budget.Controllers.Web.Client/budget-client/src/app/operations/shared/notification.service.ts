import { Injectable, inject } from '@angular/core';
import { TuiDialogService } from '@taiga-ui/core';
import { Observable } from 'rxjs';

import { I18nService } from '../../i18n/i18n.service';

@Injectable({
  providedIn: 'root'
})
export class NotificationService {
  private readonly dialogService = inject(TuiDialogService);
  private readonly i18n = inject(I18nService);

  showError(message: string): Observable<any> {
    return this.dialogService.open(message, {
      label: this.i18n.translate('notifications.error'),
      size: 'm',
      closable: true,
      dismissible: true
    });
  }

  showSuccess(message: string): Observable<any> {
    return this.dialogService.open(message, {
      label: this.i18n.translate('notifications.success'),
      size: 's',
      closable: true,
      dismissible: true
    });
  }

  showWarning(message: string): Observable<any> {
    return this.dialogService.open(message, {
      label: this.i18n.translate('notifications.warning'),
      size: 'm',
      closable: true,
      dismissible: true
    });
  }

  confirm(message: string, title?: string): Observable<boolean> {
    return new Observable(observer => {
      this.dialogService.open(message, {
        label: title ?? this.i18n.translate('notifications.confirm'),
        size: 'm',
        closable: true,
        dismissible: true
      }).subscribe({
        next: () => {
          observer.next(true);
          observer.complete();
        },
        error: () => {
          observer.next(false);
          observer.complete();
        }
      });
    });
  }

  handleError(error: any, defaultMessage: string): string {
    let errorMessage = defaultMessage;

    if (error.status === 400 && Array.isArray(error.error)) {
      const errors = error.error as any[];
      errorMessage = errors.map(e => e.message || e).join('; ');
    } else if (error.error?.message) {
      errorMessage = error.error.message;
    }

    return errorMessage;
  }
}
