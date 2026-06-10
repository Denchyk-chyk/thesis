# Frontend Testing

## Automated Tests

- `npm.cmd run test` runs React component tests with mocked API and NDJSON stream responses.
- `npm.cmd run test:e2e` runs Playwright browser scenarios with mocked backend endpoints.
- `npm.cmd run test:e2e -- e2e/functional.spec.js` runs only the functional test set for chapter 5 verification.
- `npm.cmd run build` verifies the production bundle.

## Functional Playwright Tests

Functional browser tests are stored in `e2e/functional.spec.js`.

They verify the user-visible MVP workflows:

1. Register, sign out, and sign in again.
2. Upload a dataset and delete it from the Datasets page.
3. Run a grouped visualization with preprocessing options.
4. Save default Settings and confirm they are applied in Analytics.
5. Show a readable visualization error when job creation fails.

## Manual Smoke Checklist

See `../MANUAL_TEST_REPORT.md` for the full MVP manual verification report and passed test sets.

1. Start MongoDB, the ASP.NET backend, and the Vite frontend.
2. Register a new user, sign out, and sign back in.
3. Upload a small CSV and confirm it appears in the datasets table.
4. Run a visualization with `Drop records with missing values` and `None` normalization.
5. Run another visualization against the same dataset with a different preprocessing setup.
6. Upload a larger CSV, start a visualization, and confirm points appear before the job completes.
7. Cancel a running visualization and confirm the UI leaves a clear canceled state.
8. Delete a dataset and confirm it disappears after refresh.
9. Temporarily stop the backend and confirm the UI shows a readable error.
