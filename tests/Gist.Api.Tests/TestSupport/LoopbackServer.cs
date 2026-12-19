using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Gist.Api.Tests.TestSupport;

internal sealed record LoopbackRequest(
    string Method,
    string Target,
    string RequestLine,
    IReadOnlyDictionary<string, string> Headers,
    byte[] Body);

internal sealed class LoopbackServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Func<LoopbackRequest, int, CancellationToken, Task<byte[]?>> _handler;
    private readonly List<LoopbackRequest> _requests = [];
    private readonly object _gate = new();
    private readonly Task _acceptLoop;
    private int _connectionCount;
    private readonly bool _keepAlive;

    internal LoopbackServer(Func<LoopbackRequest, int, CancellationToken, Task<byte[]?>> handler, bool keepAlive = false)
    {
        _handler = handler;
        _keepAlive = keepAlive;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    internal int Port { get; }

    internal int ConnectionCount => Volatile.Read(ref _connectionCount);

    internal IReadOnlyList<LoopbackRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    internal string BaseUrl => $"http://127.0.0.1:{Port}";

    internal static byte[] Response(
        int status,
        string reason = "OK",
        string body = "",
        params (string Name, string Value)[] headers)
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        var builder = new StringBuilder();
        builder.Append($"HTTP/1.1 {status} {reason}\r\n");
        builder.Append($"Content-Length: {bodyBytes.Length}\r\n");
        if (!headers.Any(header => header.Name.Equals("Connection", StringComparison.OrdinalIgnoreCase)))
        {
            builder.Append("Connection: close\r\n");
        }
        foreach ((string name, string value) in headers)
        {
            builder.Append($"{name}: {value}\r\n");
        }

        builder.Append("\r\n");
        byte[] headerBytes = Encoding.ASCII.GetBytes(builder.ToString());
        byte[] response = new byte[headerBytes.Length + bodyBytes.Length];
        Buffer.BlockCopy(headerBytes, 0, response, 0, headerBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, response, headerBytes.Length, bodyBytes.Length);
        return response;
    }

    public async ValueTask DisposeAsync()
    {
        _cancellation.Cancel();
        _listener.Stop();
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (Exception)
        {
        }

        _cancellation.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cancellation.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cancellation.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                break;
            }

            int number = Interlocked.Increment(ref _connectionCount);
            _ = Task.Run(() => HandleConnectionAsync(client, number));
        }
    }

    private async Task HandleConnectionAsync(TcpClient client, int number)
    {
        try
        {
            using (client)
            {
                NetworkStream stream = client.GetStream();
                do
                {
                    LoopbackRequest request = await ReadRequestAsync(stream, _cancellation.Token).ConfigureAwait(false);
                    lock (_gate)
                    {
                        _requests.Add(request);
                    }

                    byte[]? response = await _handler(request, number, _cancellation.Token).ConfigureAwait(false);
                    if (response is null)
                    {
                        return;
                    }

                    await stream.WriteAsync(response, _cancellation.Token).ConfigureAwait(false);
                    await stream.FlushAsync(_cancellation.Token).ConfigureAwait(false);
                }
                while (_keepAlive);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private static async Task<LoopbackRequest> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        using var collected = new MemoryStream();
        int headerEnd = -1;
        while (headerEnd < 0)
        {
            int read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                throw new IOException("connection closed before request headers");
            }

            collected.Write(buffer, 0, read);
            byte[] current = collected.GetBuffer();
            headerEnd = FindHeaderEnd(current, (int)collected.Length);
        }

        byte[] data = collected.ToArray();
        string headerText = Encoding.ASCII.GetString(data, 0, headerEnd);
        string[] lines = headerText.Split("\r\n", StringSplitOptions.None);
        string[] requestParts = lines[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        string method = requestParts.Length > 0 ? requestParts[0] : string.Empty;
        string target = requestParts.Length > 1 ? requestParts[1] : string.Empty;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int separator = lines[i].IndexOf(':', StringComparison.Ordinal);
            if (separator > 0)
            {
                headers[lines[i][..separator].Trim().ToLowerInvariant()] = lines[i][(separator + 1)..].Trim();
            }
        }

        int contentLength = headers.TryGetValue("content-length", out string? rawLength)
            && int.TryParse(rawLength, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : 0;
        byte[] body = new byte[contentLength];
        int bodyOffset = headerEnd + 4;
        int alreadyRead = Math.Min(contentLength, data.Length - bodyOffset);
        if (alreadyRead > 0)
        {
            Buffer.BlockCopy(data, bodyOffset, body, 0, alreadyRead);
        }

        int totalBody = alreadyRead;
        while (totalBody < contentLength)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, contentLength - totalBody)), cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            Buffer.BlockCopy(buffer, 0, body, totalBody, read);
            totalBody += read;
        }

        return new LoopbackRequest(method, target, lines[0], headers, body);
    }

    private static int FindHeaderEnd(byte[] bytes, int length)
    {
        for (int i = 0; i + 3 < length; i++)
        {
            if (bytes[i] == (byte)'\r'
                && bytes[i + 1] == (byte)'\n'
                && bytes[i + 2] == (byte)'\r'
                && bytes[i + 3] == (byte)'\n')
            {
                return i;
            }
        }

        return -1;
    }
}
