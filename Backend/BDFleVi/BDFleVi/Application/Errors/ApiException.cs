using Microsoft.AspNetCore.Http;

namespace BDFleVi.Application.Errors;

public sealed class ApiException : Exception
{
    public ApiException(ApiErrorCode code, string message, int statusCode)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public ApiErrorCode Code { get; }

    public int StatusCode { get; }

    public static ApiException Validation(string message)
    {
        return new ApiException(ApiErrorCode.ValidationFailed, message, StatusCodes.Status400BadRequest);
    }

    public static ApiException NotFound(string message)
    {
        return new ApiException(ApiErrorCode.NotFound, message, StatusCodes.Status404NotFound);
    }

    public static ApiException Forbidden(string message)
    {
        return new ApiException(ApiErrorCode.Forbidden, message, StatusCodes.Status403Forbidden);
    }

    public static ApiException Conflict(string message)
    {
        return new ApiException(ApiErrorCode.Conflict, message, StatusCodes.Status409Conflict);
    }

    public static ApiException UnsupportedFormat(string message)
    {
        return new ApiException(ApiErrorCode.UnsupportedFormat, message, StatusCodes.Status400BadRequest);
    }
}
