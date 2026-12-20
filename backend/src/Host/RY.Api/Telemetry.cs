using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http.Metadata;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Context;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace RY.Api;

internal static class Telemetry
{
    private static readonly Meter Meter = new("RY.Api");
    private static readonly Counter<long> Errors = Meter.CreateCounter<long>("ry.http.errors");
    public static readonly Histogram<int> Readiness = Meter.CreateHistogram<int>("ry.postgres.ready");

    public static void AddTelemetry(this WebApplicationBuilder builder, LogLevel level)
    {
        builder.Services.AddSerilog((_, config) =>
        {
            config.MinimumLevel.Is((LogEventLevel)level)
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Fatal)
                .MinimumLevel.Override("Npgsql", LogEventLevel.Fatal)
                .Filter.ByExcluding(e => e.Exception != null)
                .Enrich.FromLogContext().Enrich.WithProperty("Application", "RY.Api")
                .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName);
            if (builder.Environment.IsDevelopment())
                config.WriteTo.Console(outputTemplate: "[{Timestamp:O} {Level:u3}] {Message:lj} {Properties:j}{NewLine}");
            else config.WriteTo.Console(new JsonFormatter());
        });
        builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService("RY.Api"))
            .WithTracing(t => t.AddAspNetCoreInstrumentation().AddSource("RY.Api", "Npgsql"))
            .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddMeter("RY.Api", "Npgsql"));
    }

    public static async Task Observe(HttpContext context, RequestDelegate next)
    {
        var start = Stopwatch.GetTimestamp();
        var correlation = Guid.TryParse(context.Request.Headers["X-Correlation-ID"], out var supplied) ? supplied : Guid.NewGuid();
        context.Response.Headers["X-Correlation-ID"] = correlation.ToString();
        using var id = LogContext.PushProperty("CorrelationId", correlation);
        using var trace = LogContext.PushProperty("TraceId", Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier);
        using var module = LogContext.PushProperty("Module", context.GetEndpoint()?.Metadata.GetMetadata<ITagsMetadata>()?.Tags.FirstOrDefault() ?? "Host");
        await next(context);
        var status = context.Response.StatusCode;
        if (status >= 400) Errors.Add(1, new KeyValuePair<string, object?>("status", status));
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RY.Api")
            .LogInformation("{Method} returned {Status} in {DurationMs:F2}ms", context.Request.Method, status, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
}
