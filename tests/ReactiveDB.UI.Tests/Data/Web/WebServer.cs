// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Small server on this computer with parts, versions, uploads that never replace a file, and a bucket.</summary>
internal sealed class WebServer : IAsyncDisposable
{
    /// <summary>Path of the bucket.</summary>
    internal const string BucketPath = "/bucket";

    /// <summary>Start of paths that need the signature.</summary>
    internal const string PrivatePath = "/private/";

    /// <summary>Query that gives access to private files.</summary>
    internal const string Signature = "X-Amz-Signature=top-secret-value";

    /// <summary>Line ending of the protocol.</summary>
    private const string Line = "\r\n";

    /// <summary>Status of a complete answer.</summary>
    private const string Found = "200 OK";

    /// <summary>Status of a condition that is not met.</summary>
    private const string Failed = "412 Precondition Failed";

    /// <summary>Listens for connections.</summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Ends the server.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Accepts connections until the server ends.</summary>
    private readonly Task _running;

    /// <summary>Number that makes every version different.</summary>
    private int _version;

    /// <summary>Initializes a new instance of the <see cref="WebServer"/> class and starts it.</summary>
    internal WebServer()
    {
        _listener.Start();
        _running = AcceptAsync();
    }

    /// <summary>Gets the address without a slash at its end.</summary>
    internal string Address => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Gets the files by their path as it is sent. Files below the bucket are found by their decoded key.</summary>
    internal ConcurrentDictionary<string, WebFile> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the received requests.</summary>
    internal ConcurrentQueue<WebRequest> Requests { get; } = new();

    /// <summary>Gets or sets an action before each answer. It can wait, change files or throw an <see cref="IOException"/> to end the connection.</summary>
    internal Func<WebRequest, Task>? Before { get; set; }

    /// <summary>Gets or sets an action after an upload is stored and before it is confirmed.</summary>
    internal Func<WebRequest, Task>? Stored { get; set; }

    /// <summary>Gets or sets a value indicating whether parts of files are sent.</summary>
    internal bool SendsParts { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the server allows reading. Uploads still work.</summary>
    internal bool CanRead { get; set; } = true;

    /// <summary>Gets or sets the number of names in a page of the bucket.</summary>
    internal int PageSize { get; set; } = 1000;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();

        // The listener must exist until the last wait for a connection has ended.
        await _running;
        _listener.Dispose();
        _closing.Dispose();
    }

    /// <summary>Stores a file with a new version.</summary>
    /// <param name="path">Path, starting with a slash.</param>
    /// <param name="content">Bytes.</param>
    /// <returns>The complete address.</returns>
    internal string Add(string path, byte[] content)
    {
        Files[path] = new(content, $"\"v{Interlocked.Increment(ref _version).ToString(CultureInfo.InvariantCulture)}\"");
        return Address + path;
    }

    /// <summary>Stores a text file with a new version.</summary>
    /// <param name="path">Path, starting with a slash.</param>
    /// <param name="content">Text.</param>
    /// <returns>The complete address.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Add(string path, string content) => Add(path, Encoding.UTF8.GetBytes(content));

    /// <summary>Reads the lines before the content.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="cancellationToken">Ends connections that the client keeps for later.</param>
    /// <returns>The request, or null when the client has closed the connection.</returns>
    private static async Task<WebRequest?> ReadAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var head = new StringBuilder();
        var buffer = new byte[1];
        while (!head.ToString().EndsWith(Line + Line, StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(buffer, cancellationToken) == 0)
            {
                return null;
            }

            _ = head.Append((char)buffer[0]);
        }

        var lines = head.ToString().Split(Line, StringSplitOptions.RemoveEmptyEntries);
        var first = lines[0].Split(' ');
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.AsSpan(1))
        {
            var colon = line.IndexOf(':');
            headers[line[..colon]] = line[(colon + 1)..].Trim();
        }

        return new(first[0], first[1], headers);
    }

    /// <summary>Sends an answer.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="status">Status and its text.</param>
    /// <param name="content">Bytes.</param>
    /// <param name="headers">Other headers.</param>
    /// <returns>Completion of the answer.</returns>
    private static async Task SendAsync(NetworkStream stream, string status, ReadOnlyMemory<byte> content, params string[] headers)
    {
        string[] lines = [$"HTTP/1.1 {status}", $"Content-Length: {content.Length}", "Connection: close", .. headers, Line];
        await stream.WriteAsync(Encoding.Latin1.GetBytes(string.Join(Line, lines)));
        await stream.WriteAsync(content);
    }

    /// <summary>Accepts connections.</summary>
    /// <returns>Completion after every connection has ended.</returns>
    private async Task AcceptAsync()
    {
        var connections = new List<Task>();
        try
        {
            while (true)
            {
                connections.Add(ServeAsync(await _listener.AcceptTcpClientAsync(_closing.Token)));
            }
        }
        catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            await Task.WhenAll(connections);
        }
    }

    /// <summary>Answers one request.</summary>
    /// <param name="client">Connection.</param>
    /// <returns>Completion of the answer.</returns>
    private async Task ServeAsync(TcpClient client)
    {
        await Task.Yield();
        using (client)
        {
            var stream = client.GetStream();
            try
            {
                if (await ReadAsync(stream, _closing.Token) is not { } request)
                {
                    return;
                }

                Requests.Enqueue(request);
                await (Before?.Invoke(request).WaitAsync(_closing.Token) ?? Task.CompletedTask);
                await (request.Method == "PUT" ? StoreAsync(stream, request) : AnswerAsync(stream, request));
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
                // The client has gone, or the test ends the connection.
            }
        }
    }

    /// <summary>Stores an upload unless there is a file.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="request">Request.</param>
    /// <returns>Completion of the answer.</returns>
    private async Task StoreAsync(NetworkStream stream, WebRequest request)
    {
        var content = new byte[request.Length];
        await stream.ReadExactlyAsync(content, _closing.Token);
        if (request.Headers["If-None-Match"] != "*" || Files.ContainsKey(request.Path))
        {
            await SendAsync(stream, Failed, default);
            return;
        }

        _ = Add(request.Path, content);
        await (Stored?.Invoke(request).WaitAsync(_closing.Token) ?? Task.CompletedTask);
        await SendAsync(stream, "201 Created", default, $"ETag: {Files[request.Path].Version}");
    }

    /// <summary>Sends a file, a part of it, or a page of the bucket.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="request">Request.</param>
    /// <returns>Completion of the answer.</returns>
    private Task AnswerAsync(NetworkStream stream, WebRequest request)
    {
        if (!CanRead || (request.Path.StartsWith(PrivatePath, StringComparison.Ordinal) && !request.Query.Contains(Signature, StringComparison.Ordinal)))
        {
            return SendAsync(stream, "403 Forbidden", default);
        }

        if (request.Path == BucketPath && request.Value("list-type") is not null)
        {
            return SendAsync(stream, Found, Encoding.UTF8.GetBytes(BucketPage.Write(this, request)), "Content-Type: application/xml");
        }

        var path = request.Path.StartsWith($"{BucketPath}/", StringComparison.Ordinal) ? Uri.UnescapeDataString(request.Path) : request.Path;
        return Files.TryGetValue(path, out var file) ? SendAsync(stream, request, file) : SendAsync(stream, "404 Not Found", default);
    }

    /// <summary>Sends a file or a part of it, unless the client wants another version.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="request">Request.</param>
    /// <param name="file">File.</param>
    /// <returns>Completion of the answer.</returns>
    private Task SendAsync(NetworkStream stream, WebRequest request, WebFile file)
    {
        if (request.Headers.TryGetValue("If-Match", out var wanted) && wanted != file.Version)
        {
            return SendAsync(stream, Failed, default);
        }

        var (length, tag) = (file.Content.Length, $"ETag: {file.Version}");
        if (!SendsParts || request.Part(length) is not var (start, end))
        {
            return SendAsync(stream, Found, file.Content, tag);
        }

        return start >= length
            ? SendAsync(stream, "416 Range Not Satisfiable", default, tag, $"Content-Range: bytes */{length}")
            : SendAsync(stream, "206 Partial Content", file.Content.AsMemory(start, end - start), tag, $"Content-Range: bytes {start}-{end - 1}/{length}");
    }
}
