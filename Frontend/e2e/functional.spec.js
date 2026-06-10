import { expect, test } from '@playwright/test';

const authPayload = {
  accessToken: 'functional-token',
  expiresAt: '2099-06-10T12:00:00Z',
  user: {
    id: 'user-functional',
    email: 'functional@example.com',
    displayName: 'Functional Analyst',
  },
};

const baseDataset = {
  id: 'dataset-functional',
  fileName: 'functional-sales.csv',
  format: 'Csv',
  recordCount: 1000,
  status: 'Ready',
  createdAt: '2026-06-06T08:00:00Z',
  columns: [
    { name: 'timestamp', type: 'DateTime' },
    { name: 'revenue', type: 'Number' },
    { name: 'cost', type: 'Number' },
    { name: 'orders', type: 'Number' },
    { name: 'region', type: 'Text' },
  ],
};

function streamBody(events) {
  return events.map((event) => JSON.stringify(event)).join('\n');
}

async function mockAuth(page) {
  await page.route('**/api/v1/auth/register', async (route) => {
    await route.fulfill({ json: authPayload });
  });

  await page.route('**/api/v1/auth/login', async (route) => {
    await route.fulfill({ json: authPayload });
  });
}

async function mockDatasets(page, initialDatasets = []) {
  let datasets = [...initialDatasets];

  await page.route('**/api/v1/datasets', async (route) => {
    const method = route.request().method();

    if (method === 'GET') {
      await route.fulfill({ json: datasets });
      return;
    }

    if (method === 'POST') {
      datasets = [baseDataset];
      await route.fulfill({ status: 201, json: baseDataset });
      return;
    }

    await route.fallback();
  });

  await page.route('**/api/v1/datasets/*', async (route) => {
    if (route.request().method() === 'DELETE') {
      datasets = [];
      await route.fulfill({ status: 204 });
      return;
    }

    await route.fallback();
  });
}

async function authenticate(page, mode = 'register') {
  await page.goto('/');

  if (mode === 'register') {
    await page.getByRole('button', { name: 'Register' }).click();
    await page.getByLabel('Display Name').fill(authPayload.user.displayName);
    await page.getByLabel('Email').fill(authPayload.user.email);
    await page.getByLabel('Password').fill('Password123!');
    await page.getByRole('button', { name: 'Create Account' }).click();
    return;
  }

  await page.getByLabel('Email').fill(authPayload.user.email);
  await page.getByLabel('Password').fill('Password123!');
  await page.locator('form').getByRole('button', { name: 'Login' }).click();
}

async function mockCompletedVisualization(page, onCreate = () => {}) {
  await page.route('**/api/v1/visualizations', async (route) => {
    const payload = await route.request().postDataJSON();
    onCreate(payload);

    await route.fulfill({
      status: 202,
      json: {
        jobId: 'job-functional',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-functional/stream',
      },
    });
  });

  await page.route('**/api/v1/visualizations/job-functional/stream', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/x-ndjson',
      body: streamBody([
        {
          jobId: 'job-functional',
          status: 'Running',
          stage: 'Reading dataset',
          progressPercent: 25,
          processedRecords: 250,
          totalRecords: 1000,
        },
        {
          jobId: 'job-functional',
          status: 'Running',
          stage: 'Streaming points',
          progressPercent: 75,
          processedRecords: 1000,
          totalRecords: 1000,
          point: {
            x: '2026-06-01',
            y: 240.5,
            seriesValues: {
              'revenue / North': 720.25,
              'cost / North': 240.5,
            },
          },
        },
        {
          jobId: 'job-functional',
          status: 'Running',
          stage: 'Streaming points',
          progressPercent: 95,
          processedRecords: 1000,
          totalRecords: 1000,
          point: {
            x: '2026-06-02',
            y: 260.75,
            seriesValues: {
              'revenue / North': 760.25,
              'cost / North': 260.75,
            },
          },
        },
        {
          jobId: 'job-functional',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 1000,
          totalRecords: 1000,
          metadata: { emittedPoints: 2 },
        },
      ]),
    });
  });
}

test.describe('BDFleVi functional user flows', () => {
  test('registers, signs out, and signs in again', async ({ page }) => {
    await mockAuth(page);
    await mockDatasets(page);

    await authenticate(page, 'register');

    await expect(page.getByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeVisible();

    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.getByRole('heading', { name: 'Welcome to BDFleVi' })).toBeVisible();

    await authenticate(page, 'login');
    await expect(page.getByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeVisible();
  });

  test('uploads a dataset and deletes it from the datasets page', async ({ page }) => {
    await mockAuth(page);
    await mockDatasets(page);

    await authenticate(page);

    await page.getByLabel('Dataset file').setInputFiles({
      name: baseDataset.fileName,
      mimeType: 'text/csv',
      buffer: Buffer.from('timestamp,revenue,cost,orders,region\n2026-06-01,720,240,20,North'),
    });

    await expect(page.getByText(baseDataset.fileName)).toBeVisible();
    await expect(page.getByText('1,000')).toBeVisible();
    await expect(page.locator('.badge').filter({ hasText: 'Ready' })).toBeVisible();

    await page.getByRole('button', { name: 'Delete' }).click();
    await expect(page.getByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeVisible();
  });

  test('runs a grouped visualization with preprocessing options', async ({ page }) => {
    let visualizationRequest;
    await mockAuth(page);
    await mockDatasets(page, [baseDataset]);
    await mockCompletedVisualization(page, (payload) => {
      visualizationRequest = payload;
    });

    await authenticate(page);

    await page.getByRole('button', { name: 'Analyze' }).click();
    await page.getByLabel('Chart Type').selectOption('scatter');
    await page.getByLabel('X-Axis Column').selectOption('timestamp');
    await page.getByLabel('revenue').check();
    await page.getByLabel('cost').check();
    await page.getByLabel('Split Series By').selectOption('region');
    await page.getByLabel('Missing Values').selectOption('FillWithMean');
    await page.getByLabel('Normalization').selectOption('MinMax');
    await page.getByLabel('Aggregation Method').selectOption('Median');
    await page.getByLabel('Records per Aggregation Bin').fill('50');
    await page.getByLabel('Streaming Strategy').selectOption('OverviewFirst');
    await page.getByRole('button', { name: 'Run Visualization' }).click();

    await expect(page.locator('.badge').filter({ hasText: /^Completed$/ })).toBeVisible();
    await expect(page.getByText('Visualization completed')).toBeVisible();
    await expect(page.getByText('Showing 2 of 2 chart points')).toBeVisible();
    await expect(page.getByRole('progressbar', { name: 'Visualization progress' })).toHaveAttribute('aria-valuenow', '100', {
      timeout: 15_000,
    });

    expect(visualizationRequest).toMatchObject({
      datasetId: baseDataset.id,
      options: {
        chartType: 'scatter',
        xAxisColumn: 'timestamp',
        yAxisColumns: ['revenue', 'cost'],
        categoryColumn: 'region',
        nullHandlingMode: 'FillWithMean',
        normalizationMode: 'MinMax',
        aggregationMethod: 'Median',
        binSize: 50,
        streamingStrategy: 'OverviewFirst',
      },
    });
  });

  test('saves default settings and applies them to the analytics form', async ({ page }) => {
    await mockAuth(page);
    await mockDatasets(page, [baseDataset]);

    await authenticate(page);

    await page.getByRole('button', { name: 'Settings' }).click();
    await page.getByLabel('Records per Aggregation Bin').selectOption('500');
    await page.getByLabel('Fill numeric gaps with mean').check();
    await page.getByLabel('Normalization').selectOption('ZScore');
    await page.getByLabel('Aggregation Method').selectOption('Sum');
    await page.getByLabel('Chart Type').selectOption('bar');
    await page.getByLabel('Chart Redraw Interval').fill('1');
    await page.getByLabel('Streaming Strategy').selectOption('Chronological');
    await page.getByRole('button', { name: 'Apply Configuration Changes' }).click();

    await expect(page.getByText('Default processing settings were saved.')).toBeVisible();

    await page.getByRole('button', { name: 'Analytics' }).click();
    await expect(page.getByLabel('Chart Type')).toHaveValue('bar');
    await expect(page.getByLabel('Missing Values')).toHaveValue('FillWithMean');
    await expect(page.getByLabel('Normalization')).toHaveValue('ZScore');
    await expect(page.getByLabel('Aggregation Method')).toHaveValue('Sum');
    await expect(page.getByLabel('Records per Aggregation Bin')).toHaveValue('500');
    await expect(page.getByLabel('Chart Redraw Interval')).toHaveValue('1');
    await expect(page.getByLabel('Streaming Strategy')).toHaveValue('Chronological');
  });

  test('shows a readable visualization error when job creation fails', async ({ page }) => {
    await mockAuth(page);
    await mockDatasets(page, [baseDataset]);

    await page.route('**/api/v1/visualizations', async (route) => {
      await route.fulfill({
        status: 400,
        json: {
          title: 'Request could not be processed.',
          detail: 'Selected metric column is invalid.',
          code: 'ValidationFailed',
        },
      });
    });

    await authenticate(page);

    await page.getByRole('button', { name: 'Analyze' }).click();
    await page.getByLabel('revenue').check();
    await page.getByRole('button', { name: 'Run Visualization' }).click();

    await expect(page.getByText('Selected metric column is invalid.')).toBeVisible();
    await expect(page.locator('.badge').filter({ hasText: /^Failed$/ })).toBeVisible();
  });
});
