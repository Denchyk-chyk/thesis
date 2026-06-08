namespace BDFleVi.Application.Errors;

public enum ApiErrorCode
{
    ValidationFailed,
    NotFound,
    Forbidden,
    Conflict,
    RateLimitExceeded,
    UnsupportedFormat,
    InternalError
}
