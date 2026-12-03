using Microsoft.Extensions.DependencyInjection;
using TypedRest.Endpoints;
using TypedRest.Endpoints.Generic;

namespace TypedRest.Http;

public class RequestContextHandlerTest : IDisposable
{
    private const string JsonMime = "application/json";

    private readonly MockHttpMessageHandler _mock = new();
    private readonly EntryEndpoint _client;
    private readonly ElementEndpoint<MockEntity> _element;

    public RequestContextHandlerTest()
    {
        _client = new(new HttpClient(new RequestContextHandler(_mock)), new Uri("http://localhost/"));
        _element = new(_client, "endpoint");
    }

    public void Dispose() => _mock.VerifyNoOutstandingExpectation();

    [Fact]
    public async Task TestHeaders()
    {
        _mock.Expect(HttpMethod.Get, "http://localhost/endpoint")
             .WithHeaders("X-Request-Id", "123")
             .Respond(JsonMime, """{"id":5,"name":"test"}""");

        using (RequestContext.Begin(new() {Headers = {["X-Request-Id"] = "123"}}))
            await _element.ReadAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestHeadersReplaceDefaults()
    {
        _client.HttpClient.DefaultRequestHeaders.Add("X-Tenant", "default");
        _mock.Expect(HttpMethod.Get, "http://localhost/endpoint")
             .With(request => request.Headers.GetValues("X-Tenant").SequenceEqual(["custom"]))
             .Respond(JsonMime, """{"id":5,"name":"test"}""");

        using (RequestContext.Begin(new() {Headers = {["X-Tenant"] = "custom"}}))
            await _element.ReadAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestNoHeadersAfterScope()
    {
        using (RequestContext.Begin(new() {Headers = {["X-Request-Id"] = "123"}})) {}

        _mock.Expect(HttpMethod.Get, "http://localhost/endpoint")
             .With(request => !request.Headers.Contains("X-Request-Id"))
             .Respond(JsonMime, """{"id":5,"name":"test"}""");
        await _element.ReadAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestNestedScopesReplaceOuter()
    {
        _mock.Expect(HttpMethod.Get, "http://localhost/endpoint")
             .With(request => request.Headers.Contains("X-Inner") && !request.Headers.Contains("X-Outer"))
             .Respond(JsonMime, """{"id":5,"name":"test"}""");
        _mock.Expect(HttpMethod.Get, "http://localhost/endpoint")
             .With(request => request.Headers.Contains("X-Outer") && !request.Headers.Contains("X-Inner"))
             .Respond(JsonMime, """{"id":5,"name":"test"}""");

        using (RequestContext.Begin(new() {Headers = {["X-Outer"] = "1"}}))
        {
            using (RequestContext.Begin(new() {Headers = {["X-Inner"] = "2"}}))
                await _element.ReadAsync(TestContext.Current.CancellationToken);
            await _element.ReadAsync(TestContext.Current.CancellationToken);
        }
    }


    [Fact]
    public async Task TestDependencyInjection()
    {
        var services = new ServiceCollection();
        services.AddTypedRest(new Uri("http://localhost/"))
                .AddRequestContext()
                .ConfigurePrimaryHttpMessageHandler(() => _mock);
        var client = services.BuildServiceProvider().GetRequiredService<EntryEndpoint>();

        _mock.Expect(HttpMethod.Get, "http://localhost/")
             .WithHeaders("X-Request-Id", "123")
             .Respond(JsonMime, "{}");

        using (RequestContext.Begin(new() {Headers = {["X-Request-Id"] = "123"}}))
            await client.ReadMetaAsync(TestContext.Current.CancellationToken);
    }
}
