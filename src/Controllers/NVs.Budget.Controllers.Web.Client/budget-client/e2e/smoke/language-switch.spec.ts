import { expect, test } from '@playwright/test';
import { mockAuthenticatedApi } from '../fixtures/api-mocks';

// Playwright gives every test a fresh browser context (empty localStorage,
// en-US locale), so the app starts in English by default with no cleanup needed.

test.describe('language switch smoke', () => {
  test('switches UI language from the header selector and persists after reload', async ({ page }) => {
    await mockAuthenticatedApi(page);
    await page.goto('/budget/budget-1/operations', { waitUntil: 'domcontentloaded' });

    // English by default
    const operationsTitle = page.getByTestId('operations-page-title');
    await expect(operationsTitle).toHaveText('Operations');
    await expect(page.getByTestId('nav-link-logbook')).toHaveText('logbook');

    // switch to Russian via the header selector
    await page.getByTestId('language-selector').click();
    await page.getByTestId('language-option-ru').click();

    // UI re-renders in Russian without a page reload
    await expect(operationsTitle).toHaveText('Операции');
    await expect(page.getByTestId('nav-link-logbook')).toHaveText('журнал');
    await expect(page.getByTestId('nav-link-transfers')).toHaveText('переводы');

    // the choice persists across reloads
    await page.reload({ waitUntil: 'domcontentloaded' });
    await expect(operationsTitle).toHaveText('Операции');
    expect(await page.evaluate(() => localStorage.getItem('budget-app-language'))).toBe('ru');
    expect(await page.evaluate(() => document.documentElement.getAttribute('lang'))).toBe('ru');
  });

  test('switches back to English from Russian', async ({ page }) => {
    // boot the app with a stored Russian preference
    await page.addInitScript(() => localStorage.setItem('budget-app-language', 'ru'));
    await mockAuthenticatedApi(page);
    await page.goto('/budget/budget-1/operations', { waitUntil: 'domcontentloaded' });

    const operationsTitle = page.getByTestId('operations-page-title');
    await expect(operationsTitle).toHaveText('Операции');

    await page.getByTestId('language-selector').click();
    await page.getByTestId('language-option-en').click();

    await expect(operationsTitle).toHaveText('Operations');
    expect(await page.evaluate(() => localStorage.getItem('budget-app-language'))).toBe('en');
  });
});
