using System.Diagnostics;
using System.Runtime.CompilerServices;
using Duende.IdentityModel;
using Duende.IdentityModel.Client;

namespace TypedRest.OAuth;

/// <summary>
/// HTTP message delegating handler that transparently performs OAuth 2.0 authentication with a client secret. Performs OpenID Connect discovery to find the token endpoint.
/// </summary>
public class OAuthHandler : DelegatingHandler
{
    private readonly OAuthOptions _oAuthOptions;
    private readonly Lazy<HttpClient> _httpClient;

    /// <summary>
    /// Creates a new OAuth handler.
    /// </summary>
    /// <param name="oAuthOptions">Options for OAuth 2.0 / OpenID Connect authentication.</param>
    /// <param name="innerHandler">An optional inner HTTP message handler to delegate to.</param>
    public OAuthHandler(OAuthOptions oAuthOptions, HttpMessageHandler? innerHandler = null)
    {
        if (oAuthOptions == null) throw new ArgumentNullException(nameof(oAuthOptions));
        if (oAuthOptions.Uri == null) throw new ArgumentException($"{nameof(OAuthOptions)}.{nameof(OAuthOptions.Uri)} must not be null.", nameof(oAuthOptions));
        if (string.IsNullOrEmpty(oAuthOptions.ClientId)) throw new ArgumentException($"{nameof(OAuthOptions)}.{nameof(OAuthOptions.ClientId)} must not be null or empty.", nameof(oAuthOptions));
        if (string.IsNullOrEmpty(oAuthOptions.ClientSecret)) throw new ArgumentException($"{nameof(OAuthOptions)}.{nameof(OAuthOptions.ClientSecret)} must not be null or empty.", nameof(oAuthOptions));
        _oAuthOptions = oAuthOptions;

        if (innerHandler != null) InnerHandler = innerHandler;
        _httpClient = new(() => new HttpClient(InnerHandler ?? new HttpClientHandler(), disposeHandler: false));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _httpClient.IsValueCreated) _httpClient.Value.Dispose();
        base.Dispose(disposing);
    }

    private AccessToken? _accessToken;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_accessToken == null || _accessToken.IsExpired)
            await RequestAccessTokenAsync(cancellationToken);

        var response = await SendAuthenticatedAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && IsInvalidToken(response) && CanReplay(request.Content))
        {
            // Retry with new access token
            await RequestAccessTokenAsync(cancellationToken);
            return await SendAuthenticatedAsync(request, cancellationToken);
        }
        else return response;
    }

    private static bool IsInvalidToken(HttpResponseMessage response)
    {
        var bearerChallenge = response.Headers.WwwAuthenticate.FirstOrDefault(x => x.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase));
        if (bearerChallenge?.Parameter == null) return true;
        return bearerChallenge.Parameter.IndexOf("error=\"invalid_token\"", StringComparison.OrdinalIgnoreCase) >= 0
            || bearerChallenge.Parameter.IndexOf("error=invalid_token", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Determines whether the content can be sent a second time. Streams (including ones wrapped in multipart content) have already been consumed by the first attempt.
    /// </summary>
    private static bool CanReplay(HttpContent? content)
        => content switch
        {
            StreamContent => false,
            MultipartContent multipart => multipart.All(CanReplay),
            _ => true
        };

    private async Task RequestAccessTokenAsync(CancellationToken cancellationToken)
    {
        var request = new ClientCredentialsTokenRequest
        {
            Address = await DiscoverTokenEndpointAsync(cancellationToken),
            ClientId = _oAuthOptions.ClientId,
            ClientSecret = _oAuthOptions.ClientSecret,
            Scope = _oAuthOptions.Scope
        };
        request.Parameters.AddOptional(OidcConstants.TokenRequest.Audience, _oAuthOptions.Audience);

        var response = await HandleAsync(() => _httpClient.Value.RequestClientCredentialsTokenAsync(request, cancellationToken)).ConfigureAwait(false);

        _accessToken = new(
            response.AccessToken ?? throw new AuthenticationException("Missing access token in response."),
            DateTime.UtcNow + TimeSpan.FromSeconds(response.ExpiresIn) - _oAuthOptions.TokenLifetimeBuffer);
    }

    private string? _tokenEndpoint;

    private async Task<string> DiscoverTokenEndpointAsync(CancellationToken cancellationToken)
    {
        if (_tokenEndpoint != null) return _tokenEndpoint;

        var request = new DiscoveryDocumentRequest
        {
            Address = _oAuthOptions.Uri.OriginalString,
            Policy = _oAuthOptions.Discovery
        };

        var response = await HandleAsync(() => _httpClient.Value.GetDiscoveryDocumentAsync(request, cancellationToken)).ConfigureAwait(false);
        return _tokenEndpoint = response.TokenEndpoint ?? throw new AuthenticationException("Missing token endpoint in service discovery document.");
    }

    private static readonly ActivitySource _activitySource = new("TypedRest.OAuth");

    private static async Task<TResponse> HandleAsync<TResponse>(Func<Task<TResponse>> request, [CallerMemberName] string caller = "unknown")
        where TResponse : ProtocolResponse
    {
        using var activity = _activitySource.StartActivity(nameof(OAuthHandler) + "." + TrimEnding(caller, "Async"))
                                           ?.AddTag("component", "TypedRest.OAuth")
                                            .AddTag("span.kind", "client");

        try
        {
            var response = await request().ConfigureAwait(false);
            // ReSharper disable once RedundantSuppressNullableWarningExpression
            activity?.AddTag("http.url", response.HttpResponse!.RequestMessage!.RequestUri!.ToString())
                     .AddTag("http.method", response.HttpResponse.RequestMessage.Method.Method)
                     .AddTag("http.status_code", (int)response.HttpResponse.StatusCode);

            if (response.Exception != null) throw response.Exception;
            if (response.IsError) throw new AuthenticationException(response.Error);
            return response;
        }
        catch (Exception ex)
        {
            activity?.AddTag("error", "true")
                     .AddTag("error.type", ex.GetType().Name)
                     .AddTag("error.message", ex.Message);
            throw;
        }
    }

    private static string TrimEnding(string value, string ending)
        => value.EndsWith(ending, StringComparison.Ordinal)
            ? value.Substring(0, value.Length - ending.Length)
            : value;

    private async Task<HttpResponseMessage> SendAuthenticatedAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new("Bearer", _accessToken!.Value);
        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
