using TypedRest.Endpoints.Rpc;

namespace TypedRest.Endpoints;

public class EntryEndpointTest
{
    [Fact]
    public void TestUriFromHttpClient()
    {
        var endpoint = new EntryEndpoint(new HttpClient {BaseAddress = new Uri("http://localhost")});
        endpoint.Uri.Should().Be(new Uri("http://localhost/"));
    }

    private const string AuthorizationHeader = "Basic dXNlcjpwYXNzd29yZA==";

    [Fact]
    public async Task TestBasicAuth()
    {
        using var server = new LocalServer();
        var endpoint = new EntryEndpoint(server.Uri, new NetworkCredential("user", "password"));

        await endpoint.ReadMetaAsync(TestContext.Current.CancellationToken);

        server.Requests.Should().ContainSingle().Which.Authorization.Should().Be(AuthorizationHeader);
    }

    [Fact]
    public async Task TestBasicAuthInUri()
    {
        using var server = new LocalServer();
        var endpoint = new EntryEndpoint(new UriBuilder(server.Uri) {UserName = "user", Password = "password"}.Uri);
        endpoint.Uri.Should().Be(server.Uri);

        await endpoint.ReadMetaAsync(TestContext.Current.CancellationToken);

        server.Requests.Should().ContainSingle().Which.Authorization.Should().Be(AuthorizationHeader);
    }

    [Fact]
    public async Task TestBasicAuthOtherHost()
    {
        using var server = new LocalServer();
        using var otherServer = new LocalServer();

        var endpoint = new EntryEndpoint(server.Uri, new NetworkCredential("user", "password"));
        await new ActionEndpoint(endpoint, otherServer.Uri).InvokeAsync(TestContext.Current.CancellationToken);

        var httpClient = new HttpClient();
        httpClient.AddBasicAuth(new NetworkCredential("user", "password"));
        endpoint = new EntryEndpoint(httpClient, server.Uri);
        await new ActionEndpoint(endpoint, otherServer.Uri).InvokeAsync(TestContext.Current.CancellationToken);

        otherServer.Requests.Select(x => x.Authorization).Should().Equal(null, AuthorizationHeader);
    }
}