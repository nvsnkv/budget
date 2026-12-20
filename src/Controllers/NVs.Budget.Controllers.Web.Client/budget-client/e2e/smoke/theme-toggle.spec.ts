import { expect, test } from '@playwright/test';
import { mockAuthenticatedApi } from '../fixtures/api-mocks';

// Playwright gives every test a fresh browser context (empty localStorage,
// en-US locale, light color scheme preference), so the app starts in light theme.

test.describe('theme toggle smoke', () => {
  test('switches the theme from the header button and persists after reload', async ({ page }) => {
    await mockAuthenticatedApi(page);
    await page.goto('/budget/budget-1/operations', { waitUntil: 'domcontentloaded' });

    const root = page.locator('tui-root');

    // light by default
    await expect(root).not.toHaveAttribute('tuiTheme', 'dark');

    // toggle to dark
    await page.locator('button[aria-label="Switch to dark theme"]').click();
    await expect(root).toHaveAttribute('tuiTheme', 'dark');
    expect(await page.evaluate(() => localStorage.getItem('budget-app-theme'))).toBe('dark');

    // the choice persists across reloads
    await page.reload({ waitUntil: 'domcontentloaded' });
    await expect(page.locator('tui-root')).toHaveAttribute('tuiTheme', 'dark');

    // and back to light
    await page.locator('button[aria-label="Switch to light theme"]').click();
    await expect(page.locator('tui-root')).not.toHaveAttribute('tuiTheme', 'dark');
    expect(await page.evaluate(() => localStorage.getItem('budget-app-theme'))).toBe('light');
  });

  test('theme toggle keeps working on the forecast snapshots page', async ({ page }) => {
    await mockAuthenticatedApi(page);
    await page.route('**/api/v0.1/budget/*/forecast/snapshots*', route =>
      route.fulfill({ contentType: 'application/json', body: JSON.stringify([]) }));

    // a throwing view aborts change-detection passes and freezes the whole UI,
    // so surface template errors (e.g. NG0950) as failures
    const consoleErrors: string[] = [];
    page.on('console', message => {
      if (message.type() === 'error') {
        consoleErrors.push(message.text());
      }
    });

    await page.goto('/budget/budget-1/operations/forecast/snapshots', { waitUntil: 'domcontentloaded' });

    // the page renders (a broken page would abort change detection and freeze the UI)
    await expect(page.getByTestId('back-to-forecast')).toBeVisible();

    await page.locator('button[aria-label="Switch to dark theme"]').click();
    await expect(page.locator('tui-root')).toHaveAttribute('tuiTheme', 'dark');

    expect(consoleErrors.filter(text => text.includes('NG0950'))).toEqual([]);
  });
});
