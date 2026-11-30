package com.ecommerce.warehouse.grpc;

import io.grpc.Context;
import io.grpc.Contexts;
import io.grpc.Metadata;
import io.grpc.ServerCall;
import io.grpc.ServerCallHandler;
import io.grpc.ServerInterceptor;
import org.slf4j.MDC;
import org.springframework.grpc.server.GlobalServerInterceptor;
import org.springframework.stereotype.Component;

@Component
@GlobalServerInterceptor 
public class CorrelationIdServerInterceptor implements ServerInterceptor {

    public static final String CORRELATION_HEADER = "x-correlation-id";
    public static final String MDC_KEY = "correlation_id";
    public static final Context.Key<String> CORRELATION_ID_KEY = Context.key(MDC_KEY);

    private static final Metadata.Key<String> CORRELATION_METADATA_KEY =
            Metadata.Key.of(CORRELATION_HEADER, Metadata.ASCII_STRING_MARSHALLER);

    @Override
    public <ReqT, RespT> ServerCall.Listener<ReqT> interceptCall(
            ServerCall<ReqT, RespT> call,
            Metadata headers,
            ServerCallHandler<ReqT, RespT> next) {

        String raw = headers.get(CORRELATION_METADATA_KEY);
        String correlationId = (raw == null || raw.isBlank()) ? "missing-correlation-id" : raw.trim();

        Context ctx = Context.current().withValue(CORRELATION_ID_KEY, correlationId);
        MDC.put(MDC_KEY, correlationId);
        try {
            ServerCall.Listener<ReqT> listener = Contexts.interceptCall(ctx, call, headers, next);
            return new MdcWrappingListener<>(listener, correlationId);
        } finally {
            MDC.remove(MDC_KEY);
        }
    }

    private static final class MdcWrappingListener<ReqT> extends ServerCall.Listener<ReqT> {
        private final ServerCall.Listener<ReqT> delegate;
        private final String correlationId;

        private MdcWrappingListener(ServerCall.Listener<ReqT> delegate, String correlationId) {
            this.delegate = delegate;
            this.correlationId = correlationId;
        }

        private void runMdc(Runnable r) {
            String prev = MDC.get(MDC_KEY);
            MDC.put(MDC_KEY, correlationId);
            try {
                r.run();
            } finally {
                if (prev == null) MDC.remove(MDC_KEY);
                else MDC.put(MDC_KEY, prev);
            }
        }

        @Override
        public void onMessage(ReqT message) {
            runMdc(() -> delegate.onMessage(message));
        }

        @Override
        public void onHalfClose() {
            runMdc(delegate::onHalfClose);
        }

        @Override
        public void onCancel() {
            runMdc(delegate::onCancel);
        }

        @Override
        public void onComplete() {
            runMdc(delegate::onComplete);
        }

        @Override
        public void onReady() {
            runMdc(delegate::onReady);
        }
    }
}