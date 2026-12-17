import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Component } from '@angular/core';

import { I18nService } from './i18n.service';
import { TranslatePipe } from './translate.pipe';
import { TranslatePluralPipe } from './translate-plural.pipe';

@Component({
  standalone: true,
  imports: [TranslatePipe, TranslatePluralPipe],
  template: `
    <span data-testid="simple">{{ 'common.save' | translate }}</span>
    <span data-testid="params">{{ 'budgetDetail.configuredCount' | translate: { count: 5 } }}</span>
    <span data-testid="plural">{{ 'operationsList.totalCount' | translatePlural: 5 }}</span>
  `,
})
class TranslatePipeTestComponent {}

describe('TranslatePipe', () => {
  let fixture: ComponentFixture<TranslatePipeTestComponent>;
  let i18n: I18nService;

  const text = (testId: string): string =>
    (fixture.nativeElement as HTMLElement).querySelector(`[data-testid="${testId}"]`)!.textContent!.trim();

  beforeEach(async () => {
    localStorage.setItem('budget-app-language', 'en');
    TestBed.configureTestingModule({ imports: [TranslatePipeTestComponent] });
    i18n = TestBed.inject(I18nService);
    fixture = TestBed.createComponent(TranslatePipeTestComponent);
    fixture.detectChanges();
  });

  it('translates keys in templates', () => {
    expect(text('simple')).toBe('Save');
    expect(text('params')).toBe('5 configured');
    expect(text('plural')).toBe('Total: 5 operations');
  });

  it('re-renders translations when the language changes', () => {
    expect(text('simple')).toBe('Save');

    i18n.setLocale('ru');
    fixture.detectChanges();

    expect(text('simple')).toBe('Сохранить');
    expect(text('plural')).toContain('операций');
  });
});
