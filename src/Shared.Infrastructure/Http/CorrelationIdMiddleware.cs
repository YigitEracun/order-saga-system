using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace Shared.Infrastructure.Http;

/// <summary>
/// Makes sure every request has a CorrelationId and pushes it into the Serilog
/// context, so every log line written while handling the request carries it.
///
/// The same value is later used as the saga CorrelationId, which is what lets you
/// follow one order across four services in the logs.
/// </summary>
public class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        // Reuse the caller's id when there is one, otherwise start a new trace.
        var correlationId = context.Request.Headers.TryGetValue(HeaderName, out var value)
                            && !string.IsNullOrWhiteSpace(value)
            ? value.ToString()
            : Guid.NewGuid().ToString();

        context.Items[HeaderName] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }
}
