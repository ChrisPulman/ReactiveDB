// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Serves the sample, a sign-in and a database link behind a reverse proxy with TLS.</summary>
internal sealed class SecureSite : IAsyncDisposable
{
    /// <summary>Text in the live query at the start.</summary>
    internal const string FirstText = "first";

    /// <summary>Text that the permitted command adds.</summary>
    internal const string AddedText = "added by the browser";

    /// <summary>Name of the live query.</summary>
    internal const string Query = "texts";

    /// <summary>Name of the permitted command.</summary>
    internal const string Command = "add";

    /// <summary>Name of the command that the user may not execute.</summary>
    internal const string DeniedCommand = "clear";

    /// <summary>Name of the session cookie.</summary>
    private const string SessionCookie = "session";

    /// <summary>Path of the link.</summary>
    private const string LinkPath = "/db-link";

    /// <summary>Host without TLS.</summary>
    private readonly WebApplication _host;

    /// <summary>Ends the sessions of the host.</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Secret of the only session.</summary>
    private readonly string _session = RandomNumberGenerator.GetHexString(32);

    /// <summary>Operations of the link.</summary>
    private readonly DatabaseLinkServer _link;

    /// <summary>Public side.</summary>
    private TlsReverseProxy? _proxy;

    /// <summary>Initializes a new instance of the <see cref="SecureSite"/> class.</summary>
    /// <param name="webRoot">Published sample.</param>
    private SecureSite(string webRoot)
    {
        _link = new(
            Database,
            new Dictionary<string, string> { [Query] = "SELECT text FROM texts ORDER BY id" },
            new Dictionary<string, string> { [Command] = $"INSERT INTO texts VALUES (2, '{AddedText}')", [DeniedCommand] = "DELETE FROM texts" },
            static (user, operation, _) => ValueTask.FromResult(user == "reader" && operation is Query or Command),
            [Query]);
        var builder = WebApplication.CreateSlimBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.ConfigureKestrel(static options => options.Listen(IPAddress.Loopback, 0));
        _host = builder.Build();
        _ = _host.UseWebSockets();
        _ = _host.Use(RequireTlsAsync);
        _ = _host.UseFileServer(new FileServerOptions
        {
            FileProvider = new PhysicalFileProvider(webRoot),
            StaticFileOptions = { ContentTypeProvider = new FileExtensionContentTypeProvider(), ServeUnknownFileTypes = true },
        });
        _ = _host.Map("/sign-in", branch => branch.Run(SignInAsync));
        _ = _host.Map("/empty", static branch => branch.Run(static context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync("<!doctype html><title>Empty</title>");
        }));
        _ = _host.Map(LinkPath, branch => branch.Run(ServeLinkAsync));
    }

    /// <summary>Gets the shared database.</summary>
    internal Database Database { get; } = new();

    /// <summary>Gets the reasons of refused upgrades.</summary>
    internal ConcurrentQueue<string> Refusals { get; } = [];

    /// <summary>Gets the public side.</summary>
    internal TlsReverseProxy Proxy => _proxy!;

    /// <summary>Gets the public address.</summary>
    internal Uri Address => new($"https://localhost:{Proxy.Port}");

    /// <summary>Gets the address of the same page with another origin.</summary>
    internal Uri ForeignAddress => new($"https://127.0.0.1:{Proxy.Port}");

    /// <summary>Gets the public address of the link.</summary>
    internal string LinkAddress => $"wss://localhost:{Proxy.Port}{LinkPath}";

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        if (_proxy is not null)
        {
            await _proxy.DisposeAsync();
        }

        await _host.DisposeAsync();
        _stopping.Dispose();
    }

    /// <summary>Starts the host and its proxy.</summary>
    /// <param name="sample">Published sample.</param>
    /// <returns>The running site.</returns>
    internal static async Task<SecureSite> StartAsync(PublishedSample sample)
    {
        var site = new SecureSite(sample.WebRoot);
        await site.Database.ExecuteSqlAsync("CREATE TABLE texts (id INTEGER PRIMARY KEY, text TEXT)", default);
        await site.Database.ExecuteSqlAsync($"INSERT INTO texts VALUES (1, '{FirstText}')", default);
        await site._host.StartAsync();
        site._proxy = await TlsReverseProxy.StartAsync(TlsReverseProxy.AddressOf(site._host));
        return site;
    }

    /// <summary>Refuses requests that did not reach the proxy over TLS.</summary>
    /// <param name="context">Request.</param>
    /// <param name="next">Rest of the host.</param>
    /// <returns>Completion of the answer.</returns>
    private static Task RequireTlsAsync(HttpContext context, RequestDelegate next)
    {
        if (context.Request.Headers["X-Forwarded-Proto"] == "https")
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    /// <summary>Gives the browser a session.</summary>
    /// <param name="context">Request.</param>
    /// <returns>Completion of the answer.</returns>
    private Task SignInAsync(HttpContext context)
    {
        context.Response.Cookies.Append(SessionCookie, _session, new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict });
        return context.Response.WriteAsync("Signed in");
    }

    /// <summary>Checks origin and session, accepts the upgrade and serves the link.</summary>
    /// <param name="context">Request.</param>
    /// <returns>Completion of the session.</returns>
    private async Task ServeLinkAsync(HttpContext context)
    {
        string? origin = context.Request.Headers.Origin;
        try
        {
            DatabaseLinkServer.ValidateWebSocketOrigin(origin, [Address]);
        }
        catch (UnauthorizedAccessException)
        {
            Refuse(context, StatusCodes.Status403Forbidden, "origin");
            return;
        }

        if (context.Request.Cookies[SessionCookie] != _session)
        {
            Refuse(context, StatusCodes.Status401Unauthorized, SessionCookie);
            return;
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Name, "reader")], SessionCookie));
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, _stopping.Token);
        var socket = await context.WebSockets.AcceptWebSocketAsync();
        try
        {
            await _link.ServeWebSocketAsync(socket, user, origin, [Address], lifetime.Token);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or System.Net.WebSockets.WebSocketException)
        {
            // The test broke the connection, or the site stops.
        }
    }

    /// <summary>Refuses an upgrade and records the reason, which a browser hides from its page.</summary>
    /// <param name="context">Request.</param>
    /// <param name="status">HTTP answer.</param>
    /// <param name="reason">Reason.</param>
    private void Refuse(HttpContext context, int status, string reason)
    {
        Refusals.Enqueue(reason);
        context.Response.StatusCode = status;
    }
}
