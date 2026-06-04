using System.Text.Json;
using BDFleVi.Application.Errors;
using BDFleVi.Infrastructure.Errors;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BDFleVi.Tests.Errors;

public sealed class ApiExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WritesTypedErrorForApiException()
    {
        var context = new DefaultHttpContext
        {
            Response = { Body = new MemoryStream() }
        };
        var middleware = new ApiExceptionHandlingMiddleware(
            NullLogger<ApiExceptionHandlingMiddleware>.Instance,
            new FakeEnvironment());

        await middleware.InvokeAsync(
            context,
            _ => throw ApiException.Forbidden("Dataset belongs to another user."));

        context.Response.Body.Position = 0;
        var response = await JsonSerializer.DeserializeAsync<ApiErrorResponse>(
            context.Response.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.NotNull(response);
        Assert.Equal("Forbidden", response.Code);
        Assert.Equal("Dataset belongs to another user.", response.Detail);
    }

    [Fact]
    public async Task InvokeAsync_HidesUnexpectedExceptionDetailsOutsideDevelopment()
    {
        var context = new DefaultHttpContext
        {
            Response = { Body = new MemoryStream() }
        };
        var middleware = new ApiExceptionHandlingMiddleware(
            NullLogger<ApiExceptionHandlingMiddleware>.Instance,
            new FakeEnvironment { EnvironmentName = Environments.Production });

        await middleware.InvokeAsync(context, _ => throw new Exception("secret detail"));

        context.Response.Body.Position = 0;
        var response = await JsonSerializer.DeserializeAsync<ApiErrorResponse>(
            context.Response.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.NotNull(response);
        Assert.Equal("InternalError", response.Code);
        Assert.Equal("An unexpected server error occurred.", response.Detail);
    }

    [Fact]
    public async Task InvokeAsync_DoesNotWriteErrorForClientCancellation()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();
        var context = new DefaultHttpContext
        {
            RequestAborted = cancellationTokenSource.Token,
            Response = { Body = new MemoryStream() }
        };
        var middleware = new ApiExceptionHandlingMiddleware(
            NullLogger<ApiExceptionHandlingMiddleware>.Instance,
            new FakeEnvironment());

        await middleware.InvokeAsync(
            context,
            _ => throw new OperationCanceledException(cancellationTokenSource.Token));

        Assert.Equal(0, context.Response.Body.Length);
    }

    private sealed class FakeEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "BDFleVi.Tests";

        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
