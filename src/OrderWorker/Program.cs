using Microsoft.Extensions.Logging;
using OrderWorker;
using OrderWorker.Implements;
using OrderWorker.Interface;
using Shared.Logging;
using Microsoft.Extensions.Logging.Console;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.Sources.Clear();
builder.Configuration.AddEnvironmentVariables();

var workerServiceName = Environment.GetEnvironmentVariable("SERVICE_NAME") ?? "order-worker";

builder.Logging.ClearProviders();
builder.Logging.AddConsoleFormatter<UnifiedJsonConsoleFormatter, ConsoleFormatterOptions>();
builder.Logging.AddConsole(options =>
{
    options.FormatterName = UnifiedJsonConsoleFormatter.FormatterName;
    options.IncludeScopes = true;
});

builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
var rabbitSettings = RabbitMqSettings.FromEnvironment();
var smtpSettings = SmtpSettings.FromEnvironment();
var redisSettings = RedisSettings.FromEnvironment();

builder.Services.AddSingleton(rabbitSettings);
builder.Services.AddSingleton(smtpSettings);
builder.Services.AddSingleton(redisSettings);
builder.Services.AddSingleton<IProcessedOrderStore, RedisProcessedOrderStore>();
var useFakeEmail = string.Equals(
    Environment.GetEnvironmentVariable("EMAIL_SENDER"), "fake", StringComparison.OrdinalIgnoreCase);

if (useFakeEmail)
    builder.Services.AddSingleton<IEmailSender, FakeEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
var bootLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OrderWorker");
using (bootLogger.BeginScope(new Dictionary<string, object?>
{
    ["service"] = workerServiceName,
    ["correlation_id"] = (string?)null,
    ["order_id"] = (string?)null,
    ["user_id"] = (string?)null,
    ["exception"] = (string?)null
}))
{
    bootLogger.LogInformation("OrderWorker starting with service={Service}", workerServiceName);
}
host.Run();