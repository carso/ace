using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Ace.Core.Tests;

/// <summary>
/// Minimal in-memory <see cref="ILogger"/> sink used by the NFR-06 / m-14 logging tests.
/// No extra packages: it captures the formatted message plus the structured state
/// key/value pairs of every entry, so a test can assert on the ACE operation label
/// (<c>Operation</c>) rather than on substring matches alone.
/// </summary>
/// <typeparam name="T">Category type of the logged component (matches the facade's ILogger&lt;AceEngineFacade&gt;).</typeparam>
public sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    /// <summary>Every captured entry, in emission order.</summary>
    public IReadOnlyList<Entry> Entries => _entries.ToArray();

    /// <summary>Structured values emitted under the <c>Operation</c> state key, in order.</summary>
    public IReadOnlyList<string> Operations =>
        _entries.ToArray()
            .Select(entry => entry.State.GetValueOrDefault(KnownKeys.Operation, string.Empty))
            .ToList();

    /// <summary>Formatted message of every captured entry, in order.</summary>
    public IReadOnlyList<string> Messages =>
        _entries.ToArray()
            .Select(entry => entry.Message)
            .ToList();

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            foreach (var pair in pairs)
            {
                values[pair.Key] = pair.Value?.ToString() ?? string.Empty;
            }
        }

        _entries.Enqueue(new Entry(logLevel, formatter(state, exception), values));
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public IDisposable BeginScope<TState>(TState state)
        where TState : notnull
        => NoopScope.Instance;

    /// <summary>State keys the ACE logging convention relies on (NFR-06).</summary>
    public static class KnownKeys
    {
        public const string Operation = "Operation";
        public const string Repository = "Repository";
        public const string DurationMs = "DurationMs";
    }

    /// <summary>One captured log entry: level, rendered message and structured state values.</summary>
    public sealed record Entry(LogLevel Level, string Message, IReadOnlyDictionary<string, string> State);

    private sealed class NoopScope : IDisposable
    {
        public static readonly NoopScope Instance = new();

        public void Dispose()
        {
            // Scopes carry no state in these tests.
        }
    }
}
