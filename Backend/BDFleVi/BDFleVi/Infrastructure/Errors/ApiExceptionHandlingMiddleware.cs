using BDFleVi.Application.Errors;

namespace BDFleVi.Infrastructure.Errors;

public sealed class ApiExceptionHandlingMiddleware : IMiddleware
{
    private readonly ILogger<ApiExceptionHandlingMiddleware> logger;
    private readonly IHostEnvironment environment;

    public ApiExceptionHandlingMiddleware(
        ILogger<ApiExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        this.logger = logger;
        this.environment = environment;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (ApiException exception)
        {
            await WriteErrorAsync(
                context,
                exception.StatusCode,
                exception.Code,
                exception.Message,
                exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            await WriteErrorAsync(
                context,
                StatusCodes.Status400BadRequest,
                ApiErrorCode.ValidationFailed,
                "Request could not be processed.",
                exception.Message);
        }
        catch (NotSupportedException exception)
        {
            await WriteErrorAsync(
                context,
                StatusCodes.Status400BadRequest,
                ApiErrorCode.UnsupportedFormat,
                "Operation is not supported.",
                exception.Message);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug("Request was canceled by the client.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unhandled API exception.");

            var detail = environment.IsDevelopment()
                ? exception.Message
                : "An unexpected server error occurred.";

            await WriteErrorAsync(
                context,
                StatusCodes.Status500InternalServerError,
                ApiErrorCode.InternalError,
                "Internal server error.",
                detail);
        }
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        ApiErrorCode code,
        string title,
        string detail)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var response = new ApiErrorResponse(
            $"https://bdflevi.local/errors/{code}",
            title,
            statusCode,
            code.ToString(),
            detail,
            context.TraceIdentifier);

        await context.Response.WriteAsJsonAsync(response);
    }
}
