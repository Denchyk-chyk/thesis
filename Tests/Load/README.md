# k6 Load Testing

This folder contains API-level load tests for chapter 5 system testing.

The current script verifies the MVP-sized visualization flow against a real local backend and MongoDB:

1. Check `/health`.
2. Register a temporary user.
3. Upload `ManualSmoke/bdflevi-100000-parameter-test.csv`.
4. Create a visualization job.
5. Read the NDJSON stream until `completed`.
6. Delete the uploaded dataset during teardown.

## Prerequisites

- MongoDB is running locally.
- Backend is running on `http://localhost:5255`.
- k6 is available in `PATH`.

The frontend is not required for this test because k6 calls the API directly.

## Run

From the repository root:

```powershell
k6 run .\Tests\Load\k6-visualization-load.js
```

Expected result for the baseline MVP run:

- `checks` should be close to or equal to 100%.
- `http_req_failed` should be 0%.
- `visualization_stream_completed` should be 100%.
- `visualization_point_events` should be greater than 0.
- `dataset_upload_duration`, `visualization_job_create_duration`, and `visualization_stream_duration` should be visible in the summary.

## Optional Parameters

```powershell
$env:API_BASE_URL="http://localhost:5255"
$env:BIN_SIZE="500"
$env:STREAMING_STRATEGY="OverviewFirst"
$env:K6_VUS="1"
$env:K6_ITERATIONS="1"
k6 run .\Tests\Load\k6-visualization-load.js
```

Use more than one VU carefully: the backend intentionally limits active visualization jobs per user, and dataset upload has rate limits. The baseline MVP evidence should use the default single-user run.
