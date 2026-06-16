# BDFleVi

BDFleVi, or Big Data Flexible Visualizer, is a web application for uploading datasets, preprocessing them on the server, and visualizing streamed aggregated results in the browser.

The project uses:

- ASP.NET Core + MongoDB for the backend;
- React + Bootstrap + Apache ECharts for the frontend;
- Playwright, xUnit, and k6 for testing.

## Project Structure

```text
Backend/BDFleVi/        ASP.NET Core API, MongoDB persistence, tests, API docs
Frontend/               React SPA, chart UI, component and e2e tests
ManualSmoke/            CSV datasets used for manual and load testing
Tests/Load/             k6 load testing script
scripts/                helper scripts for local development startup
```

For a file-by-file explanation, see:

- `APPENDIX_A_BACKEND_PROJECT_STRUCTURE.md`
- `APPENDIX_B_FRONTEND_PROJECT_STRUCTURE.md`

## Prerequisites

Install these tools before running the application:

- .NET SDK 10 or compatible SDK used by the project;
- Node.js and npm;
- MongoDB running locally on `mongodb://127.0.0.1:27017`;
- k6 only if load testing is needed.

## Quick Start

From the repository root, run the PowerShell helper:

```powershell
.\scripts\start-dev.ps1
```

Or use the bash helper from Git Bash/Linux/macOS:

```bash
./scripts/start-dev.sh
```

The helpers start:

- backend API: `http://localhost:5255`
- frontend UI: `http://127.0.0.1:5173`

MongoDB must already be running.

## Manual Startup

Start the backend:

```powershell
dotnet run --project .\Backend\BDFleVi\BDFleVi\BDFleVi.csproj
```

Start the frontend in another terminal:

```powershell
cd .\Frontend
npm.cmd install
npm.cmd run dev -- --host 127.0.0.1
```

Open:

```text
http://127.0.0.1:5173
```

## Build

Backend:

```powershell
dotnet build .\Backend\BDFleVi\BDFleVi.slnx
```

Frontend:

```powershell
cd .\Frontend
npm.cmd run build
```

## Testing

Backend regression suite:

```powershell
dotnet test .\Backend\BDFleVi\Tests\BDFleVi.Tests\BDFleVi.Tests.csproj
```

Frontend component tests:

```powershell
cd .\Frontend
npm.cmd run test
```

Frontend e2e tests:

```powershell
cd .\Frontend
npm.cmd run test:e2e
```

k6 load test:

```powershell
k6 run .\Tests\Load\k6-visualization-load.js
```

More details:

- `Backend/BDFleVi/TESTING.md`
- `Frontend/TESTING.md`
- `Tests/Load/README.md`

## Documentation

- `Backend/BDFleVi/API_CONTRACT.md` describes the HTTP API.
- `Backend/BDFleVi/PROCESSING_RULES.md` describes preprocessing and aggregation rules.
- `APPENDICES_C_D_E_DOCUMENTATION.md` contains compact appendix-ready documentation.
- `CHAPTER_5_TESTING_AND_DEPLOYMENT.md` contains the prepared testing/deployment chapter draft.

## Notes

The MVP target is stable processing and visualization of datasets up to 100,000 records. Larger stress datasets may be used experimentally, but they are outside the formal MVP boundary.
