import { TestBed } from '@angular/core/testing';

import { I18nService } from './i18n.service';

describe('I18nService', () => {
  let service: I18nService;

  const setNavigatorLanguage = (language: string): void => {
    vi.spyOn(window.navigator, 'language', 'get').mockReturnValue(language);
  };

  beforeEach(() => {
    localStorage.removeItem('budget-app-language');
    TestBed.configureTestingModule({});
    service = TestBed.inject(I18nService);
  });

  afterEach(() => {
    localStorage.removeItem('budget-app-language');
    vi.restoreAllMocks();
  });

  it('defaults to English when no stored preference and browser is not Russian', () => {
    setNavigatorLanguage('en-US');
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    expect(TestBed.inject(I18nService).locale()).toBe('en');
  });

  it('detects Russian browser language', () => {
    setNavigatorLanguage('ru-RU');
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    expect(TestBed.inject(I18nService).locale()).toBe('ru');
  });

  it('restores the stored preference', () => {
    localStorage.setItem('budget-app-language', 'ru');
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    expect(TestBed.inject(I18nService).locale()).toBe('ru');
  });

  it('translates a key in English', () => {
    expect(service.translate('common.save')).toBe('Save');
  });

  it('switches language and translates the same key in Russian', () => {
    expect(service.translate('common.save')).toBe('Save');

    service.setLocale('ru');

    expect(service.locale()).toBe('ru');
    expect(service.translate('common.save')).toBe('Сохранить');
  });

  it('persists the selected language', () => {
    service.setLocale('ru');
    expect(localStorage.getItem('budget-app-language')).toBe('ru');
  });

  it('sets the html lang attribute', () => {
    service.setLocale('ru');
    expect(document.documentElement.getAttribute('lang')).toBe('ru');
  });

  it('interpolates params', () => {
    expect(service.translate('budgetDetail.configuredCount', { count: 3 })).toBe('3 configured');
  });

  it('falls back to the key itself when translation is missing', () => {
    expect(service.translate('some.unknown.key' as never)).toBe('some.unknown.key');
  });

  it('handles Russian plural forms', () => {
    service.setLocale('ru');

    expect(service.translatePlural('operationsList.totalCount', 1)).toBe('Всего: 1 операция');
    expect(service.translatePlural('operationsList.totalCount', 2)).toBe('Всего: 2 операции');
    expect(service.translatePlural('operationsList.totalCount', 5)).toBe('Всего: 5 операций');
    // 21 and 31 are in the "one" category in Russian (only 11-14 are "many")
    expect(service.translatePlural('operationsList.totalCount', 21)).toBe('Всего: 21 операция');
    expect(service.translatePlural('operationsList.totalCount', 11)).toBe('Всего: 11 операций');
  });

  it('handles English plural forms', () => {
    expect(service.translatePlural('operationsList.totalCount', 1)).toBe('Total: 1 operation');
    expect(service.translatePlural('operationsList.totalCount', 3)).toBe('Total: 3 operations');
  });
});
