// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Ends TLS and forwards ordinary requests and WebSockets to a host without TLS.</summary>
internal sealed class TlsReverseProxy : IAsyncDisposable
{
    /// <summary>Largest part of a WebSocket message that is forwarded at once.</summary>
    private const int BufferSize = 16 * 1024;

    /// <summary>Listening server.</summary>
    private readonly WebApplication _server;

    /// <summary>Certificate of the server.</summary>
    private readonly X509Certificate2 _certificate;

    /// <summary>Connections to the host.</summary>
    private readonly HttpMessageInvoker _host = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });

    /// <summary>Open WebSockets.</summary>
    private readonly ConcurrentDictionary<HttpContext, bool> _sockets = new();

    /// <summary>Address of the host.</summary>
    private readonly Uri _target;

    /// <summary>Upgrades that still get a temporary failure.</summary>
    private int _unavailable;

    /// <summary>Upgrades that got a temporary failure.</summary>
    private int _refused;

    /// <summary>Initializes a new instance of the <see cref="TlsReverseProxy"/> class.</summary>
    /// <param name="target">Address of the host.</param>
    private TlsReverseProxy(Uri target)
    {
        _target = target;
        _certificate = TestCertificate.Create();
        var builder = WebApplication.CreateSlimBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(_certificate)));
        _server = builder.Build();
        _ = _server.UseWebSockets();
        _ = _server.Use((HttpContext context, RequestDelegate _) => ForwardAsync(context));
    }

    /// <summary>Gets the port with TLS.</summary>
    internal int Port => AddressOf(_server).Port;

    /// <summary>Gets the number of upgrades that got a temporary failure.</summary>
    internal int Refused => Volatile.Read(ref _refused);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _ = CutSockets();
        await _server.DisposeAsync();
        _host.Dispose();
        _certificate.Dispose();
    }

    /// <summary>Starts a proxy.</summary>
    /// <param name="target">Address of the host.</param>
    /// <returns>The running proxy.</returns>
    internal static async Task<TlsReverseProxy> StartAsync(Uri target)
    {
        var proxy = new TlsReverseProxy(target);
        await proxy._server.StartAsync();
        return proxy;
    }

    /// <summary>Gets the first address of a started server.</summary>
    /// <param name="server">Started server.</param>
    /// <returns>Address with its port.</returns>
    internal static Uri AddressOf(WebApplication server)
    {
        string[] addresses = [.. server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses];
        return new(addresses[0]);
    }

    /// <summary>Breaks all WebSockets without a close message, and answers the next upgrades with 503.</summary>
    /// <param name="unavailable">Number of upgrades that fail.</param>
    /// <returns>Number of broken connections.</returns>
    internal int Interrupt(int unavailable)
    {
        Volatile.Write(ref _unavailable, unavailable);
        return CutSockets();
    }

    /// <summary>Excludes headers that belong to one connection, or that the proxy sets itself.</summary>
    /// <param name="name">Header name.</param>
    /// <returns>Whether the other side gets the header.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsForwarded(string name) => name.ToUpperInvariant() is not (
        "CONNECTION" or "HOST" or "KEEP-ALIVE" or "TRANSFER-ENCODING" or "UPGRADE" or "X-FORWARDED-PROTO"
        or "SEC-WEBSOCKET-KEY" or "SEC-WEBSOCKET-VERSION" or "SEC-WEBSOCKET-EXTENSIONS");

    /// <summary>Copies the headers of an answer to the browser.</summary>
    /// <param name="headers">Headers of the host.</param>
    /// <param name="response">Answer to the browser.</param>
    private static void CopyHeaders(System.Net.Http.Headers.HttpHeaders headers, HttpResponse response)
    {
        foreach (var (name, values) in headers)
        {
            if (IsForwarded(name))
            {
                response.Headers[name] = new([.. values]);
            }
        }
    }

    /// <summary>Forwards messages in one direction until the sender closes.</summary>
    /// <param name="source">Sender.</param>
    /// <param name="destination">Receiver.</param>
    /// <param name="cancellationToken">Lifetime of both connections.</param>
    /// <returns>Completion of the direction.</returns>
    private static async Task PumpAsync(WebSocket source, WebSocket destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        while (true)
        {
            var part = await source.ReceiveAsync(buffer.AsMemory(), cancellationToken);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                await destination.CloseOutputAsync(source.CloseStatus ?? WebSocketCloseStatus.NormalClosure, source.CloseStatusDescription, cancellationToken);
                return;
            }

            await destination.SendAsync(buffer.AsMemory(0, part.Count), part.MessageType, part.EndOfMessage, cancellationToken);
        }
    }

    /// <summary>Breaks all WebSockets.</summary>
    /// <returns>Number of broken connections.</returns>
    private int CutSockets()
    {
        var count = 0;
        foreach (var (context, _) in _sockets)
        {
            context.Abort();
            count++;
        }

        return count;
    }

    /// <summary>Forwards one request.</summary>
    /// <param name="context">Request of the browser.</param>
    /// <returns>Completion of the answer.</returns>
    private Task ForwardAsync(HttpContext context) => context.WebSockets.IsWebSocketRequest ? ForwardSocketAsync(context) : ForwardRequestAsync(context);

    /// <summary>Forwards an ordinary request without a body.</summary>
    /// <param name="context">Request of the browser.</param>
    /// <returns>Completion of the answer.</returns>
    private async Task ForwardRequestAsync(HttpContext context)
    {
        using var request = new HttpRequestMessage(new(context.Request.Method), new Uri(_target, context.Request.Path.ToUriComponent()));
        foreach (var (name, values) in context.Request.Headers)
        {
            if (IsForwarded(name))
            {
                _ = request.Headers.TryAddWithoutValidation(name, (IEnumerable<string?>)values);
            }
        }

        request.Headers.Add("X-Forwarded-Proto", context.Request.Scheme);
        using var answer = await _host.SendAsync(request, context.RequestAborted);
        context.Response.StatusCode = (int)answer.StatusCode;
        CopyHeaders(answer.Headers, context.Response);
        CopyHeaders(answer.Content.Headers, context.Response);
        await answer.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }

    /// <summary>Forwards an upgrade and then both directions of the connection.</summary>
    /// <param name="context">Request of the browser.</param>
    /// <returns>Completion of the connection.</returns>
    private async Task ForwardSocketAsync(HttpContext context)
    {
        if (Interlocked.Decrement(ref _unavailable) >= 0)
        {
            _ = Interlocked.Increment(ref _refused);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        using var host = new ClientWebSocket();
        host.Options.CollectHttpResponseDetails = true;
        foreach (var (name, values) in context.Request.Headers)
        {
            if (IsForwarded(name))
            {
                host.Options.SetRequestHeader(name, values);
            }
        }

        host.Options.SetRequestHeader("X-Forwarded-Proto", context.Request.Scheme);
        var address = new UriBuilder(_target) { Scheme = "ws", Path = context.Request.Path }.Uri;
        try
        {
            await host.ConnectAsync(address, _host, context.RequestAborted);
        }
        catch (WebSocketException) when (host.HttpStatusCode != 0)
        {
            context.Response.StatusCode = (int)host.HttpStatusCode;
            return;
        }

        using var browser = await context.WebSockets.AcceptWebSocketAsync();
        _ = _sockets.TryAdd(context, true);
        try
        {
            await Task.WhenAll(PumpAsync(browser, host, context.RequestAborted), PumpAsync(host, browser, context.RequestAborted));
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException)
        {
            // One side is gone. Leaving this method ends the other side too.
            host.Abort();
            context.Abort();
        }
        finally
        {
            _ = _sockets.TryRemove(context, out _);
        }
    }
}
