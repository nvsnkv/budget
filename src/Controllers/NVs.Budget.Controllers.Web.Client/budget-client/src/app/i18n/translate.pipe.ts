import { inject, Pipe, PipeTransform } from '@angular/core';

import { TranslationKey } from './dictionaries/en';
import { I18nService, TranslationParams } from './i18n.service';

/**
 * Translates a dictionary key into the currently selected language.
 * Usage: {{ 'common.save' | translate }} or {{ 'import.duplicates' | translate: {count: 3} }}
 *
 * The pipe is impure on purpose: transform() reads the locale signal, which
 * makes every view using the pipe refresh when the user switches language
 * (zoneless change detection re-runs impure pipes on refresh).
 */
@Pipe({
  name: 'translate',
  standalone: true,
  pure: false
})
export class TranslatePipe implements PipeTransform {
  private readonly i18n = inject(I18nService);

  transform(key: TranslationKey, params?: TranslationParams): string {
    return this.i18n.translate(key, params);
  }
}
