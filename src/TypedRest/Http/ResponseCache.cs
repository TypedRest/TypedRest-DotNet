namespace TypedRest.Http;

/// <summary>
/// Captures the content of an <see cref="HttpResponseMessage"/> for caching.
/// </summary>
public sealed class ResponseCache
{
    private readonly byte[]? _content;
    private readonly MediaTypeHeaderValue? _contentType;
    private readonly EntityTagHeaderValue? _eTag;
    private readonly DateTimeOffset? _lastModified;

    /// <summary>
    /// Creates a <see cref="ResponseCache"/> from a <paramref name="response"/> if it is eligible for caching.
    /// </summary>
    /// <returns>The <see cref="ResponseCache"/>; <c>null</c> if the response is not eligible for caching.</returns>
    public static ResponseCache? From(HttpResponseMessage response)
        => response is {IsSuccessStatusCode: true, StatusCode: not HttpStatusCode.NoContent}
            ? new(response)
            : null;

    private static bool IsNoStore(HttpResponseMessage response)
        => response.Headers.CacheControl is {NoStore: true};

    /// <summary>
    /// Creates a <see cref="ResponseCache"/> from the <paramref name="response"/> to a PUT request if the server sent an <see cref="HttpResponseHeaders.ETag"/>.
    /// </summary>
    /// <param name="response">The response to the PUT request.</param>
    /// <param name="uri">The URI the PUT request was sent to.</param>
    /// <param name="requestContent">The body of the PUT request.</param>
    /// <param name="requestContentType">The media type of <paramref name="requestContent"/>.</param>
    /// <returns>The <see cref="ResponseCache"/>; <c>null</c> if the response is not eligible for caching.</returns>
    public static ResponseCache? FromPut(HttpResponseMessage response, Uri uri, byte[] requestContent, MediaTypeHeaderValue? requestContentType)
    {
        if (response is not {IsSuccessStatusCode: true, Headers.ETag: {} eTag}) return null;
        if (IsNoStore(response)) return new(content: null, contentType: null, eTag, response.Content?.Headers.LastModified);

        var responseContent = response is {StatusCode: not HttpStatusCode.NoContent, Content: {} content} ? ReadContent(content) : [];
        return responseContent.Length == 0
            ? new(requestContent, requestContentType, eTag, response.Content?.Headers.LastModified)
            : new(IsContentOf(uri, response, uri) ? responseContent : null, response.Content!.Headers.ContentType, eTag, response.Content.Headers.LastModified);
    }

    /// <summary>
    /// Creates a <see cref="ResponseCache"/> for a new entity from the <paramref name="response"/> to the POST request that created it.
    /// </summary>
    /// <param name="response">The response to the POST request.</param>
    /// <param name="requestUri">The URI the POST request was sent to.</param>
    /// <param name="entityUri">The URI of the new entity.</param>
    /// <returns>The <see cref="ResponseCache"/>; <c>null</c> if the response is not eligible for caching.</returns>
    public static ResponseCache? FromCreate(HttpResponseMessage response, Uri requestUri, Uri entityUri)
    {
        if (IsContentOf(entityUri, response, requestUri)) return From(response);

        // The headers still describe the new entity
        return response.StatusCode == HttpStatusCode.Created
            ? new(content: null, contentType: null, response.Headers.ETag, response.Content?.Headers.LastModified)
            : null;
    }

    /// <summary>
    /// Determines whether the body of a response is the current content of the resource at a specific URI.
    /// </summary>
    private static bool IsContentOf(Uri uri, HttpResponseMessage response, Uri requestUri)
        => response.Content?.Headers.ContentLocation is {} location
        && new Uri(requestUri, location) == uri;

    private ResponseCache(HttpResponseMessage response)
        : this(
            IsNoStore(response) ? null : ReadContent(response.Content ?? throw new ArgumentException("Missing content.", nameof(response))),
            response.Content?.Headers.ContentType,
            response.Headers.ETag,
            response.Content?.Headers.LastModified)
    {}

    private ResponseCache(byte[]? content, MediaTypeHeaderValue? contentType, EntityTagHeaderValue? eTag, DateTimeOffset? lastModified)
    {
        _content = content;
        _contentType = contentType;
        _eTag = eTag;
        _lastModified = lastModified;
    }

    private static byte[] ReadContent(HttpContent content)
    {
        var result = content.ReadAsByteArrayAsync().Result;

        // Rewind stream if possible
        var stream = content.ReadAsStreamAsync().Result;
        if (stream.CanSeek) stream.Position = 0;

        return result;
    }

    /// <summary>
    /// Indicates whether the content was cached.
    /// </summary>
    public bool HasContent => _content != null;

    /// <summary>
    /// Returns a new <see cref="HttpContent"/> backed by the cached bytes.
    /// </summary>
    /// <remarks>Each call produces an independent copy so the body can be consumed multiple times.</remarks>
    /// <exception cref="InvalidOperationException"><see cref="HasContent"/> is <c>false</c>.</exception>
    public HttpContent GetContent()
    {
        // Build new response for each request to avoid shared Stream.Position
        return new ByteArrayContent(_content ?? throw new InvalidOperationException("The content was not cached.")) {Headers = {ContentType = _contentType}};
    }

    /// <summary>
    /// Sets request headers asserting that the resource <em>has</em> been modified since it was cached.
    /// </summary>
    /// <remarks>Suitable for GET/HEAD requests that should bypass the cache.</remarks>
    public void SetIfModifiedHeaders(HttpRequestHeaders headers)
    {
        if (!HasContent) return;
        if (_eTag != null) headers.IfNoneMatch.Add(_eTag);
        else if (_lastModified != null) headers.IfModifiedSince = _lastModified;
    }

    /// <summary>
    /// Sets request headers asserting that the resource has <em>not</em> been modified since it was cached.
    /// </summary>
    /// <remarks>Suitable for PUT/DELETE requests to prevent lost updates.</remarks>
    public void SetIfUnmodifiedHeaders(HttpRequestHeaders headers)
    {
        if (_eTag is {IsWeak: false}) headers.IfMatch.Add(_eTag);
        else if (_lastModified != null) headers.IfUnmodifiedSince = _lastModified;
    }
}
