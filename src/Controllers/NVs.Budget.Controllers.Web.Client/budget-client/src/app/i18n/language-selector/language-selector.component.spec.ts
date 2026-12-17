import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideZonelessChangeDetection } from '@angular/core';

import { I18nService } from '../i18n.service';
import { LanguageSelectorComponent } from './language-selector.component';

/**
 * Note: the option list lives inside a tuiDropdown ng-template that only
 * renders through the Taiga portal host, so DOM-level interaction with the
 * dropdown is covered by the Playwright smoke test instead. These unit tests
 * verify the component state and its effect on the i18n service.
 */
describe('LanguageSelectorComponent', () => {
  let fixture: ComponentFixture<LanguageSelectorComponent>;
  let component: LanguageSelectorComponent;
  let i18n: I18nService;

  const button = (): HTMLButtonElement =>
    (fixture.nativeElement as HTMLElement).querySelector('[data-testid="language-selector"]') as HTMLButtonElement;

  beforeEach(async () => {
    localStorage.setItem('budget-app-language', 'en');
    TestBed.configureTestingModule({
      imports: [LanguageSelectorComponent],
      providers: [provideZonelessChangeDetection()],
    });

    fixture = TestBed.createComponent(LanguageSelectorComponent);
    component = fixture.componentInstance;
    i18n = TestBed.inject(I18nService);
    await fixture.whenStable();
  });

  afterEach(() => {
    localStorage.removeItem('budget-app-language');
  });

  it('renders the globe button with a translated aria-label', () => {
    expect(button()).toBeTruthy();
    expect(button().getAttribute('aria-label')).toBe('Select language');
  });

  it('offers English and Russian endonyms', () => {
    expect(component.options.map(o => o.name)).toEqual(['English', 'Русский']);
  });

  it('switches the app language and persists the choice', () => {
    component.select('ru');
    fixture.detectChanges();

    expect(i18n.locale()).toBe('ru');
    expect(localStorage.getItem('budget-app-language')).toBe('ru');
    expect(button().getAttribute('aria-label')).toBe('Выбрать язык');
  });

  it('closes the dropdown after selection', () => {
    component.dropdownOpen.set(true);
    component.select('ru');
    fixture.detectChanges();

    expect(component.dropdownOpen()).toBe(false);
  });

  it('ignores repeated selection of the current language', () => {
    component.select('en');

    expect(i18n.locale()).toBe('en');
    expect(component.dropdownOpen()).toBe(false);
  });
});
