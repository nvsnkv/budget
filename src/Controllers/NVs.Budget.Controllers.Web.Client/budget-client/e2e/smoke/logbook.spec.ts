import { expect, test } from '@playwright/test';
import { defaultBudgets, mockAuthenticatedApi } from '../fixtures/api-mocks';

const logbookWithNotes = {
  ranges: [
    {
      range: { name: '2026', from: '2026-01-01T00:00:00.000Z', till: '2026-12-31T23:59:59.999Z' },
      entry: {
        description: 'Expenses',
        note: 'Day-to-day spending, transfers excluded',
        sum: { value: -1000, currencyCode: 'RUB' },
        from: '2026-01-01T00:00:00.000Z',
        till: '2026-12-31T23:59:59.999Z',
        operationsCount: 10,
        operations: [],
        children: [
          {
            description: 'Food',
            note: 'Groceries and restaurants',
            sum: { value: -600, currencyCode: 'RUB' },
            from: '2026-01-01T00:00:00.000Z',
            till: '2026-12-31T23:59:59.999Z',
            operationsCount: 6,
            operations: [],
            children: []
          },
          {
            description: 'Other',
            sum: { value: -400, currencyCode: 'RUB' },
            from: '2026-01-01T00:00:00.000Z',
            till: '2026-12-31T23:59:59.999Z',
            operationsCount: 4,
            operations: [],
            children: []
          }
        ]
      }
    }
  ],
  errors: [],
  successes: []
};

const logbookWithoutNotes = JSON.parse(
  JSON.stringify(logbookWithNotes),
  (key, value) => (key === 'note' ? undefined : value)
) as typeof logbookWithNotes;

test.describe('logbook view', () => {
  test('shows question mark icon with description tooltip for criteria with notes', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          logbookCriteria: [{ description: 'Expenses', note: 'Day-to-day spending, transfers excluded' }]
        }
      ],
      logbook: logbookWithNotes
    });
    await page.goto('/budget/budget-1/operations/logbook', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('cell', { name: 'Expenses' })).toBeVisible();

    const helpIcons = page.getByTestId('criteria-help-icon');
    await expect(helpIcons).toHaveCount(2);

    const rootIcon = helpIcons.first();
    await expect(rootIcon).toHaveText('?');
    await expect(rootIcon).toHaveAttribute('title', 'Day-to-day spending, transfers excluded');
    await rootIcon.hover();

    const foodIcon = helpIcons.nth(1);
    await expect(foodIcon).toHaveAttribute('title', 'Groceries and restaurants');
  });

  test('hides question mark icon for criteria without notes', async ({ page }) => {
    await mockAuthenticatedApi(page, {
      budgets: [
        {
          ...defaultBudgets[0],
          logbookCriteria: [{ description: 'Expenses' }]
        }
      ],
      logbook: logbookWithoutNotes
    });
    await page.goto('/budget/budget-1/operations/logbook', { waitUntil: 'domcontentloaded' });

    await expect(page.getByRole('cell', { name: 'Expenses' })).toBeVisible();
    await expect(page.getByTestId('criteria-help-icon')).toHaveCount(0);
  });
});
