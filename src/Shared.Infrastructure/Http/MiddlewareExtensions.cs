using Microsoft.AspNetCore.Builder;

namespace Shared.Infrastructure.Http;

public static class MiddlewareExtensions
{
    /// <summary>
    /// Order matters: the exception handler must sit inside the correlation-id
    /// middleware so error logs and error responses still carry the id.
    /// </summary>
    public static IApplicationBuilder UseSharedWebPipeline(this IApplicationBuilder app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<GlobalExceptionMiddleware>();
        return app;
    }
}
