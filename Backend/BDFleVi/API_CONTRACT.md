# BDFleVi API Contract

This document is the frontend-facing HTTP contract for the BDFleVi backend.

Base URL in local development:

```text
http://localhost:5255
```

Current versioned API prefix:

```text
/api/v1
```

JSON uses camelCase property names. Enum values are serialized as strings.

Authenticated endpoints require:

```http
Authorization: Bearer <accessToken>
```

Security behavior:

- Security headers are added to every response: `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, and `Content-Security-Policy`.
- Rate-limited endpoints return `429 Too Many Requests` with `code: "RateLimitExceeded"`.
- Auth endpoints allow 10 requests per minute per client IP.
- Dataset upload allows 5 requests per 5 minutes per client IP.
- Visualization job creation allows 20 requests per minute per client IP.

## Common Types

### Error Response

All typed API errors use this envelope:

```json
{
  "type": "https://bdflevi.local/errors/ValidationFailed",
  "title": "Request could not be processed.",
  "status": 400,
  "code": "ValidationFailed",
  "detail": "Dataset file is required.",
  "traceId": "0HNM..."
}
```

Known `code` values:

```text
ValidationFailed
NotFound
Forbidden
Conflict
RateLimitExceeded
UnsupportedFormat
InternalError
```

### Dataset File Format

```text
Csv
Json
```

### Dataset Column Type

```text
Unknown
Number
Text
Boolean
DateTime
```

### Dataset Processing Status

```text
Uploaded
Processing
Ready
Failed
```

### Preprocessing Options

```json
{
  "nullHandlingMode": "Drop",
  "normalizationMode": "None",
  "binSize": 100,
  "xAxisColumn": "day",
  "yAxisColumn": "value",
  "yAxisColumns": ["value"],
  "categoryColumn": null,
  "chartType": "line",
  "streamingStrategy": "OverviewFirst",
  "filters": [
    {
      "column": "category",
      "operator": "eq",
      "value": "A"
    }
  ]
}
```

`nullHandlingMode`:

```text
Drop
FillWithMean
Interpolate
```

`normalizationMode`:

```text
None
MinMax
ZScore
```

`chartType`:

```text
scatter
bar
line
```

`streamingStrategy`:

```text
OverviewFirst
Chronological
```

Supported filter operators:

```text
eq
=
==
ne
!=
gt
>
gte
>=
lt
<
lte
<=
contains
```

Rules:

- `binSize` must be greater than zero.
- `xAxisColumn` and `yAxisColumn` must exist in the dataset schema.
- `yAxisColumn` must be numeric.
- `yAxisColumns`, when provided, must contain numeric dataset columns.
- `chartType` defaults to `line` when omitted.
- `streamingStrategy` defaults to `OverviewFirst` when omitted.
- Numeric comparison operators require a numeric column and numeric value.
- `contains` requires a text column.

## Health

### GET `/health`

Checks API and MongoDB availability.

Response `200 OK`:

```json
{
  "status": "Healthy",
  "service": "BDFleVi.Api"
}
```

## Auth

### POST `/api/v1/auth/register`

Creates a user and returns an access token.

Request:

```json
{
  "email": "user@example.com",
  "password": "Password123!",
  "displayName": "Test User"
}
```

Response `200 OK`:

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresInSeconds": 3600,
  "user": {
    "id": "user-id",
    "email": "user@example.com",
    "displayName": "Test User",
    "roles": ["User"]
  }
}
```

Common errors:

- `400 ValidationFailed`: missing fields, invalid email, invalid display name, or weak password.
- `409 Conflict`: email already exists.

Password requirements:

- 8 to 128 characters.
- At least one uppercase letter, lowercase letter, digit, and symbol.
- No whitespace.

### POST `/api/v1/auth/login`

Authenticates an existing user.

Request:

```json
{
  "email": "user@example.com",
  "password": "Password123!"
}
```

Response `200 OK`: same shape as register.

Common errors:

- `400 ValidationFailed`: missing fields or invalid email/password.

### POST `/api/v1/auth/refresh`

Renews the access token for the currently authenticated user.

Headers:

```http
Authorization: Bearer <accessToken>
```

Response `200 OK`: same shape as register.

Common errors:

- `401 Unauthorized`: missing, invalid, or expired token.
- `403 Forbidden`: authenticated user no longer exists.

## Datasets

All dataset endpoints require authentication.

### POST `/api/v1/datasets`

Uploads a CSV or JSON dataset.

Content type:

```http
multipart/form-data
```

Form fields:

```text
file: binary file, required
format: Csv | Json, optional
```

If `format` is omitted, the backend detects it from the file extension.

Upload constraints:

- CSV uploads must use `.csv`.
- JSON uploads must use `.json`.
- File names must not contain path segments or invalid file name characters.
- CSV uploads must use `text/csv`, `application/csv`, or `application/vnd.ms-excel`.
- JSON uploads must use `application/json`, `text/json`, or an `application/*+json` content type.
- JSON content must start with an object or array.
- CSV content must not start with JSON object or array syntax.
- Current MVP upload size limit is 100 MB.
- Raw file is stored in backend file storage.
- Parsed records are stored in MongoDB in batches.

Response `201 Created`:

```json
{
  "datasetId": "dataset-id",
  "fileName": "sample.csv",
  "recordCount": 4,
  "columns": [
    {
      "name": "day",
      "type": "Number",
      "hasMissingValues": false
    },
    {
      "name": "value",
      "type": "Number",
      "hasMissingValues": false
    }
  ]
}
```

Common errors:

- `400 ValidationFailed`: missing file, unsupported extension, too large file.
- `400 UnsupportedFormat`: extension is not `.csv` or `.json`.
- `401 Unauthorized`: missing/invalid token.

### GET `/api/v1/datasets`

Lists datasets owned by the authenticated user.

Response `200 OK`:

```json
[
  {
    "id": "dataset-id",
    "fileName": "sample.csv",
    "format": "Csv",
    "storageKey": "dataset-id.csv",
    "recordCount": 4,
    "columns": [
      {
        "name": "value",
        "type": "Number",
        "hasMissingValues": false
      }
    ],
    "status": "Ready",
    "createdAt": "2026-06-04T10:00:00+00:00"
  }
]
```

### GET `/api/v1/datasets/{datasetId}`

Gets one dataset summary.

Response `200 OK`: same object shape as one item from `GET /api/v1/datasets`.

Common errors:

- `403 Forbidden`: dataset belongs to another user.
- `404 NotFound`: dataset does not exist.

### DELETE `/api/v1/datasets/{datasetId}`

Deletes dataset metadata, parsed records, and raw file.

Response:

```http
204 No Content
```

Common errors:

- `403 Forbidden`: dataset belongs to another user.
- `404 NotFound`: dataset does not exist.

### POST `/api/v1/datasets/{datasetId}/visualize`

Synchronous visualization endpoint.

This endpoint returns one complete ECharts-compatible payload after processing finishes. It does not stream the HTTP response to the client.

Request:

```json
{
  "nullHandlingMode": "Drop",
  "normalizationMode": "None",
  "binSize": 2,
  "xAxisColumn": "day",
  "yAxisColumn": "value",
  "filters": []
}
```

Response `200 OK`:

```json
{
  "datasetId": "dataset-id",
  "xAxis": ["1", "3"],
  "series": [
    {
      "name": "value",
      "type": "line",
      "data": [15, 40]
    }
  ],
  "metadata": {
    "sourceRecordCount": 4,
    "renderedPointCount": 2,
    "binSize": 2,
    "generatedAt": "2026-06-04T10:00:00+00:00"
  }
}
```

Notes:

- Backend streams records from MongoDB internally.
- The HTTP response is still one complete JSON payload.
- For frontend UX with progress and incremental points, prefer visualization jobs.

## Visualization Jobs

Visualization jobs are the preferred frontend flow for larger datasets.

All visualization job endpoints require authentication.

### POST `/api/v1/visualizations`

Creates a visualization job and starts background processing.

Request:

```json
{
  "datasetId": "dataset-id",
  "options": {
    "nullHandlingMode": "Drop",
    "normalizationMode": "None",
    "binSize": 2,
    "xAxisColumn": "day",
    "yAxisColumn": "value",
    "yAxisColumns": ["value"],
    "categoryColumn": null,
    "chartType": "line",
    "streamingStrategy": "OverviewFirst",
    "filters": []
  }
}
```

Response `202 Accepted`:

```json
{
  "jobId": "job-id",
  "status": "Queued",
  "streamUrl": "/api/v1/visualizations/job-id/stream"
}
```

Common errors:

- `400 ValidationFailed`: invalid preprocessing options.
- `429 Too Many Requests`: visualization job creation rate limit exceeded.
- `409 Conflict`: active visualization job limit exceeded.
- `403 Forbidden`: dataset belongs to another user.
- `404 NotFound`: dataset does not exist.

Lifecycle limits:

- A user can have up to 3 active visualization jobs by default.
- Active jobs are jobs with `Queued` or `Running` status.
- Terminal jobs are jobs with `Completed`, `Failed`, or `Canceled` status.
- Terminal jobs older than 7 days are eligible for backend cleanup.
- Cleanup runs in the background every 60 minutes by default.
- Cleanup deletes jobs in batches of up to 500 jobs by default.
- Cleanup deletes expired terminal jobs and their persisted stream events together.
- `RetentionDays <= 0` disables automatic cleanup.

## Development Maintenance

These endpoints are hidden from OpenAPI and available only in `Development`.

### DELETE `/api/v1/development/maintenance/smoke-users`

Deletes users whose normalized email matches `SMOKE-*@BDFLEVI.LOCAL`.

Response `200 OK`:

```json
{
  "deletedCount": 2
}
```

Common errors:

- `404 NotFound`: endpoint is not available outside `Development`.

### GET `/api/v1/visualizations/{jobId}`

Gets the persisted job status.

Response `200 OK`:

```json
{
  "id": "job-id",
  "ownerId": "user-id",
  "datasetId": "dataset-id",
  "status": "Completed",
  "stage": "Completed",
  "progressPercent": 100,
  "processedRecords": 4,
  "totalRecords": 4,
  "error": null,
  "createdAt": "2026-06-04T10:00:00+00:00",
  "completedAt": "2026-06-04T10:00:01+00:00"
}
```

Job statuses:

```text
Queued
Running
Completed
Failed
Canceled
```

Known stages:

```text
Queued
Preparing
ComputingMean
ComputingNormalizationStats
StreamingPoints
Completed
Failed
Canceled
Interrupted
```

Common errors:

- `403 Forbidden`: job belongs to another user.
- `404 NotFound`: job does not exist.

### POST `/api/v1/visualizations/{jobId}/cancel`

Cancels a queued or running visualization job.

Response `200 OK`:

```json
{
  "id": "job-id",
  "ownerId": "user-id",
  "datasetId": "dataset-id",
  "status": "Canceled",
  "stage": "Canceled",
  "progressPercent": 65,
  "processedRecords": 10,
  "totalRecords": 100,
  "error": null,
  "createdAt": "2026-06-04T10:00:00+00:00",
  "completedAt": "2026-06-04T10:00:02+00:00"
}
```

Behavior:

- Cancel is idempotent for terminal jobs. If the job is already `Completed`, `Failed`, or `Canceled`, the existing snapshot is returned.
- Cancel appends a `canceled` stream event and marks the job as terminal.
- Cancel does not delete the dataset or previously persisted job events.

Common errors:

- `403 Forbidden`: job belongs to another user.
- `404 NotFound`: job does not exist.

### GET `/api/v1/visualizations/{jobId}/stream`

Streams visualization events as NDJSON.

Request headers:

```http
Accept: application/x-ndjson
Authorization: Bearer <accessToken>
```

Response content type:

```http
application/x-ndjson
```

Each line is one JSON object. Clients should parse line by line.

Example response:

```json
{"type":"created","jobId":"job-id","status":"Queued","stage":"Queued","progressPercent":0,"processedRecords":0,"totalRecords":4,"point":null,"metadata":null,"error":null}
{"type":"progress","jobId":"job-id","status":"Running","stage":"Preparing","progressPercent":0,"processedRecords":0,"totalRecords":4,"point":null,"metadata":null,"error":null}
{"type":"progress","jobId":"job-id","status":"Running","stage":"StreamingPoints","progressPercent":65,"processedRecords":0,"totalRecords":4,"point":null,"metadata":null,"error":null}
{"type":"point","jobId":"job-id","status":"Running","stage":"StreamingPoints","progressPercent":99,"processedRecords":4,"totalRecords":4,"point":{"x":"1","y":15},"metadata":null,"error":null}
{"type":"point","jobId":"job-id","status":"Running","stage":"StreamingPoints","progressPercent":99,"processedRecords":4,"totalRecords":4,"point":{"x":"3","y":40},"metadata":null,"error":null}
{"type":"completed","jobId":"job-id","status":"Completed","stage":"Completed","progressPercent":100,"processedRecords":4,"totalRecords":4,"point":null,"metadata":{"sourceRecordCount":4,"renderedPointCount":2,"binSize":2,"generatedAt":"2026-06-04T10:00:01+00:00"},"error":null}
```

When `streamingStrategy` is `OverviewFirst`, `point` events are emitted in multi-resolution order: first the outer shape, then intermediate points. Clients should de-duplicate exact repeated points and sort rendered chart points by X-axis before drawing line or scatter charts. Use `Chronological` when the client requires legacy left-to-right point delivery.

Canceled job example:

```json
{"type":"canceled","jobId":"job-id","status":"Canceled","stage":"Canceled","progressPercent":65,"processedRecords":10,"totalRecords":100,"point":null,"metadata":null,"error":null}
```

Event shape:

```json
{
  "type": "point",
  "jobId": "job-id",
  "status": "Running",
  "stage": "StreamingPoints",
  "progressPercent": 82,
  "processedRecords": 2,
  "totalRecords": 4,
  "point": {
    "x": "1",
    "y": 15
  },
  "metadata": null,
  "error": null
}
```

Event types:

```text
created
progress
point
completed
error
canceled
```

Frontend behavior:

- Render progress UI from `progress` events.
- Append chart points from `point` events.
- `point` events can also carry progress values, so the progress bar can continue moving while points are appended.
- Finalize chart from `completed.metadata`.
- Show a user-facing error from `error.error`.
- Stop reading and show a canceled state from `canceled`.

Persistence/replay behavior:

- Stream events are persisted in MongoDB.
- Reopening the stream after completion replays stored events.
- Multiple clients can read the same stream independently.
- If the backend was restarted while a job was active, the job can be marked as `Failed` with stage `Interrupted`.
- Canceling a job also persists a terminal event, so a later stream replay includes the `canceled` event.

Preprocessing caveat:

- Some modes require prepass statistics before points can be emitted.
- `FillWithMean` requires a mean prepass.
- `MinMax` requires min/max statistics.
- `ZScore` requires mean and standard deviation.
- Progress is pass-aware: required prepasses and the final streaming pass each receive a proportional progress range.
- During prepass stages the client receives progress events before point events.
- During the final streaming pass, progress can arrive through both `progress` and `point` events.

## Frontend Integration Notes

Recommended visualization flow:

1. Upload/select dataset.
2. Call `POST /api/v1/visualizations`.
3. Open `GET /api/v1/visualizations/{jobId}/stream`.
4. Parse NDJSON line by line.
5. Update progress UI from `progress`.
6. Append points to ECharts from `point`.
7. Mark chart complete from `completed`.
8. Use `POST /api/v1/visualizations/{jobId}/cancel` when the user cancels a running visualization.
9. Optionally call `GET /api/v1/visualizations/{jobId}` to refresh persisted status.

Use the synchronous `POST /api/v1/datasets/{datasetId}/visualize` only for small datasets or quick debug flows.
