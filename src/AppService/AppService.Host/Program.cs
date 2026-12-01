using Prometheus;
using Asp.Versioning;
using Carts.Module.Infrastructure;
using Catalog.Module.Endpoints.Contoller;
using Catalog.Module.Infrastructure;
using Infrastructure.Warehouse;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Notifications.Module;
using Orders.Module;
using Shared.Database;
using Shared.Errors;
using Shared.Middleware;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Users.Module;
using System.Net;

using Microsoft.AspNetCore.HttpOverrides;
var builder = WebApplication.CreateBuilder(args);

var serviceName = builder.Configuration["SERVICE_NAME"] ?? "appservice";
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    options.UseUtcTimestamp = true;
    options.JsonWriterOptions = new System.Text.Json.JsonWriterOptions { Indented = false };
});
builder.Services.AddSingleton<Microsoft.Extensions.Logging.IExternalScopeProvider, Microsoft.Extensions.Logging.LoggerExternalScopeProvider>();

// Register Modules & Infrastructure
builder.Services.AddUsersModule(builder.Configuration);
builder.Services.AddOrdersModule(builder.Configuration);
builder.Services.AddCatalogInfrastructure(builder.Configuration);
builder.Services.AddNotificationsModule(builder.Configuration);
builder.Services.AddWarehouseInfrastructure(builder.Configuration);
builder.Services.AddCartInfrastructure(builder.Configuration);

builder.Services.AddDatabaseReplicaRouting();

// JWT Configuration
var jwtKey = builder.Configuration["JWT_KEY"]
    ?? throw new InvalidOperationException(
        "JWT_KEY configuration is missing.");

var jwtIssuer = builder.Configuration["JWT_ISSUER"]
    ?? throw new InvalidOperationException(
        "JWT_ISSUER configuration is missing.");

var jwtAudience = builder.Configuration["JWT_AUDIENCE"]
    ?? throw new InvalidOperationException(
        "JWT_AUDIENCE configuration is missing.");

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "JWT_KEY must contain at least 32 bytes.");
}

var trustedProxyIp = builder.Configuration[
    "ForwardedHeaders:KnownProxies"];

if (!IPAddress.TryParse(trustedProxyIp, out var trustedProxyAddress))
{
    throw new InvalidOperationException(
        "A valid trusted proxy IP must be configured.");
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto;

    // Only one reverse proxy exists in the current topology.
    options.ForwardLimit = 1;

    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();

    options.KnownProxies.Add(trustedProxyAddress);

    if (trustedProxyAddress.AddressFamily ==
        System.Net.Sockets.AddressFamily.InterNetwork)
    {
        options.KnownProxies.Add(
            trustedProxyAddress.MapToIPv6());
    }
    options.KnownProxies.Add(IPAddress.Parse("::ffff:172.24.0.5"));
});

// Authentication
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),

                ValidateLifetime = true,
                RequireExpirationTime = true,

                ClockSkew = TimeSpan.FromSeconds(30),

                NameClaimType = ClaimTypes.Name,
                RoleClaimType = ClaimTypes.Role,

                ValidAlgorithms =
                [
                    SecurityAlgorithms.HmacSha256
                ]
            };
    });    // Authorization
    builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();


// Controllers + Application Parts + Validation + Enums
builder.Services.AddControllers()
    .AddApplicationPart(typeof(UsersModule).Assembly)
    .AddApplicationPart(OrdersModule.ModuleAssembly)
    .AddApplicationPart(typeof(ProductsController).Assembly)
    .AddApplicationPart(NotificationsModuleExtensions.ModuleAssembly)
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var details = context.ModelState
                .Where(entry => entry.Value!.Errors.Count > 0)
                .SelectMany(entry => entry.Value!.Errors.Select(error =>
                    $"{entry.Key}: {error.ErrorMessage}"));

            var error = new ApiError(
                "VALIDATION_ERROR",
                "Ø§Ù„Ø¨ÙŠØ§Ù†Ø§Øª Ø§Ù„Ù…Ø¯Ø®Ù„Ø© ØºÙŠØ± ØµØ­ÙŠØ­Ø©",
                details
            );

            return new ObjectResult(error)
            {
                StatusCode = 422
            };
        };
    });

// API Versioning
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
}).AddMvc();

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? [
        "http://localhost:5173",
        "http://localhost:3000",
        "http://localhost:8080"
    ];

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

app.Use(async (context, next) =>
{
    var incomingCorrelation = context.Request.Headers["X-Correlation-ID"].FirstOrDefault();
    var correlationId = string.IsNullOrWhiteSpace(incomingCorrelation)
        ? context.TraceIdentifier
        : incomingCorrelation.Trim();

    var previousCorrelation = Shared.Correlation.CorrelationIdContext.Current;
    Shared.Correlation.CorrelationIdContext.Current = correlationId;
    context.Response.Headers["X-Correlation-ID"] = correlationId;
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        return Task.CompletedTask;
    });

    var orderId = context.Request.RouteValues.TryGetValue("orderId", out var oid) ? oid?.ToString() : null;
    var userId = context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                 ?? context.User?.FindFirst("sub")?.Value;

    var scopeState = new Dictionary<string, object?>
    {
        ["service"] = serviceName,
        ["correlation_id"] = correlationId,
        ["order_id"] = orderId,
        ["user_id"] = userId,
        ["exception"] = (string?)null
    };

    using (context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RequestScope").BeginScope(scopeState))
    {
        try
        {
            await next();
        }
        finally
        {
            Shared.Correlation.CorrelationIdContext.Current = previousCorrelation;
        }
    }
});

app.UseForwardedHeaders();

// Apply Database Migrations
app.Services.MigrateUsersModule();
app.Services.MigrateOrdersModule();
app.Services.MigrateNotificationsModule();
app.Services.MigrateCatalogModule();

// HSTS - Enable only outside Development
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Security Headers Middleware
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;

    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";

    headers["Permissions-Policy"] =
        "camera=(), microphone=(), geolocation=()";

    if (!context.Request.Path.StartsWithSegments(
        "/swagger",
        StringComparison.OrdinalIgnoreCase))
    {
        headers["Content-Security-Policy"] =
            "default-src 'none'; frame-ancestors 'none'; " +
            "base-uri 'none'; form-action 'none'";
    }

    await next();
});

// Swagger UI
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Error Handling Middleware
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<ServedByMiddleware>();
app.UseHttpsRedirection();

app.UseRouting();
app.UseHttpMetrics();
app.MapHealthChecks("/health");

app.UseAuthentication();
app.UseAuthorization();

app.UseReadYourOwnWritesRouting();

app.MapControllers();

app.MapMetrics("/metrics");

app.Run();