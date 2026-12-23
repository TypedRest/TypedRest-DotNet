using System.Net;
using System.Text;

namespace TypedRest.Errors;

public class DefaultErrorHandlerTest
{
    [Theory]
    [InlineData("application/json", """{"message":"A","detail":"B","details":"C"}""", "A")]
    [InlineData("application/problem+json", """{"title":"Conflict","status":412,"detail":"B"}""", "B")]
    [InlineData("application/json", """{"details":"C"}""", "C")]
    [InlineData("application/problem+json", """{"title":"Conflict"}""", "http://localhost/endpoint responded with 412 Precondition Failed")]
    public async Task TestMessage(string mediaType, string body, string expected)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.PreconditionFailed)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://localhost/endpoint"),
            Content = new StringContent(body, Encoding.UTF8, mediaType)
        };

        var handler = new DefaultErrorHandler();
        (await handler.Awaiting(x => x.HandleAsync(response)).Should().ThrowAsync<InvalidOperationException>())
           .WithMessage(expected);
    }
}
