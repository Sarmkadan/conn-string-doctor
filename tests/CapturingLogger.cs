#nullable enable

using Microsoft.Extensions.Logging;

namespace ConnStringDoctor.Tests;

/// <summary>
/// Test logger that records every log event it receives.
/// </summary>
internal sealed class CapturingLogger : ILogger
{
    private readonly object _gate = new();
    private readonly List<LogEvent> _events = new();

    /// <summary>
    /// Gets a snapshot of the captured log events.
    /// </summary>
    public IReadOnlyList<LogEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var entry = new LogEvent(logLevel, eventId, formatter(state, exception), exception);
        lock (_gate)
        {
            _events.Add(entry);
        }
    }

    /// <summary>
    /// A single captured log event.
    /// </summary>
    /// <param name="Level">Severity of the event.</param>
    /// <param name="EventId">Event identifier.</param>
    /// <param name="Message">Formatted message.</param>
    /// <param name="Exception">Associated exception, if any.</param>
    public sealed record LogEvent(LogLevel Level, EventId EventId, string Message, Exception? Exception);
}
