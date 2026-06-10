# Backend Testing

## Integration Tests

Integration tests are stored in `Tests/BDFleVi.Tests/Integration`.

They start the ASP.NET Core API through `WebApplicationFactory<Program>` and use a real local MongoDB instance on `mongodb://127.0.0.1:27017`. Each test run creates an isolated temporary database named `bdflevi_integration_<guid>` and drops it after the run.

Run only the integration suite:

```powershell
dotnet test .\Backend\BDFleVi\Tests\BDFleVi.Tests\BDFleVi.Tests.csproj --filter FullyQualifiedName~Integration
```

Current integration scenarios:

1. Health endpoint returns API and MongoDB status.
2. Register, login, and refresh return usable JWT tokens.
3. Dataset upload, list, MongoDB persistence, and delete work for the authenticated user.
4. A different user cannot read or delete another user's dataset.
5. Visualization job creation and NDJSON stream return created, point, and completed events.

Run the full backend regression suite:

```powershell
dotnet test .\Backend\BDFleVi\Tests\BDFleVi.Tests\BDFleVi.Tests.csproj
```
