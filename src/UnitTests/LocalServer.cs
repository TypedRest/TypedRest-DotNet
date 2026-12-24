using System.Net.Sockets;

namespace TypedRest;

/// <summary>
/// A real HTTP server for testing behavior that depends on the HTTP client.
/// </summary>
public sealed class LocalServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly List<(string Method, string Path, string? Authorization, string Body)> _requests = [];

    /// <summary>
    /// Starts a new server.
    /// </summary>
    /// <param name="respond">Sets the response for a request. Responds with <c>200 OK</c> if unset.</param>
    public LocalServer(Action<HttpListenerRequest, HttpListenerResponse>? respond = null)
    {
        var portFinder = new TcpListener(IPAddress.Loopback, 0);
        portFinder.Start();
        Uri = new($"http://localhost:{((IPEndPoint)portFinder.LocalEndpoint).Port}/");
        portFinder.Stop();

        _listener.Prefixes.Add(Uri.ToString());
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception) when (!_listener.IsListening) { return; }

                using var reader = new StreamReader(context.Request.InputStream);
                string body = await reader.ReadToEndAsync();
                lock (_requests) _requests.Add((context.Request.HttpMethod, context.Request.Url!.AbsolutePath, context.Request.Headers["Authorization"], body));
                respond?.Invoke(context.Request, context.Response);
                context.Response.Close();
            }
        });
    }

    public Uri Uri { get; }

    public IReadOnlyList<(string Method, string Path, string? Authorization, string Body)> Requests
    {
        get
        {
            lock (_requests) return [.._requests];
        }
    }

    public void Dispose() => _listener.Close();
}
