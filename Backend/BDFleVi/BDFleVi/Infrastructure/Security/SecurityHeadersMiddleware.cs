namespace BDFleVi.Infrastructure.Security;

public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate next;
    private readonly IWebHostEnvironment environment;

    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment)
    {
        this.next = next;
        this.environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            var scriptSource = environment.IsDevelopment()
                ? "script-src 'self' 'unsafe-eval';"
                : "script-src 'self';";

            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "no-referrer");
            headers.TryAdd("Permissions-Policy", "geolocation=(), microphone=(), camera=()");
            headers.TryAdd("Content-Security-Policy", $"default-src 'self'; {scriptSource} frame-ancestors 'none'; object-src 'none'");
            return Task.CompletedTask;
        });

        await next(context);
    }
}
