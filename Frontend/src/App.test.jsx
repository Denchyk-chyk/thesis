import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import App from './App.jsx';

vi.mock('./charts/echartsRuntime.js', () => ({
  initChart: vi.fn(() => ({
    setOption: vi.fn(),
    resize: vi.fn(),
    dispose: vi.fn(),
  })),
}));

const authPayload = {
  accessToken: 'test-token',
  expiresAt: '2026-06-05T12:00:00Z',
  user: {
    id: 'user-1',
    email: 'analyst@example.com',
    displayName: 'Test Analyst',
  },
};

const sampleDataset = {
  id: 'dataset-1',
  fileName: 'sales.csv',
  format: 'Csv',
  recordCount: 2,
  status: 'Ready',
  createdAt: '2026-06-01T08:00:00Z',
  columns: [
    { name: 'day', type: 'String' },
    { name: 'value', type: 'Number' },
  ],
};

beforeEach(() => {
  localStorage.clear();
  vi.restoreAllMocks();
});

afterEach(() => {
  localStorage.clear();
});

describe('BDFleVi app', () => {
  it('registers a user and loads the initial dataset list', async () => {
    global.fetch = createFetchMock([
      route('POST', '/auth/register', () => jsonResponse(authPayload)),
      route('GET', '/datasets', () => jsonResponse([])),
    ]);

    const user = userEvent.setup();
    render(<App />);

    await user.click(screen.getByRole('button', { name: 'Register' }));
    await user.type(screen.getByLabelText('Display Name'), 'Test Analyst');
    await user.type(screen.getByLabelText('Email'), authPayload.user.email);
    await user.type(screen.getByLabelText('Password'), 'Password123!');
    await user.click(screen.getByRole('button', { name: 'Create Account' }));

    expect(await screen.findByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeInTheDocument();
    expect(JSON.parse(localStorage.getItem('bdflevi.auth'))).toEqual(authPayload);
  });

  it('uploads and deletes a dataset through the datasets page', async () => {
    let datasets = [];
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse(datasets)),
      route('POST', '/datasets', () => {
        datasets = [sampleDataset];
        return jsonResponse(sampleDataset, 201);
      }),
      route('DELETE', '/datasets/dataset-1', () => {
        datasets = [];
        return new Response(null, { status: 204 });
      }),
    ]);
    localStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    expect(await screen.findByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeInTheDocument();

    const file = new File(['day,value\n2026-06-01,10'], 'sales.csv', { type: 'text/csv' });
    await user.upload(screen.getByLabelText('Dataset file'), file);

    expect(await screen.findByText('sales.csv')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Delete' }));

    await waitFor(() => {
      expect(screen.queryByText('sales.csv')).not.toBeInTheDocument();
    });
    expect(screen.getByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeInTheDocument();
  });

  it('runs a visualization job and renders streamed progress', async () => {
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([sampleDataset])),
      route('POST', '/visualizations', () => jsonResponse({
        jobId: 'job-1',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-1/stream',
      }, 202)),
      route('GET', '/visualizations/job-1/stream', () => ndjsonResponse([
        {
          jobId: 'job-1',
          status: 'Running',
          stage: 'ReadingDataset',
          progressPercent: 25,
          processedRecords: 1,
          totalRecords: 2,
        },
        {
          jobId: 'job-1',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 75,
          processedRecords: 2,
          totalRecords: 2,
          point: { x: '2026-06-01', y: 10 },
        },
        {
          jobId: 'job-1',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
          metadata: { emittedPoints: 1 },
        },
      ])),
    ]);
    localStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    expect(await screen.findByText('Completed')).toBeInTheDocument();
    expect(screen.getByText('Showing 1 streamed data points')).toBeInTheDocument();
    expect(screen.getByRole('progressbar', { name: 'Visualization progress' })).toHaveAttribute('aria-valuenow', '100');
  });

  it('uses saved settings as defaults for new visualization jobs', async () => {
    let visualizationRequest;
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([sampleDataset])),
      route('POST', '/visualizations', ({ init }) => {
        visualizationRequest = JSON.parse(init.body);
        return jsonResponse({
          jobId: 'job-settings',
          status: 'Queued',
          streamUrl: '/api/v1/visualizations/job-settings/stream',
        }, 202);
      }),
      route('GET', '/visualizations/job-settings/stream', () => ndjsonResponse([
        {
          jobId: 'job-settings',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
        },
      ])),
    ]);
    localStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Settings' }));
    await user.selectOptions(screen.getByLabelText('Data Reduction Step Size'), '25');
    await user.click(screen.getByText('Fill with mean values'));
    await user.selectOptions(screen.getByLabelText('Normalization'), 'MinMax');
    await user.selectOptions(screen.getByLabelText('Chart Type'), 'bar');
    await user.click(screen.getByRole('button', { name: 'Apply Configuration Changes' }));

    expect(await screen.findByText('Default processing settings were saved.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Analytics' }));
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(visualizationRequest.options).toMatchObject({
        nullHandlingMode: 'FillWithMean',
        normalizationMode: 'MinMax',
        binSize: 25,
        xAxisColumn: 'day',
        yAxisColumn: 'value',
      });
    });
  });

  it('blocks visualization when a dataset has no numeric metric column', async () => {
    const textOnlyDataset = {
      ...sampleDataset,
      columns: [
        { name: 'day', type: 'String' },
        { name: 'category', type: 'String' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([textOnlyDataset])),
    ]);
    localStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));

    expect(screen.getByText('No numeric metric column detected')).toBeInTheDocument();
    expect(screen.getByText('Select a dataset with at least one numeric column.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Run Visualization' })).toBeDisabled();
  });
});

function route(method, path, handler) {
  return { method, path, handler };
}

function createFetchMock(routes) {
  return vi.fn(async (input, init = {}) => {
    const url = input instanceof URL
      ? input.href
      : typeof input === 'string'
        ? input
        : input.url;
    const method = (init.method ?? 'GET').toUpperCase();
    const matched = routes.find((candidate) => method === candidate.method && url.endsWith(candidate.path));

    if (!matched) {
      throw new Error(`Unhandled request: ${method} ${url}`);
    }

    return matched.handler({ url, init });
  });
}

function jsonResponse(payload, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function ndjsonResponse(events) {
  const encoder = new TextEncoder();
  const stream = new ReadableStream({
    start(controller) {
      for (const event of events) {
        controller.enqueue(encoder.encode(`${JSON.stringify(event)}\n`));
      }
      controller.close();
    },
  });

  return new Response(stream, {
    status: 200,
    headers: { 'Content-Type': 'application/x-ndjson' },
  });
}
