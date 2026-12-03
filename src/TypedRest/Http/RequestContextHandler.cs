namespace TypedRest.Http;

/// <summary>
/// HTTP message delegating handler that applies the ambient <see cref="RequestContext"/> to each request.
/// </summary>
public class RequestContextHandler : DelegatingHandler
{
    /// <summary>
    /// Creates a new request context handler without an inner handler, e.g., for use with <c>IHttpClientFactory</c>.
    /// </summary>
    public RequestContextHandler() {}

    /// <summary>
    /// Creates a new request context handler.
    /// </summary>
    /// <param name="innerHandler">The inner HTTP message handler to delegate to, e.g., <see cref="HttpClientHandler"/>.</param>
    public RequestContextHandler(HttpMessageHandler innerHandler)
        : base(innerHandler) {}

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (RequestContext.Current is {} context)
        {
            foreach (var header in context.Headers)
            {
                request.Headers.Remove(header.Key);
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return base.SendAsync(request, cancellationToken);
    }
}
