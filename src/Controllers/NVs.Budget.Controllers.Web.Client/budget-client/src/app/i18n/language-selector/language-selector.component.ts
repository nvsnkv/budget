import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { TuiButton, TuiDataList, TuiDropdown, TuiIcon } from '@taiga-ui/core';

import { I18nService, Locale } from '../i18n.service';
import { TranslatePipe } from '../translate.pipe';

interface LanguageOption {
  readonly locale: Locale;
  /** Endonym - always shown in its own language, never translated. */
  readonly name: string;
}

@Component({
  selector: 'app-language-selector',
  templateUrl: './language-selector.component.html',
  styleUrls: ['./language-selector.component.less'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TuiButton, TuiDataList, TuiDropdown, TuiIcon, TranslatePipe]
})
export class LanguageSelectorComponent {
  private readonly i18n = inject(I18nService);

  readonly locale = this.i18n.locale;
  readonly dropdownOpen = signal(false);

  readonly options: LanguageOption[] = [
    { locale: 'en', name: 'English' },
    { locale: 'ru', name: 'Русский' }
  ];

  select(locale: Locale): void {
    this.i18n.setLocale(locale);
    this.dropdownOpen.set(false);
  }
}
