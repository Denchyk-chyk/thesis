import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import { Counter, Rate, Trend } from 'k6/metrics';

const API_BASE_URL = __ENV.API_BASE_URL || 'http://localhost:5255';
const DATASET_PATH = __ENV.DATASET_PATH || '../../ManualSmoke/bdflevi-100000-parameter-test.csv';
const DATASET_NAME = __ENV.DATASET_NAME || 'bdflevi-100000-parameter-test.csv';
const BIN_SIZE = Number(__ENV.BIN_SIZE || 500);
const STREAMING_STRATEGY = __ENV.STREAMING_STRATEGY || 'OverviewFirst';

const csvFile = open(DATASET_PATH, 'b');

export const options = {
  scenarios: {
    mvp_visualization_load: {
      executor: 'shared-iterations',
      vus: Number(__ENV.K6_VUS || 1),
      iterations: Number(__ENV.K6_ITERATIONS || 1),
      maxDuration: __ENV.K6_MAX_DURATION || '10m',
    },
  },
  thresholds: {
    checks: ['rate>=0.95'],
    http_req_failed: ['rate<0.01'],
    visualization_stream_completed: ['rate>=0.95'],
    visualization_stream_duration: ['p(95)<120000'],
  },
};

const uploadDuration = new Trend('dataset_upload_duration', true);
const createJobDuration = new Trend('visualization_job_create_duration', true);
const streamDuration = new Trend('visualization_stream_duration', true);
const streamCompleted = new Rate('visualization_stream_completed');
const pointEvents = new Counter('visualization_point_events');
const progressEvents = new Counter('visualization_progress_events');
const streamEvents = new Counter('visualization_stream_events');

export function setup() {
  const health = http.get(`${API_BASE_URL}/health`, {
    tags: { name: 'GET /health' },
  });

  check(health, {
    'health endpoint is available': response => response.status === 200,
  }) || fail(`Health check failed: ${health.status} ${health.body}`);

  const email = `load-${Date.now()}-${Math.floor(Math.random() * 1_000_000)}@bdflevi.local`;
  const password = 'Password123!';

  const register = http.post(
    `${API_BASE_URL}/api/v1/auth/register`,
    JSON.stringify({
      email,
      password,
      displayName: 'Load Test User',
    }),
    {
      headers: { 'Content-Type': 'application/json' },
      tags: { name: 'POST /api/v1/auth/register' },
    },
  );

  check(register, {
    'user registration succeeded': response => response.status === 200,
  }) || fail(`Registration failed: ${register.status} ${register.body}`);

  const auth = register.json();
  const token = auth.accessToken;
  check(token, {
    'access token returned': value => typeof value === 'string' && value.length > 0,
  }) || fail('Registration did not return an access token.');

  const uploadStart = Date.now();
  const upload = http.post(
    `${API_BASE_URL}/api/v1/datasets`,
    {
      file: http.file(csvFile, DATASET_NAME, 'text/csv'),
    },
    {
      headers: { Authorization: `Bearer ${token}` },
      timeout: '5m',
      tags: { name: 'POST /api/v1/datasets' },
    },
  );
  uploadDuration.add(Date.now() - uploadStart);

  check(upload, {
    'dataset upload succeeded': response => response.status === 201,
    'dataset has 100000 records': response => response.json('recordCount') === 100000,
  }) || fail(`Dataset upload failed: ${upload.status} ${upload.body}`);

  return {
    token,
    datasetId: upload.json('datasetId'),
  };
}

export default function (data) {
  const headers = {
    Authorization: `Bearer ${data.token}`,
    'Content-Type': 'application/json',
  };

  const createJobStart = Date.now();
  const createJob = http.post(
    `${API_BASE_URL}/api/v1/visualizations`,
    JSON.stringify({
      datasetId: data.datasetId,
      options: {
        nullHandlingMode: 'FillWithMean',
        normalizationMode: 'MinMax',
        binSize: BIN_SIZE,
        xAxisColumn: 'timestamp',
        yAxisColumn: 'revenue',
        yAxisColumns: ['revenue', 'cost'],
        categoryColumn: 'region',
        chartType: 'line',
        streamingStrategy: STREAMING_STRATEGY,
        filters: [],
      },
    }),
    {
      headers,
      timeout: '60s',
      tags: { name: 'POST /api/v1/visualizations' },
    },
  );
  createJobDuration.add(Date.now() - createJobStart);

  check(createJob, {
    'visualization job accepted': response => response.status === 202,
    'stream URL returned': response => Boolean(response.json('streamUrl')),
  }) || fail(`Visualization job creation failed: ${createJob.status} ${createJob.body}`);

  const streamUrl = createJob.json('streamUrl');
  const streamStart = Date.now();
  const stream = http.get(`${API_BASE_URL}${streamUrl}`, {
    headers: {
      Authorization: `Bearer ${data.token}`,
      Accept: 'application/x-ndjson',
    },
    timeout: '10m',
    tags: { name: 'GET /api/v1/visualizations/{jobId}/stream' },
  });
  const elapsed = Date.now() - streamStart;
  streamDuration.add(elapsed);

  const parsed = parseNdjson(stream.body || '');
  streamEvents.add(parsed.events.length);
  progressEvents.add(parsed.progressCount);
  pointEvents.add(parsed.pointCount);
  streamCompleted.add(parsed.completed);

  check(stream, {
    'visualization stream returned OK': response => response.status === 200,
  });

  check(parsed, {
    'stream contains progress events': result => result.progressCount > 0,
    'stream contains point events': result => result.pointCount > 0,
    'stream completed successfully': result => result.completed,
    'completed event reached 100 percent': result => result.completedProgress === 100,
  });

  sleep(1);
}

export function teardown(data) {
  if (!data?.token || !data?.datasetId) {
    return;
  }

  http.del(`${API_BASE_URL}/api/v1/datasets/${data.datasetId}`, null, {
    headers: { Authorization: `Bearer ${data.token}` },
    timeout: '60s',
    tags: { name: 'DELETE /api/v1/datasets/{datasetId}' },
  });
}

function parseNdjson(body) {
  const events = body
    .split('\n')
    .map(line => line.trim())
    .filter(Boolean)
    .map(line => JSON.parse(line));

  const progressCount = events.filter(event => event.type === 'progress').length;
  const pointCount = events.filter(event => event.type === 'point').length;
  const completedEvent = events.find(event => event.type === 'completed');
  const errorEvent = events.find(event => event.type === 'error');

  if (errorEvent) {
    console.error(`Visualization stream error: ${JSON.stringify(errorEvent)}`);
  }

  return {
    events,
    progressCount,
    pointCount,
    completed: Boolean(completedEvent),
    completedProgress: completedEvent?.progressPercent,
  };
}
