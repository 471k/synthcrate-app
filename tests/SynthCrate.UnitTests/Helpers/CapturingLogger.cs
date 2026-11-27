using Microsoft.Extensions.Logging;

namespace SynthCrate.UnitTests.Helpers;

/// <summary>Captures formatted log messages without NSubstitute's generic-method matching pitfalls on ILogger.Log&lt;TState&gt;.
/// Moved here from the deleted ConsentForms tests in the extraction (2026-11-25).</summary>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
