import { inject, Pipe, PipeTransform } from '@angular/core';

import { I18nService, TranslationParams } from './i18n.service';
import { PluralKeyPrefix } from './dictionaries/en';

/**
 * Translates a count-bearing label using locale plural rules.
 * Usage: {{ 'import.duplicates' | translatePlural: groups.length }}
 * Dictionary entries: keyPrefix.one / keyPrefix.few / keyPrefix.many / keyPrefix.other
 * (categories per locale; {{count}} is always interpolated).
 *
 * Impure on purpose, same as TranslatePipe.
 */
@Pipe({
  name: 'translatePlural',
  standalone: true,
  pure: false
})
export class TranslatePluralPipe implements PipeTransform {
  private readonly i18n = inject(I18nService);

  transform(keyPrefix: PluralKeyPrefix, count: number, params?: TranslationParams): string {
    return this.i18n.translatePlural(keyPrefix, count, params);
  }
}
