using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using SynthCrate.API.Middleware;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// Everything a host logs, at the API's own levels (appsettings.json <c>Serilog:MinimumLevel</c> overrides), with the
/// request log on: what production would write. D51 uses it to prove no line carries an email, a token, a nonce or a
/// provider account id (the shape of D32's preview-link log test).
/// </summary>
public sealed class LogCapture : IDisposable
{
    private sealed class Sink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    private readonly Sink _sink = new();
    private readonly Logger _logger;

    public LogCapture()
    {
        LoggerConfiguration config = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(_sink);
        IConfiguration appSettings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(FindRepoRoot(), "SynthCrate.API", "appsettings.json"))
            .Build();
        foreach (IConfigurationSection over in appSettings.GetSection("Serilog:MinimumLevel:Override").GetChildren())
            config = config.MinimumLevel.Override(over.Key, Enum.Parse<LogEventLevel>(over.Value!));
        _logger = config.CreateLogger();
    }

    public void AddTo(IServiceCollection services) => services.AddSerilog(_logger);

    /// <summary>
    /// The API's request log (Program.cs), written to this capture. The middleware writes to Serilog's static logger
    /// unless it is given one, and a test host has no static logger: without this the request lines would be lost.
    /// </summary>
    public void UseRequestLog(IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(o =>
        {
            o.Logger = _logger;
            o.EnrichDiagnosticContext = RequestLoggingEnrichment.Enrich;
        });

    /// <summary>Each event as its rendered message, its properties and its exception, in one line.</summary>
    public IReadOnlyList<string> Lines => _sink.Events
        .Select(e => e.RenderMessage() + " " + string.Join(' ', e.Properties.Select(p => $"{p.Key}={p.Value}")) + " " + e.Exception)
        .ToList();

    public void Dispose() => _logger.Dispose();

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "SynthCrate.API")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }
}
