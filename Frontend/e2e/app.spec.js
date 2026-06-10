import { expect, test } from '@playwright/test';

const authPayload = {
  accessToken: 'e2e-token',
  expiresAt: '2099-06-05T12:00:00Z',
  user: {
    id: 'user-e2e',
    email: 'analyst@example.com',
    displayName: 'E2E Analyst',
  },
};

const sampleDataset = {
  id: 'dataset-e2e',
  fileName: 'stream-check.csv',
  format: 'Csv',
  recordCount: 2,
  status: 'Ready',
  createdAt: '2026-06-01T08:00:00Z',
  columns: [
    { name: 'day', type: 'String' },
    { name: 'value', type: 'Number' },
  ],
};

test('uploads a dataset and consumes a visualization stream', async ({ page }) => {
  let datasets = [];

  await page.route('**/api/v1/auth/register', async (route) => {
    await route.fulfill({ json: authPayload });
  });

  await page.route('**/api/v1/datasets', async (route) => {
    if (route.request().method() === 'GET') {
      await route.fulfill({ json: datasets });
      return;
    }

    if (route.request().method() === 'POST') {
      datasets = [sampleDataset];
      await route.fulfill({ status: 201, json: sampleDataset });
      return;
    }

    await route.fallback();
  });

  await page.route('**/api/v1/visualizations', async (route) => {
    await route.fulfill({
      status: 202,
      json: {
        jobId: 'job-e2e',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-e2e/stream',
      },
    });
  });

  await page.route('**/api/v1/visualizations/job-e2e/stream', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/x-ndjson',
      body: [
        JSON.stringify({
          jobId: 'job-e2e',
          status: 'Running',
          stage: 'ReadingDataset',
          progressPercent: 30,
          processedRecords: 1,
          totalRecords: 2,
        }),
        JSON.stringify({
          jobId: 'job-e2e',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 80,
          processedRecords: 2,
          totalRecords: 2,
          point: { x: '2026-06-01', y: 10 },
        }),
        JSON.stringify({
          jobId: 'job-e2e',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
          metadata: { emittedPoints: 1 },
        }),
      ].join('\n'),
    });
  });

  await page.goto('/');

  await page.getByRole('button', { name: 'Register' }).click();
  await page.getByLabel('Display Name').fill(authPayload.user.displayName);
  await page.getByLabel('Email').fill(authPayload.user.email);
  await page.getByLabel('Password').fill('Password123!');
  await page.getByRole('button', { name: 'Create Account' }).click();

  await expect(page.getByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeVisible();

  await page.getByLabel('Dataset file').setInputFiles({
    name: 'stream-check.csv',
    mimeType: 'text/csv',
    buffer: Buffer.from('day,value\n2026-06-01,10\n2026-06-02,20'),
  });

  await expect(page.getByText('stream-check.csv')).toBeVisible();
  await page.getByRole('button', { name: 'Analyze' }).click();
  await page.getByRole('button', { name: 'Run Visualization' }).click();

  await expect(page.locator('.badge').filter({ hasText: /^Completed$/ })).toBeVisible();
  await expect(page.getByText('Showing 1 of 1 chart points')).toBeVisible();
  await expect(page.getByRole('progressbar', { name: 'Visualization progress' })).toHaveAttribute('aria-valuenow', '100', {
    timeout: 15_000,
  });
});
