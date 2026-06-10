# Specification Alignment Notes

This document lists the places where the use-case specification should be adjusted to match the current implementation of BDFleVi.

## Notes For The Text

1. **System Admin is future scope, not MVP scope.**
   The text mentions a secondary actor, `System Admin`, who manages quotas and global settings. In the current MVP there is no separate admin panel or admin role. User-level settings are available in the React interface, but administrative quota management is future scope.

2. **Authentication uses JWT, but the client storage wording should be precise.**
   The text says that JWT is stored in an HttpOnly cookie or LocalStorage. In the current implementation the frontend works with token-based authenticated API calls. Avoid claiming HttpOnly-cookie storage unless it is explicitly implemented in the final version.

3. **Upload validation is file-size based, not strictly record-count based.**
   The MVP target is stable processing of up to 100,000 records, but the implemented upload guard is primarily based on accepted file size and supported format. The current upload limit was raised to support larger CSV files for testing. Therefore, the use case should distinguish the formal MVP performance target from the technical upload-size constraint.

4. **Datasets are persisted in MongoDB records, not only saved as raw files.**
   After upload, the system parses CSV/JSON input, stores metadata, and persists parsed records in MongoDB. The raw storage step exists as part of the upload pipeline, but the important architectural point is that later visualization jobs read dataset records from MongoDB by dataset and user ownership.

5. **Preprocessing is not a one-time transformation of the dataset.**
   The text should not imply that configuring preprocessing permanently modifies a stored dataset. In the current architecture, dataset storage and visualization preprocessing are separate. A user can upload one dataset and run multiple visualization jobs with different preprocessing, aggregation, normalization, chart, and streaming options.

6. **UC-3 and UC-4 should mention asynchronous visualization jobs.**
   The current implementation does not return a single final JSON payload after preprocessing. Instead, the frontend creates a visualization job, then reads an NDJSON stream from `/visualizations/{jobId}/stream`. Stream events include `created`, `progress`, `point`, `completed`, `error`, and `canceled`.

7. **The visualization stream is chunked, not one visible update per backend event.**
   The backend writes NDJSON events and flushes them in batches. The frontend accumulates received points, smooths the progress bar, and throttles ECharts redraws. This should be described as progressive streaming rather than immediate rendering of every individual backend event.

8. **Binned aggregation is server-side and per visualization job.**
   The text correctly emphasizes binned aggregation, but it should clarify that binning is applied during visualization job processing. It reduces the number of chart points before they reach ECharts, which prevents excessive browser rendering load.

9. **Interactive visualization is implemented through ECharts configuration, not a custom Canvas renderer.**
   The text can mention HTML5 Canvas as the rendering technology used by Apache ECharts, but the application itself does not manually draw on Canvas. The frontend prepares ECharts options and lets the library render the chart.

10. **Use-case preconditions should include ownership isolation.**
    Datasets and visualization jobs are tied to the authenticated user. A user should only list, delete, process, or stream their own datasets/jobs.

11. **Settings are split between defaults and per-run options.**
    The Settings page stores default processing and visualization preferences. The Analytics page allows the user to override the same parameters for a concrete visualization run.

12. **MVP does not include CI/CD or production deployment.**
    If the chapter mentions CI pipelines, deployment, or production secrets, this should be framed as future work or engineering extension. The current MVP focuses on local/backend/frontend validation, API contracts, automated tests, smoke tests, and manual performance checks.

## Suggested Use-Case List

- Authenticate user
- Upload dataset
- Review uploaded datasets
- Delete dataset
- Configure processing defaults
- Run visualization job
- Stream visualization progress and points
- Stop visualization job
- Interact with rendered chart

## PlantUML Use-Case Diagram

```plantuml
@startuml
left to right direction

actor "Data Analyst" as Analyst
actor "System Admin\n(future scope)" as Admin

rectangle "BDFleVi MVP" {
  usecase "Authenticate user" as UCAuth
  usecase "Manage session" as UCSession
  usecase "Upload dataset\n(CSV/JSON)" as UCUpload
  usecase "Review datasets" as UCReview
  usecase "Delete dataset" as UCDelete
  usecase "Configure processing defaults" as UCSettings
  usecase "Run visualization job" as UCRunJob
  usecase "Choose preprocessing options" as UCPreprocess
  usecase "Choose chart mapping" as UCMapping
  usecase "Stream progress and chart points" as UCStream
  usecase "Stop visualization job" as UCStop
  usecase "Interact with chart\n(tooltips, zoom, range)" as UCChart

  usecase "Manage global quotas" as UCQuotas
  usecase "Manage global settings" as UCGlobalSettings
}

Analyst --> UCAuth
Analyst --> UCSession
Analyst --> UCUpload
Analyst --> UCReview
Analyst --> UCDelete
Analyst --> UCSettings
Analyst --> UCRunJob
Analyst --> UCStop
Analyst --> UCChart

UCRunJob .> UCPreprocess : <<include>>
UCRunJob .> UCMapping : <<include>>
UCRunJob .> UCStream : <<include>>
UCChart .> UCStream : <<extend>>

Admin --> UCQuotas
Admin --> UCGlobalSettings
UCQuotas ..> UCAuth : <<requires>>
UCGlobalSettings ..> UCAuth : <<requires>>

note right of Admin
  Future scope.
  Not implemented in the current MVP.
end note

note bottom of UCStream
  Implemented as NDJSON job stream:
  created, progress, point,
  completed, error, canceled.
end note

@enduml
```

## Sequence UML For Visualization Job

```plantuml
@startuml
actor "Data Analyst" as User
participant "React SPA" as Frontend
participant "ASP.NET API" as API
participant "Visualization Job Service" as JobService
database "MongoDB" as Mongo
participant "Visualization Processor" as Processor
participant "Apache ECharts" as ECharts

User -> Frontend : Click Run Visualization
Frontend -> API : POST /api/v1/visualizations
API -> JobService : Create job for authenticated user
JobService -> Mongo : Store job metadata
JobService --> API : jobId + streamUrl
API --> Frontend : 202 Accepted

Frontend -> API : GET /visualizations/{jobId}/stream
API -> JobService : Stream job events
JobService -> Processor : Process dataset records
Processor -> Mongo : Stream dataset records

loop while job is running
  Processor -> JobService : progress / point event
  JobService -> Mongo : Persist stream event
  JobService --> API : Read event batch
  API --> Frontend : NDJSON chunk
  Frontend -> Frontend : Update target progress and append points
  Frontend -> ECharts : Throttled chart redraw
end

Processor -> JobService : completed event
JobService -> Mongo : Mark job completed
API --> Frontend : completed event
Frontend -> ECharts : Render final chart state

@enduml
```
