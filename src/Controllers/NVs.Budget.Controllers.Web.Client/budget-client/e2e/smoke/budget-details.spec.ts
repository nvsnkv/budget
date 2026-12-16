import { expect, test } from '@playwright/test';
import { defaultBudgets, mockAuthenticatedApi } from '../fixtures/api-mocks';

test.describe('budget details screens', () => {
  test('basic details screen shows name, owners and criteria links', async ({ page }) => {
    await mockAuthenticatedApi(page);
    await page.goto('/budget/budget-1/details', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('heading', { name: 'Household' })).toBeVisible();
    await expect(page.locator('.owners-list').getByText('E2E User')).toBeVisible();

    const taggingLink = page.locator('a.criteria-link', { hasText: 'Tagging Criteria' });
    await expect(taggingLink).toHaveAttribute('href', '/budget/budget-1/details/tagging');
    const transferLink = page.locator('a.criteria-link', { hasText: 'Transfer Criteria' });
    await expect(transferLink).toHaveAttribute('href', '/budget/budget-1/details/transfers');
    const logbookLink = page.locator('a.criteria-link', { hasText: 'Logbook Criteria' });
    await expect(logbookLink).toHaveAttribute('href', '/budget/budget-1/details/logbook');

    await expect(page.getByRole('button', { name: 'Download YAML' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Upload YAML' })).toBeVisible();
  });

  test('details context navigation shows criteria screen links', async ({ page }) => {
    await mockAuthenticatedApi(page);
    await page.goto('/budget/budget-1/details', { waitUntil: 'domcontentloaded' });

    await expect(page.getByTestId('nav-link-tagging criteria')).toBeVisible();
    await expect(page.getByTestId('nav-link-transfer criteria')).toBeVisible();
    await expect(page.getByTestId('nav-link-logbook criteria')).toBeVisible();
  });

  test('tagging criteria screen renders criteria as table rows', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          taggingCriteria: [
            { tag: 'food', condition: "o => o.Description.Contains('Pizza')" },
            { tag: 'transport', condition: "o => o.Description.Contains('Bus')" }
          ]
        }
      ]
    });
    await page.goto('/budget/budget-1/details/tagging', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('heading', { name: 'Tagging Criteria' })).toBeVisible();
    await expect(page.locator('tbody tr')).toHaveCount(2);
    await expect(page.locator('.tag-input').first()).toHaveValue('food');
    await expect(page.locator('.condition-input').first()).toHaveValue("o => o.Description.Contains('Pizza')");
  });

  test('transfer criteria screen lists existing criteria', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          transferCriteria: [
            { accuracy: 'Exact', comment: 'Card to card', criterion: 'o => true' }
          ]
        }
      ]
    });
    await page.goto('/budget/budget-1/details/transfers', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('heading', { name: 'Transfer Criteria' })).toBeVisible();
    await expect(page.getByText('Card to card')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Edit Criteria' })).toBeVisible();
  });

  test('logbook criteria screen shows empty state and edit entry point', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          logbookCriteria: [
            { description: 'Default', isUniversal: true }
          ]
        }
      ]
    });
    await page.goto('/budget/budget-1/details/logbook', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('heading', { name: 'Logbook Criteria' })).toBeVisible();
    await expect(page.getByText('Universal (matches all operations)')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Edit Criteria' })).toBeVisible();
  });

  test('logbook criteria screen shows and edits criterion description', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          logbookCriteria: [
            { description: 'Expenses', note: 'Day-to-day spending, transfers excluded', isUniversal: true }
          ]
        }
      ]
    });
    await page.goto('/budget/budget-1/details/logbook', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('heading', { name: 'Logbook Criteria' })).toBeVisible();
    await expect(page.getByText('Day-to-day spending, transfers excluded')).toBeVisible();

    await page.getByRole('button', { name: 'Edit Criteria' }).click();
    const descriptionTextarea = page.locator('textarea').first();
    await expect(descriptionTextarea).toHaveValue('Day-to-day spending, transfers excluded');
    await expect(page.locator('input[type="text"]').first()).toHaveValue('Expenses');
  });
});
