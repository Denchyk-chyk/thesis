namespace BDFleVi.Application.Errors;

public sealed record ApiErrorResponse(
    string Type,
    string Title,
    int Status,
    string Code,
    string Detail,
    string TraceId);
