using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// What every service does the same way: find other services by name, report traces, answer a health
// check, and speak the same JSON. It is based on the file Aspire's template generates, cut down.
//
// This is shared code between services. It is allowed because it holds plumbing only. The moment a
// business rule lands in here, the services stop being independent.
//
// Left out on purpose: the template also switches on automatic retries for every outgoing call
// (AddStandardResilienceHandler). Retries are a decision with consequences (chapters 5 and 22), so in
// this build they are not made for you.
public static class Extensions
{
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging => logging.IncludeFormattedMessage = true);
        builder.Services.AddOpenTelemetry().WithTracing(tracing => tracing
            .AddSource(builder.Environment.ApplicationName)
            .AddAspNetCoreInstrumentation(options => options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
            .AddHttpClientInstrumentation());
        // Traces are sent only when someone is listening. Aspire sets this address; without it, nothing is sent.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            builder.Services.AddOpenTelemetry().UseOtlpExporter();

        builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy());

        // A name such as "http://orders" becomes a real address. Aspire supplies it when it starts the service.
        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http => http.AddServiceDiscovery());

        // The Python services use snake_case names in JSON (order_id). These do too, so that either
        // set of services can be driven by the same client.
        builder.Services.Configure<JsonOptions>(json => json.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // Answers for this process only. It does not query the database.
        app.MapHealthChecks("/health");
        return app;
    }
}
