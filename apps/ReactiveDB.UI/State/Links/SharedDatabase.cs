// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State.Links;

/// <summary>
/// One open database that its owner shares or could share. Changes are stored at once and apply to the running server with the next request.
/// Methods read and write files, so call them on a worker thread.
/// </summary>
internal sealed class SharedDatabase : IAsyncDisposable
{
    /// <summary>Characters of the hashed path in a file name.</summary>
    private const int NameLength = 32;

    /// <summary>Storage of definitions.</summary>
    private readonly LinkFiles _files;

    /// <summary>Certificates of this computer.</summary>
    private readonly LinkCertificates _certificates;

    /// <summary>Protects the latest change.</summary>
    private readonly Lock _gate = new();

    /// <summary>Latest change, which the next one waits for.</summary>
    private Task _latest = Task.CompletedTask;

    /// <summary>Running server, or null.</summary>
    private volatile LinkHost? _host;

    /// <summary>Whether the database is closing.</summary>
    private volatile bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="SharedDatabase"/> class.</summary>
    /// <param name="session">Open database.</param>
    /// <param name="files">Storage.</param>
    /// <param name="certificates">Certificates of this computer.</param>
    internal SharedDatabase(IDataSession session, LinkFiles files, LinkCertificates certificates)
    {
        Session = session;
        _files = files;
        _certificates = certificates;
        (var definition, Problem) = Load();
        Definition = new(definition);
    }

    /// <summary>Gets what went wrong while the stored definition was read, or null.</summary>
    internal string? Problem { get; }

    /// <summary>Gets the open database.</summary>
    internal IDataSession Session { get; }

    /// <summary>Gets what is shared and its changes, on a worker thread.</summary>
    internal StateSignal<SharedDefinition> Definition { get; }

    /// <summary>Gets the requests of clients since the application started.</summary>
    internal LinkActivity Activity { get; } = new();

    /// <summary>Gets a signal raised after sharing started or stopped and after a client connected or left, on a worker thread.</summary>
    internal Signal<RxVoid> Changed { get; } = new();

    /// <summary>Gets a value indicating whether clients can connect now.</summary>
    internal bool IsRunning => _host is not null;

    /// <summary>Gets a value indicating whether the definition is stored. A database in memory has no path that could find it again.</summary>
    internal bool IsStored => _files.Folder is not null && Session is not NativeSession { File: null };

    /// <summary>Gets the clients that are connected now.</summary>
    internal IReadOnlyList<SharedClient> Connected => _host?.Connected() ?? [];

    /// <summary>Gets the name of the file that stores the definition.</summary>
    private string FileName => $"shared-{Digest(Session.Location)}.json";

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;

        // Earlier changes have ended after this, and later ones find out that the database was closed.
        await ChangeAsync(static () => Task.CompletedTask).ConfigureAwait(false);
        if (_host is not null)
        {
            await _host.DisposeAsync().ConfigureAwait(false);
            _host = null;
        }

        Activity.Dispose();
        Definition.Dispose();
        Changed.Dispose();
    }

    /// <summary>Creates a file name for a path or address.</summary>
    /// <param name="text">Path or address.</param>
    /// <returns>Digits that differ for different texts.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..NameLength];

    /// <summary>Changes and stores the definition, and applies it to the running server.</summary>
    /// <param name="change">Creates the changed definition.</param>
    /// <returns>Completion after it applies.</returns>
    /// <exception cref="InvalidOperationException">The database was closed.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task UpdateAsync(Func<SharedDefinition, SharedDefinition> change) => ChangeAsync(() =>
    {
        if (_isClosed)
        {
            throw new InvalidOperationException($"{Session.Name} was closed, so nothing was changed.");
        }

        var definition = change(Definition.Value);
        if (IsStored)
        {
            _files.Write(FileName, JsonSerializer.SerializeToUtf8Bytes(definition, LinkStateJson.Default.SharedDefinition));
        }

        _host?.Update(new(definition.Operations, definition.Clients));
        Definition.Value = definition;
        return Task.CompletedTask;
    });

    /// <summary>Changes the address or port of a running server. After a failure it runs again at its old address.</summary>
    /// <param name="change">Changes the settings.</param>
    /// <returns>Completion after clients can connect at the new address.</returns>
    /// <exception cref="IOException">The port cannot be used.</exception>
    internal async Task MoveAsync(Func<SharedDefinition, SharedDefinition> change)
    {
        var previous = Definition.Value;
        await StopAsync().ConfigureAwait(false);
        try
        {
            await UpdateAsync(change).ConfigureAwait(false);
            await StartAsync().ConfigureAwait(false);
        }
        catch
        {
            await UpdateAsync(current => current with { Port = previous.Port, OnlyThisComputer = previous.OnlyThisComputer, StartsWithDatabase = previous.StartsWithDatabase }).ConfigureAwait(false);
            await StartAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Starts to share the database with the stored address and port.</summary>
    /// <returns>Completion after clients can connect.</returns>
    /// <exception cref="IOException">The port cannot be used.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task StartAsync() => ChangeAsync(() =>
    {
        if (_host is not null || _isClosed)
        {
            return Task.CompletedTask;
        }

        _certificates.Ensure();
        var definition = Definition.Value;
        var host = LinkHost.Start(
            Session,
            new(definition.OnlyThisComputer ? LinkAddresses.OnlyThisComputer : LinkAddresses.EveryNetwork, definition.Port),
            _certificates.Server()!,
            [_certificates.Authority()!],
            new(definition.Operations, definition.Clients),
            Activity);
        _ = host.Changed.Subscribe(Changed.OnNext);
        _host = host;
        Changed.OnNext(RxVoid.Default);
        return Task.CompletedTask;
    });

    /// <summary>Stops sharing. Connections close and running operations end.</summary>
    /// <returns>Completion after the last operation has ended.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task StopAsync() => ChangeAsync(async () =>
    {
        if (_host is not { } host || _isClosed)
        {
            return;
        }

        _host = null;
        await host.DisposeAsync().ConfigureAwait(false);
        Changed.OnNext(RxVoid.Default);
    });

    /// <summary>Forgets everything that was shared with whom.</summary>
    /// <returns>Completion after sharing has stopped.</returns>
    internal async Task ForgetAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await UpdateAsync(_ => new(Session.Location)).ConfigureAwait(false);
        _files.Delete(FileName);
        Activity.Clear();
    }

    /// <summary>Creates a client with a certificate and the content of its invitation.</summary>
    /// <param name="client">Name and allowed operations.</param>
    /// <param name="days">Validity of the certificate.</param>
    /// <param name="hosts">Addresses under which the client reaches this computer.</param>
    /// <param name="deliver">Hands the invitation over before the client is added, so that a failure leaves no client behind.</param>
    /// <returns>The invitation. The client can connect from now on.</returns>
    internal async Task<LinkInvitation> InviteAsync(SharedClient client, int days, IReadOnlyList<string> hosts, Func<LinkInvitation, Task>? deliver = null)
    {
        _certificates.Ensure();
        using var certificate = _certificates.Invite(client.Name, days);
        using var authority = _certificates.Authority()!;
        using var server = _certificates.Server()!;
        var invited = client with
        {
            Fingerprint = LinkFingerprint.Of(certificate),
            Added = TimeProvider.System.GetLocalNow(),
            Expires = certificate.NotAfter,
            Authority = LinkFingerprint.Of(authority),
        };
        var invitation = new LinkInvitation(
            Session.Name,
            client.Name,
            hosts,
            Definition.Value.Port,
            ServerName(server),
            LinkFingerprint.Of(server),
            authority.RawData,
            LinkKeyFile.Write(certificate, string.Empty),
            invited.Expires);
        await (deliver?.Invoke(invitation) ?? Task.CompletedTask).ConfigureAwait(false);
        await UpdateAsync(current => current.With(invited)).ConfigureAwait(false);
        return invitation;
    }

    /// <summary>Selects a name in the certificate of this computer, which stays the same when its network address changes.</summary>
    /// <param name="server">Identity of this computer.</param>
    /// <returns>The name.</returns>
    private static string ServerName(X509Certificate2 server) =>
        server.MatchesHostname(LinkAddresses.Localhost) ? LinkAddresses.Localhost : server.GetNameInfo(X509NameType.DnsName, false);

    /// <summary>Waits for a change and then makes another one on a worker thread.</summary>
    /// <param name="previous">Earlier change, which reports its own failure.</param>
    /// <param name="change">Next change.</param>
    /// <returns>Completion of the next change.</returns>
    private static async Task AfterAsync(Task previous, Func<Task> change)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
        await change().ConfigureAwait(false);
    }

    /// <summary>Makes a change after all earlier ones.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Completion of this change.</returns>
    private Task ChangeAsync(Func<Task> change)
    {
        Task current;
        lock (_gate)
        {
            current = AfterAsync(_latest, change);
            _latest = current;
        }

        return current;
    }

    /// <summary>Reads the stored definition.</summary>
    /// <returns>The definition, or an empty one with the reason why the stored one cannot be used.</returns>
    private (SharedDefinition Definition, string? Problem) Load()
    {
        var empty = new SharedDefinition(Session.Location);
        if (!IsStored)
        {
            return (empty, null);
        }

        try
        {
            return Parse(empty);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (empty, $"The settings for sharing {Session.Name} cannot be read, so it is not shared. {error.Message}");
        }
    }

    /// <summary>Reads the stored definition.</summary>
    /// <param name="empty">Definition of a database that is not shared yet.</param>
    /// <returns>The definition, or an empty one with the reason why the stored one cannot be used.</returns>
    private (SharedDefinition Definition, string? Problem) Parse(SharedDefinition empty)
    {
        if (_files.Read(FileName) is not { } content)
        {
            return (empty, null);
        }

        try
        {
            return (JsonSerializer.Deserialize(content, LinkStateJson.Default.SharedDefinition) ?? empty, null);
        }
        catch (JsonException)
        {
            // The next change replaces the file, so the owner gets a copy of the damaged one.
            return (empty, $"The settings for sharing {Session.Name} are damaged, so it is not shared. They were kept as {_files.Keep(FileName)}.");
        }
    }
}
