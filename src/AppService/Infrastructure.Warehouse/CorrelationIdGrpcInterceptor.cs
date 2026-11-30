using Grpc.Core;
using Grpc.Core.Interceptors;
using Shared.Correlation;

namespace Infrastructure.Warehouse;

public sealed class CorrelationIdGrpcInterceptor : Interceptor
{
    public const string MetadataKey = "x-correlation-id";

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var updatedContext = AttachCorrelationMetadata(context);
        return continuation(request, updatedContext);
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        BlockingUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var updatedContext = AttachCorrelationMetadata(context);
        return continuation(request, updatedContext);
    }

    private static ClientInterceptorContext<TRequest, TResponse> AttachCorrelationMetadata<TRequest, TResponse>(
        ClientInterceptorContext<TRequest, TResponse> context)
        where TRequest : class
        where TResponse : class
    {
        var correlationId = CorrelationIdContext.Current;
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            return context;
        }

        var headers = context.Options.Headers ?? new Metadata();
        var existing = headers.Get(MetadataKey);
        if (existing is null)
        {
            headers.Add(MetadataKey, correlationId);
        }

        var newOptions = context.Options.WithHeaders(headers);
        return new ClientInterceptorContext<TRequest, TResponse>(
            context.Method,
            context.Host,
            newOptions);
    }
}
