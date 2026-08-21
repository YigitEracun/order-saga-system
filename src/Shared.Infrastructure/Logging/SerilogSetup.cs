using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;

namespace Shared.Infrastructure.Logging;

/// <summary>
/// One Serilog setup for all four services: structured console output plus an
/// optional Seq sink. Every service logs the same way, so the demo logs line up.
/// </summary>
public static class SerilogSetup
{
    public static IHostBuilder UseSharedSerilog(this IHostBuilder host, string serviceName)
    {
        return host.UseSerilog((context, configuration) =>
        {
            configuration
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("MassTransit", LogEventLevel.Information)
                // Tags every line with the service that wrote it.
                .Enrich.WithProperty("Service", serviceName)
                // Lets middleware/consumers push CorrelationId onto the log context.
                .Enrich.FromLogContext()
                .WriteTo.Console(outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] [{Service}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}");

            // Seq is optional - if the container is not running, just skip it.
            var seqUrl = context.Configuration["Seq:ServerUrl"];
            if (!string.IsNullOrWhiteSpace(seqUrl))
            {
                configuration.WriteTo.Seq(seqUrl);
            }
        });
    }
}
