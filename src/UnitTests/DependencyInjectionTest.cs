using Microsoft.Extensions.DependencyInjection;
using TypedRest.Endpoints;
using TypedRest.Endpoints.Rpc;

namespace TypedRest;

public class DependencyInjectionTest
{
    [Fact]
    public void TestGetRequiredService()
    {
        var services = new ServiceCollection();
        services.AddTypedRest(new Uri("http://example.com/"));
        var provider = services.BuildServiceProvider();

        provider.GetRequiredService<EntryEndpoint>()
                .Uri.Should().Be(new Uri("http://example.com/"));
    }

    [Fact]
    public async Task TestAddBasicAuth()
    {
        using var server = new LocalServer();
        using var otherServer = new LocalServer();

        var services = new ServiceCollection();
        services.AddTypedRest(server.Uri)
                .AddBasicAuth(credentials =>
                 {
                     credentials.UserName = "user";
                     credentials.Password = "password";
                 });
        var endpoint = services.BuildServiceProvider().GetRequiredService<EntryEndpoint>();

        await endpoint.ReadMetaAsync(TestContext.Current.CancellationToken);
        await new ActionEndpoint(endpoint, otherServer.Uri).InvokeAsync(TestContext.Current.CancellationToken);

        server.Requests.Should().ContainSingle().Which.Authorization.Should().Be("Basic dXNlcjpwYXNzd29yZA==");
        otherServer.Requests.Should().ContainSingle().Which.Authorization.Should().BeNull();
    }
}