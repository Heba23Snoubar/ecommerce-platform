using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shared.Correlation;

namespace Shared.Middleware;

public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;
    private readonly string _serviceName;

    public CorrelationIdMiddleware(
        RequestDelegate next,
        ILogger<CorrelationIdMiddleware> logger,
        string? serviceName = null)
    {
        _next = next;
        _logger = logger;
        _serviceName = string.IsNullOrWhiteSpace(serviceName) ? "appservice" : serviceName;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].FirstOrDefault();
        var correlationId = string.IsNullOrWhiteSpace(incoming)
            ? Guid.NewGuid().ToString("N")
            : incoming.Trim();

        var previousId = CorrelationIdContext.Current;
        CorrelationIdContext.Current = correlationId;

        context.Items[ItemKey] = correlationId;
        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        var orderId = context.Request.RouteValues.TryGetValue("orderId", out var oid)
            ? oid?.ToString()
            : null;

        var userId = context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? context.User?.FindFirst("sub")?.Value;

        var scopeState = new Dictionary<string, object?>
        {
            ["service"] = _serviceName,
            ["correlation_id"] = correlationId,
            ["order_id"] = orderId,
            ["user_id"] = userId,
            ["exception"] = (string?)null
        };

        try
        {
            using (_logger.BeginScope(scopeState))
            {
                await _next(context);
            }
        }
        finally
        {
            CorrelationIdContext.Current = previousId;
        }
    }
}
