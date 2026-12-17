import { Injectable, signal } from '@angular/core';

import { en, PluralKeyPrefix, TranslationKey } from './dictionaries/en';
import { ru } from './dictionaries/ru';

export type Locale = 'en' | 'ru';
export type TranslationParams = Record<string, string | number>;

const LOCALE_STORAGE_KEY = 'budget-app-language';

/**
 * Runtime UI localization. English is the source of truth; Russian covers
 * the same key set (enforced by the compiler via Record<TranslationKey, string>).
 *
 * The current language is exposed as a readonly signal so that all call sites
 * (templates via the impure TranslatePipe, computeds, TS code) re-render
 * when the user switches language - without a page reload.
 */
@Injectable({
  providedIn: 'root'
})
export class I18nService {
  private readonly currentLocale = signal<Locale>(getInitialLocale());

  readonly locale = this.currentLocale.asReadonly();

  constructor() {
    this.applyDocumentLang(this.currentLocale());
  }

  setLocale(locale: Locale): void {
    if (this.currentLocale() === locale) {
      return;
    }

    this.currentLocale.set(locale);
    try {
      localStorage.setItem(LOCALE_STORAGE_KEY, locale);
    } catch {
      // storage unavailable (private mode etc.) - selection lasts for this session only
    }
    this.applyDocumentLang(locale);
  }

  translate(key: TranslationKey, params?: TranslationParams): string {
    return this.interpolate(this.lookup(key), params);
  }

  /**
   * Translates a count-bearing label. Dictionary entries must exist for the
   * plural categories of both locales, e.g. `key.one` / `key.other` (English)
   * and `key.one` / `key.few` / `key.many` / `key.other` (Russian).
   * `{{count}}` is always available in the template.
   */
  translatePlural(keyPrefix: PluralKeyPrefix, count: number, params?: TranslationParams): string {
    const category = new Intl.PluralRules(this.currentLocale()).select(count);
    const dict = this.rawDictionary();
    const template =
      dict[`${keyPrefix}.${category}`] ??
      dict[`${keyPrefix}.other`] ??
      keyPrefix;

    return this.interpolate(template, { ...params, count });
  }

  private lookup(key: TranslationKey): string {
    const raw = this.rawDictionary()[key] ?? en[key] ?? key;
    return raw;
  }

  private rawDictionary(): Record<string, string> {
    return this.currentLocale() === 'ru' ? ru : en;
  }

  private interpolate(template: string, params?: TranslationParams): string {
    if (!params) {
      return template;
    }

    return template.replace(/\{\{(\w+)\}\}/g, (match, name: string) =>
      params[name] === undefined ? match : String(params[name])
    );
  }

  private applyDocumentLang(locale: Locale): void {
    document.documentElement.setAttribute('lang', locale);
  }
}

function getInitialLocale(): Locale {
  try {
    const stored = localStorage.getItem(LOCALE_STORAGE_KEY);
    if (stored === 'en' || stored === 'ru') {
      return stored;
    }
  } catch {
    // storage unavailable - fall back to browser language
  }

  const language = typeof navigator !== 'undefined' ? navigator.language : '';
  return language?.toLowerCase().startsWith('ru') ? 'ru' : 'en';
}
