# BDFleVi MVP Manual Test Report

Date: 2026-06-08

## Purpose

This report documents the manual smoke and regression testing session for the BDFleVi MVP. The goal was to verify that the current ASP.NET + MongoDB backend and React + Apache ECharts frontend work together as one usable data visualization workflow.

The tested flow covers user authentication, dataset upload and deletion, server-side preprocessing, NDJSON visualization streaming, chart rendering, grouped multi-series visualization, interactive range control, and repeated visualization runs with changed preprocessing parameters.

## Tested Environment

- Backend: ASP.NET API running on `http://localhost:5255`
- Frontend: Vite React app running on `http://127.0.0.1:5173`
- Database: MongoDB development instance on `127.0.0.1:27017`
- API health check: `/health` returned `Healthy`
- Browser: Chrome-based local browser

## Test Data

The following CSV datasets were prepared:

- `ManualSmoke/bdflevi-manual-smoke.csv`
  - 6 records
  - Used for fast upload, delete, and basic visualization checks.

- `ManualSmoke/bdflevi-1000-parameter-test.csv`
  - 1,000 records
  - Columns: `timestamp`, `revenue`, `cost`, `orders`, `conversionRate`, `region`, `channel`, `segment`
  - Includes numeric metrics, categorical fields, trends, periodic variation, spikes, and intentional missing values.
  - Used for preprocessing, grouping, aggregation, normalization, and streaming checks.

- `ManualSmoke/bdflevi-100000-parameter-test.csv`
  - 100,000 records
  - Columns: `timestamp`, `revenue`, `cost`, `orders`, `conversionRate`, `region`, `channel`, `segment`
  - Includes the same data shape as the 1,000-record test file, with a larger time range and sparse missing values.
  - Prepared for MVP boundary validation and load-oriented manual testing.

- `ManualSmoke/bdflevi-1000000-parameter-test.csv`
  - 1,000,000 records
  - Size: approximately 72 MB
  - Columns: `timestamp`, `revenue`, `cost`, `orders`, `conversionRate`, `region`, `channel`, `segment`
  - Includes the same analytical shape as the smaller parameter-test datasets.
  - Prepared for stress-oriented validation beyond the formal MVP target.

## Automated Verification

The following automated checks were run after frontend fixes made during the testing session:

- `npm.cmd run test`
  - Result: 13/13 tests passed.

- `npm.cmd run build`
  - Result: production frontend build passed.

These tests cover authentication behavior, upload/delete flow, visualization stream handling, multi-metric requests, grouped series rendering, chart formatting, range control behavior, and regression checks for draft settings.

## Manual Test Results

### Test Set 1: Authentication Flow

Status: Passed

Steps:

1. Registered a new user.
2. Signed out.
3. Signed in again with the same credentials.

Verified behavior:

- Registration creates an authenticated session.
- Sign out clears access to private application state.
- Login restores access to dataset and analytics pages.

### Test Set 2: Dataset CRUD

Status: Passed

Dataset: `bdflevi-manual-smoke.csv`

Steps:

1. Uploaded a small CSV dataset.
2. Confirmed that the dataset appeared in the datasets table.
3. Opened the dataset in Analytics.
4. Returned to Datasets.
5. Deleted the dataset.

Verified behavior:

- CSV upload works through the frontend and backend API.
- Dataset metadata is persisted and shown in the UI.
- Dataset deletion removes the dataset from the visible list.
- The operation is scoped to the authenticated user.

### Test Set 3: Streaming Visualization

Status: Passed

Dataset: `bdflevi-1000-parameter-test.csv`

Configuration:

- X-Axis Column: `timestamp`
- Y-Axis Metric Series: `revenue`, `cost`
- Split Series By: no category grouping
- Missing Values: `Drop records with missing values`
- Normalization: `None`
- Aggregation Method: `Average`
- Records per Aggregation Bin: `50`

Verified behavior:

- Visualization job starts successfully.
- Progress reaches 100%.
- Points are streamed from the backend.
- Chart renders after streamed points are received.
- Binned aggregation reduces 1,000 records to a smaller chart-ready point set.
- The UI remains responsive during the visualization run.

### Test Set 4: Multi-Series and Category Grouping

Status: Passed

Dataset: `bdflevi-1000-parameter-test.csv`

Configuration:

- X-Axis Column: `timestamp`
- Y-Axis Metric Series: `revenue`, `cost`
- Split Series By: `region`
- Aggregation Method: `Average`
- Records per Aggregation Bin: `50` and `100`

Verified behavior:

- Grouped visualization creates separate series for `North`, `South`, `West`, and `East`.
- Each selected metric is rendered per category.
- Legend scrolling prevents the chart layout from breaking when many series are visible.
- Tooltip values are formatted with at most two decimal places.
- Metric color families work correctly:
  - `revenue` series use blue shades.
  - `cost` series use green shades.
  - Additional metrics use their own color families.

### Test Set 5: Processing Parameters

Status: Passed

Dataset: `bdflevi-1000-parameter-test.csv`

Verified configurations:

- Missing Values:
  - `Drop records with missing values`
  - `Fill numeric gaps with mean`
  - `Interpolate numeric gaps`

- Normalization:
  - `None`
  - `Min-Max`
  - `Z-Score`

- Aggregation:
  - `Average`
  - `Sum`
  - `Median`

Verified behavior:

- Changing missing-value handling changes the resulting chart shape as expected.
- Interpolation produces smoother time-series behavior than dropping missing records.
- Min-Max normalization makes metrics with different scales visually comparable.
- `conversionRate` becomes usable in a combined chart after normalization.
- Aggregation method changes produce visibly different but coherent chart outputs.

### Test Set 6: Settings and Draft Behavior

Status: Passed

Steps:

1. Selected preprocessing and chart options in Analytics.
2. Ran a visualization.
3. Waited for the job to complete.
4. Confirmed that selected options remained visible in the form.
5. Changed draft settings without pressing `Run Visualization`.
6. Confirmed that the existing chart did not redraw.
7. Pressed `Run Visualization`.
8. Confirmed that the chart updated only after the explicit run action.

Verified behavior:

- Analytics controls behave as draft settings.
- The chart represents the latest executed visualization job, not every intermediate form change.
- This prevents confusing redraws and preserves a predictable user workflow.

## Issues Found and Fixed During Testing

The following issues were discovered during manual testing and fixed immediately:

- Tooltip numeric values showed excessive decimal precision.
  - Fixed by formatting chart tooltip and y-axis values with at most two decimal places.

- `Streamed Data Range` looked interactive but did not change the chart.
  - Fixed by making the range slider control the number of visible streamed points.

- Changing Analytics settings caused the chart to redraw before pressing `Run Visualization`.
  - Fixed by separating draft form state from the rendered visualization snapshot.

- Series colors were assigned by order rather than by metric meaning.
  - Fixed by assigning color families per metric.

- Settings page terminology did not match Analytics terminology.
  - Fixed by aligning labels such as `Missing Values`, `Records per Aggregation Bin`, and missing-value strategy names.

- Numeric X-axis selections behaved like category labels and did not change chart geometry meaningfully.
  - Fixed by rendering numeric X values on an ECharts `value` axis and passing data points as `[x, y]` pairs.

- X-axis values could be affected by metric normalization when the X-axis column was also selected as a Y metric.
  - Fixed by preserving the raw X-axis value separately from normalized Y-series values during streaming aggregation.

- Chart rendering updated too frequently during streaming and could visually obscure the gradual loading experience.
  - Fixed by throttling ECharts redraws during active streaming to at most one update every two seconds, while keeping progress and streamed data ingestion immediate.

- Chart update animations were too slow for frequent incremental updates.
  - Fixed by reducing ECharts update animation duration to a short 180 ms linear transition.

- Chart redraw frequency was hard-coded and could not be adjusted by the user.
  - Fixed by adding a `Chart Redraw Interval` control in Analytics and Settings.

- The unused `View Mode` switch exposed a non-functional `Detailed` mode.
  - Fixed by removing the switch; detailed output can be achieved by setting `Records per Aggregation Bin` to `1`.

- Analytics parameters could scroll away together with the chart, making long configuration sessions uncomfortable.
  - Fixed by making the Analytics parameter panel independently scrollable on desktop.

- The stop/cancel control was not visually clear during active streaming.
  - Fixed by showing a visible `Stop Visualization` action while a job is running.

- Streaming showed short-term trends first because points were emitted only in chronological order.
  - Fixed by adding a configurable `Streaming Strategy` with `Overview first, then details` as the default and `Chronological order` as a fallback.

- Overview-first streaming can send chart points out of X-axis order.
  - Fixed by sorting and de-duplicating received chart points before rendering and before applying the visible data range slider.

- Overview-first points could arrive too quickly for the user to see progressive refinement.
  - Fixed by revealing received overview-first points in controlled batches on the frontend, using the configured chart redraw interval.

- `Streamed Data Range` only allowed changing the ending point of the visible range.
  - Fixed by replacing it with a two-handle range control for selecting both the visible start and end.

## Current MVP Validation Summary

The tested MVP successfully demonstrates the core architectural idea of BDFleVi:

1. A user can authenticate.
2. A user can upload a dataset.
3. Dataset records are stored through the backend and MongoDB.
4. A visualization job can be created for a selected dataset.
5. Server-side preprocessing and aggregation are applied before visualization.
6. Processed chart points are streamed to the frontend.
7. React receives streamed data and renders it with Apache ECharts.
8. The same dataset can be visualized multiple times with different preprocessing settings.

This confirms that dataset persistence and visualization processing are separate stages. A stored dataset can be reused for multiple visualization runs without re-uploading the file.

## Known Scope Limits

This report documents manual MVP smoke and regression testing. It does not replace full performance, load, or security testing.

The 1,000-record dataset validates functional behavior and user experience. A 100,000-record dataset has been prepared for load-oriented validation of the stated MVP boundary. A 1,000,000-record dataset is available for stress-oriented experiments beyond the MVP target.

## Conclusion

The manual testing session confirms that the current BDFleVi MVP is functionally coherent and ready to be used as the basis for further algorithm-specific processing work and thesis documentation.

The tested implementation demonstrates the main product workflow: authenticated dataset management, reusable dataset storage, server-side preprocessing, progressive streaming, and interactive visualization.
