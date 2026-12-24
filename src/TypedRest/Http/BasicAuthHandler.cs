namespace TypedRest.Http;

/// <summary>
/// HTTP message delegating handler that adds HTTP Basic authentication to requests for a specific host.
/// </summary>
internal sealed class BasicAuthHandler : DelegatingHandler
{
    private readonly Func<(NetworkCredential? Credentials, Uri? Uri)> _getConfiguration;

    /// <summary>
    /// Creates a new HTTP Basic authentication handler.
    /// </summary>
    /// <param name="credentials">The credentials to send.</param>
    /// <param name="uri">The URI of the host to send the credentials to.</param>
    /// <param name="innerHandler">The inner HTTP message handler to delegate to.</param>
    public BasicAuthHandler(NetworkCredential credentials, Uri uri, HttpMessageHandler innerHandler)
        : base(innerHandler)
    {
        _getConfiguration = () => (credentials, uri);
    }

    /// <summary>
    /// Creates a new HTTP Basic authentication handler without an inner handler for use with <c>IHttpClientFactory</c>.
    /// </summary>
    /// <param name="getConfiguration">Returns the credentials to send and the URI of the host to send them to.</param>
    public BasicAuthHandler(Func<(NetworkCredential? Credentials, Uri? Uri)> getConfiguration)
    {
        _getConfiguration = getConfiguration;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        (var credentials, var uri) = _getConfiguration();
        if (credentials != null && request.Headers.Authorization == null && (uri == null || IsSameOrigin(uri, request.RequestUri!)))
            request.Headers.Authorization = GetHeader(credentials);

        return base.SendAsync(request, cancellationToken);
    }

    private static bool IsSameOrigin(Uri a, Uri b)
        => Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;

    /// <summary>
    /// Returns the <c>Authorization</c> header for HTTP Basic authentication.
    /// </summary>
    public static AuthenticationHeaderValue GetHeader(NetworkCredential credentials)
        => new("Basic", Convert.ToBase64String(Encoding.GetEncoding("iso-8859-1").GetBytes(credentials.UserName + ":" + credentials.Password)));
}
