namespace TypedRest.Http;

/// <summary>
/// Per-call settings applied by <see cref="RequestContextHandler"/>.
/// </summary>
/// <remarks>
/// Use <see cref="Begin"/> to make a context ambient for the current asynchronous control flow, so it applies to every request sent until the returned scope is disposed.
/// </remarks>
/// <example>
/// <code>
/// using (RequestContext.Begin(new() { Headers = { ["X-Request-Id"] = requestId } }))
/// {
///     await client.Contacts["1"].ReadAsync();
/// }
/// </code>
/// </example>
public class RequestContext
{
    /// <summary>
    /// HTTP request headers to set on every request. Replaces pre-existing headers with the same name.
    /// </summary>
    /// <remarks>Only request headers are supported, not content headers such as <c>Content-Type</c>.</remarks>
    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static readonly AsyncLocal<RequestContext?> _current = new();

    /// <summary>
    /// The context for the current asynchronous control flow. <c>null</c> if there is none.
    /// </summary>
    public static RequestContext? Current => _current.Value;

    /// <summary>
    /// Makes <paramref name="context"/> the <see cref="Current"/> context until the returned scope is disposed.
    /// </summary>
    /// <param name="context">The context to apply to requests.</param>
    /// <returns>A scope that restores the previous context when disposed.</returns>
    /// <remarks>Scopes may be nested. The innermost context replaces outer ones completely; they are not merged.</remarks>
    public static IDisposable Begin(RequestContext context)
    {
        var previous = _current.Value;
        _current.Value = context ?? throw new ArgumentNullException(nameof(context));
        return new Scope(previous);
    }

    private sealed class Scope(RequestContext? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _current.Value = previous;
        }
    }
}
