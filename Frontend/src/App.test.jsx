import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import App from './App.jsx';
import { initChart } from './charts/echartsRuntime.js';

const chartMock = vi.hoisted(() => ({
  setOption: vi.fn(),
  resize: vi.fn(),
  dispose: vi.fn(),
}));

vi.mock('./charts/echartsRuntime.js', () => ({
  initChart: vi.fn(() => chartMock),
}));

const authPayload = {
  accessToken: 'test-token',
  expiresAt: '2099-06-05T12:00:00Z',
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
  sessionStorage.clear();
  vi.restoreAllMocks();
  chartMock.setOption.mockClear();
  chartMock.resize.mockClear();
  chartMock.dispose.mockClear();
});

afterEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  vi.useRealTimers();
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
    expect(JSON.parse(sessionStorage.getItem('bdflevi.auth'))).toEqual(authPayload);
    expect(localStorage.getItem('bdflevi.auth')).toBeNull();
  });

  it('shows the login screen when a saved session is expired', async () => {
    localStorage.setItem('bdflevi.auth', JSON.stringify({
      ...authPayload,
      expiresAt: '2000-01-01T00:00:00Z',
    }));

    render(<App />);

    expect(await screen.findByText('Your previous session expired. Please sign in again.')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Login' }).length).toBeGreaterThan(0);
    expect(sessionStorage.getItem('bdflevi.auth')).toBeNull();
    expect(localStorage.getItem('bdflevi.auth')).toBeNull();
  });

  it('returns to login when an authenticated API call returns unauthorized', async () => {
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse({
        detail: 'Your session expired. Please sign in again.',
      }, 401)),
    ]);
    localStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    render(<App />);

    expect(await screen.findByText('Your session expired. Please sign in again.')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Login' }).length).toBeGreaterThan(0);
    expect(sessionStorage.getItem('bdflevi.auth')).toBeNull();
    expect(localStorage.getItem('bdflevi.auth')).toBeNull();
  });

  it('migrates legacy localStorage auth into sessionStorage', async () => {
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    render(<App />);

    expect(await screen.findByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeInTheDocument();
    expect(JSON.parse(sessionStorage.getItem('bdflevi.auth'))).toEqual(authPayload);
    expect(localStorage.getItem('bdflevi.auth')).toBeNull();
  });

  it('silently refreshes the session before the access token expires', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const expiringAuth = {
      ...authPayload,
      expiresAt: new Date(Date.now() + 120_000).toISOString(),
    };
    const refreshedAuth = {
      ...authPayload,
      accessToken: 'refreshed-token',
      expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([])),
      route('POST', '/auth/refresh', () => jsonResponse(refreshedAuth)),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(expiringAuth));

    render(<App />);

    expect(await screen.findByText('No datasets yet. Upload a CSV or JSON file to begin.')).toBeInTheDocument();

    await act(async () => {
      vi.advanceTimersByTime(60_000);
    });

    await waitFor(() => {
      expect(JSON.parse(sessionStorage.getItem('bdflevi.auth'))).toMatchObject({
        accessToken: 'refreshed-token',
      });
    });
  });

  it('shows a rate limit message during authentication', async () => {
    global.fetch = createFetchMock([
      route('POST', '/auth/login', () => new Response(null, { status: 429 })),
    ]);

    const user = userEvent.setup();
    render(<App />);

    await user.type(screen.getByLabelText('Email'), authPayload.user.email);
    await user.type(screen.getByLabelText('Password'), 'Password123!');
    await user.click(screen.getAllByRole('button', { name: 'Login' }).at(-1));

    expect(await screen.findByText('Too many requests. Please wait a moment and try again.')).toBeInTheDocument();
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
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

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
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    expect(await screen.findByText('Completed')).toBeInTheDocument();
    expect(screen.getByText('Showing 1 of 1 chart points')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByRole('progressbar', { name: 'Visualization progress' })).toHaveAttribute('aria-valuenow', '100');
    }, { timeout: 8000 });
  }, 15000);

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
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Settings' }));
    await user.selectOptions(screen.getByLabelText('Records per Aggregation Bin'), '25');
    await user.click(screen.getByText('Fill numeric gaps with mean'));
    await user.selectOptions(screen.getByLabelText('Normalization'), 'MinMax');
    await user.selectOptions(screen.getByLabelText('Aggregation Method'), 'Sum');
    await user.selectOptions(screen.getByLabelText('Chart Type'), 'bar');
    fireEvent.change(screen.getByLabelText('Chart Redraw Interval'), {
      target: { value: '1.5' },
    });
    await user.selectOptions(screen.getByLabelText('Streaming Strategy'), 'Chronological');
    await user.click(screen.getByRole('button', { name: 'Apply Configuration Changes' }));

    expect(await screen.findByText('Default processing settings were saved.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Analytics' }));
    expect(screen.getByLabelText('Chart Redraw Interval')).toHaveValue(1.5);
    expect(screen.getByLabelText('Streaming Strategy')).toHaveValue('Chronological');
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(visualizationRequest.options).toMatchObject({
        nullHandlingMode: 'FillWithMean',
        normalizationMode: 'MinMax',
        aggregationMethod: 'Sum',
        binSize: 25,
        xAxisColumn: 'day',
        yAxisColumn: 'value',
        streamingStrategy: 'Chronological',
      });
    });
  }, 10000);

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
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));

    expect(screen.getByText('No numeric metric column detected')).toBeInTheDocument();
    expect(screen.getByText('Select a dataset with at least one numeric column.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Run Visualization' })).toBeDisabled();
  });

  it('sends multiple metric series and category grouping to the visualization job', async () => {
    let visualizationRequest;
    const dataset = {
      ...sampleDataset,
      columns: [
        { name: 'day', type: 'String' },
        { name: 'revenue', type: 'Number' },
        { name: 'cost', type: 'Number' },
        { name: 'region', type: 'Text' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([dataset])),
      route('POST', '/visualizations', ({ init }) => {
        visualizationRequest = JSON.parse(init.body);
        return jsonResponse({
          jobId: 'job-series',
          status: 'Queued',
          streamUrl: '/api/v1/visualizations/job-series/stream',
        }, 202);
      }),
      route('GET', '/visualizations/job-series/stream', () => ndjsonResponse([
        {
          jobId: 'job-series',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
        },
      ])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByLabelText('cost'));
    await user.selectOptions(screen.getByLabelText('Split Series By'), 'region');
    await user.selectOptions(screen.getByLabelText('Aggregation Method'), 'Median');
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(visualizationRequest.options).toMatchObject({
        aggregationMethod: 'Median',
        yAxisColumn: 'revenue',
        yAxisColumns: ['revenue', 'cost'],
        categoryColumn: 'region',
      });
    });
    expect(screen.getByLabelText('Aggregation Method')).toHaveValue('Median');
    expect(screen.getByLabelText('Split Series By')).toHaveValue('region');
  });

  it('renders streamed seriesValues as separate chart series', async () => {
    const dataset = {
      ...sampleDataset,
      columns: [
        { name: 'day', type: 'String' },
        { name: 'revenue', type: 'Number' },
        { name: 'cost', type: 'Number' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([dataset])),
      route('POST', '/visualizations', () => jsonResponse({
        jobId: 'job-chart-series',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-chart-series/stream',
      }, 202)),
      route('GET', '/visualizations/job-chart-series/stream', () => ndjsonResponse([
        {
          jobId: 'job-chart-series',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 50,
          processedRecords: 1,
          totalRecords: 2,
          point: {
            x: '2026-06-01',
            y: 30,
            seriesValues: {
              revenue: 30,
              cost: 10,
            },
          },
        },
        {
          jobId: 'job-chart-series',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 75,
          processedRecords: 2,
          totalRecords: 2,
          point: {
            x: '2026-06-02',
            y: 40.4321,
            seriesValues: {
              revenue: 40.4321,
              cost: 20.9876,
            },
          },
        },
        {
          jobId: 'job-chart-series',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
        },
      ])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByLabelText('cost'));
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(initChart).toHaveBeenCalled();
      expect(chartMock.setOption.mock.calls.at(-1)[0].xAxis.data).toEqual(['Jun 1', 'Jun 2']);
    });

    const chartOptions = chartMock.setOption.mock.calls.at(-1)[0];
    expect(chartOptions.xAxis.data).toEqual(['Jun 1', 'Jun 2']);
    expect(chartOptions.animationDurationUpdate).toBe(180);
    expect(chartOptions.animationEasingUpdate).toBe('linear');
    expect(chartOptions.legend).toMatchObject({
      type: 'scroll',
      bottom: 0,
      left: 48,
      right: 24,
    });
    expect(chartOptions.legend.formatter('North · revenue')).toBe('revenue / North');
    expect(chartOptions.tooltip.valueFormatter(20.9876)).toBe('20.99');
    expect(chartOptions.yAxis.axisLabel.formatter(40.4321)).toBe('40.43');
    expect(chartOptions.series.map((series) => series.name)).toEqual(['revenue', 'cost']);
    expect(chartOptions.series[0].lineStyle.color).toBe('#0d6efd');
    expect(chartOptions.series[1].lineStyle.color).toBe('#00b894');
    expect(chartOptions.series[0].data).toEqual([30, 40.4321]);
    expect(chartOptions.series[1].data).toEqual([10, 20.9876]);

    await user.selectOptions(screen.getByLabelText('Chart Type'), 'bar');
    await user.click(screen.getByLabelText('cost'));
    await user.selectOptions(screen.getByLabelText('Aggregation Method'), 'Median');

    const optionsAfterDraftChanges = chartMock.setOption.mock.calls.at(-1)[0];
    expect(optionsAfterDraftChanges.series.map((series) => series.name)).toEqual(['revenue', 'cost']);
    expect(optionsAfterDraftChanges.series[0].type).toBe('line');
    expect(optionsAfterDraftChanges.series[0].data).toEqual([30, 40.4321]);
    expect(optionsAfterDraftChanges.series[1].data).toEqual([10, 20.9876]);

    fireEvent.change(screen.getByLabelText('Visible streamed data range start'), {
      target: { value: '2' },
    });

    await waitFor(() => {
      const updatedChartOptions = chartMock.setOption.mock.calls.at(-1)[0];
      expect(updatedChartOptions.xAxis.data).toEqual(['Jun 2']);
      expect(screen.getByText('Showing 1 of 2 chart points')).toBeInTheDocument();
    });
  });

  it('sorts and de-duplicates overview-first streamed points before rendering the chart', async () => {
    const dataset = {
      ...sampleDataset,
      columns: [
        { name: 'day', type: 'String' },
        { name: 'revenue', type: 'Number' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([dataset])),
      route('POST', '/visualizations', () => jsonResponse({
        jobId: 'job-overview-first',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-overview-first/stream',
      }, 202)),
      route('GET', '/visualizations/job-overview-first/stream', () => ndjsonResponse([
        {
          jobId: 'job-overview-first',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 75,
          processedRecords: 3,
          totalRecords: 3,
          point: {
            x: '2026-06-03',
            y: 30,
            seriesValues: { revenue: 30 },
          },
        },
        {
          jobId: 'job-overview-first',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 80,
          processedRecords: 3,
          totalRecords: 3,
          point: {
            x: '2026-06-01',
            y: 10,
            seriesValues: { revenue: 10 },
          },
        },
        {
          jobId: 'job-overview-first',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 85,
          processedRecords: 3,
          totalRecords: 3,
          point: {
            x: '2026-06-03',
            y: 30,
            seriesValues: { revenue: 30 },
          },
        },
        {
          jobId: 'job-overview-first',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 90,
          processedRecords: 3,
          totalRecords: 3,
          point: {
            x: '2026-06-02',
            y: 20,
            seriesValues: { revenue: 20 },
          },
        },
        {
          jobId: 'job-overview-first',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 3,
          totalRecords: 3,
        },
      ])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    fireEvent.change(screen.getByLabelText('Chart Redraw Interval'), {
      target: { value: '0.25' },
    });
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(chartMock.setOption.mock.calls.at(-1)[0].xAxis.data).toEqual(['Jun 1', 'Jun 2', 'Jun 3']);
    });

    const chartOptions = chartMock.setOption.mock.calls.at(-1)[0];
    expect(chartOptions.series[0].data).toEqual([10, 20, 30]);
    expect(screen.getByText('Showing 3 of 3 chart points')).toBeInTheDocument();
  });

  it('uses metric color families for grouped chart series', async () => {
    const dataset = {
      ...sampleDataset,
      columns: [
        { name: 'day', type: 'String' },
        { name: 'revenue', type: 'Number' },
        { name: 'cost', type: 'Number' },
        { name: 'region', type: 'Text' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([dataset])),
      route('POST', '/visualizations', () => jsonResponse({
        jobId: 'job-group-colors',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-group-colors/stream',
      }, 202)),
      route('GET', '/visualizations/job-group-colors/stream', () => ndjsonResponse([
        {
          jobId: 'job-group-colors',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 75,
          processedRecords: 2,
          totalRecords: 2,
          point: {
            x: '2026-06-01',
            y: 30,
            seriesValues: {
              'North · revenue': 30,
              'South · revenue': 32,
              'North · cost': 10,
              'South · cost': 12,
            },
          },
        },
        {
          jobId: 'job-group-colors',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
        },
      ])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByLabelText('cost'));
    await user.selectOptions(screen.getByLabelText('Split Series By'), 'region');
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(chartMock.setOption.mock.calls.at(-1)[0].series.map((series) => series.name)).toEqual([
        'North · revenue',
        'South · revenue',
        'North · cost',
        'South · cost',
      ]);
    });

    const chartOptions = chartMock.setOption.mock.calls.at(-1)[0];
    expect(chartOptions.series.map((series) => series.name)).toEqual([
      'North · revenue',
      'South · revenue',
      'North · cost',
      'South · cost',
    ]);
    expect(chartOptions.series.map((series) => series.lineStyle.color)).toEqual([
      '#0d6efd',
      '#2f80ed',
      '#00b894',
      '#20c997',
    ]);
  });

  it('renders numeric x-axis values on a value axis with compact labels', async () => {
    const dataset = {
      ...sampleDataset,
      columns: [
        { name: 'revenue', type: 'Number' },
        { name: 'cost', type: 'Number' },
      ],
    };
    global.fetch = createFetchMock([
      route('GET', '/datasets', () => jsonResponse([dataset])),
      route('POST', '/visualizations', () => jsonResponse({
        jobId: 'job-numeric-x-axis',
        status: 'Queued',
        streamUrl: '/api/v1/visualizations/job-numeric-x-axis/stream',
      }, 202)),
      route('GET', '/visualizations/job-numeric-x-axis/stream', () => ndjsonResponse([
        {
          jobId: 'job-numeric-x-axis',
          status: 'Running',
          stage: 'StreamingPoints',
          progressPercent: 75,
          processedRecords: 2,
          totalRecords: 2,
          point: {
            x: '0.40613986273418656',
            y: 10.12345,
            seriesValues: {
              cost: 10.12345,
            },
          },
        },
        {
          jobId: 'job-numeric-x-axis',
          status: 'Completed',
          stage: 'Completed',
          progressPercent: 100,
          processedRecords: 2,
          totalRecords: 2,
        },
      ])),
    ]);
    sessionStorage.setItem('bdflevi.auth', JSON.stringify(authPayload));

    const user = userEvent.setup();
    render(<App />);

    await screen.findByText('sales.csv');
    await user.click(screen.getByRole('button', { name: 'Analyze' }));
    await user.click(screen.getByLabelText('cost'));
    await user.click(screen.getByLabelText('revenue'));
    await user.click(screen.getByRole('button', { name: 'Run Visualization' }));

    await waitFor(() => {
      expect(chartMock.setOption.mock.calls.at(-1)[0].xAxis.type).toBe('value');
    });

    const chartOptions = chartMock.setOption.mock.calls.at(-1)[0];
    expect(chartOptions.xAxis.data).toBeUndefined();
    expect(chartOptions.xAxis.axisLabel.formatter('0.40613986273418656')).toBe('0.41');
    expect(chartOptions.series[0].data).toEqual([[0.40613986273418656, 10.12345]]);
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
