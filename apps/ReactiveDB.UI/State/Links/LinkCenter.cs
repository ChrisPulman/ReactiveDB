// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text.Json;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State.Links;

/// <summary>Everything about database links that the whole application shares: certificates, shared databases and saved connections.</summary>
internal sealed class LinkCenter : IDisposable
{
    /// <summary>Name of the folder beside the preferences.</summary>
    internal const string FolderName = "links";

    /// <summary>Start of the names of stored connections.</summary>
    private const string ConnectionPrefix = "connection-";

    /// <summary>Open databases that were shared or shown in the Share section.</summary>
    private readonly Dictionary<IDataSession, Lazy<SharedDatabase>> _shared = [];

    /// <summary>Protects the open databases. It is held only for moments, because the interface thread asks for running ones.</summary>
    private readonly Lock _gate = new();

    /// <summary>Initializes a new instance of the <see cref="LinkCenter"/> class.</summary>
    /// <param name="folder">Folder for the files, or null to keep everything in memory.</param>
    internal LinkCenter(string? folder)
    {
        Files = new(folder);
        Certificates = new(Files);
    }

    /// <summary>Gets the storage.</summary>
    internal LinkFiles Files { get; }

    /// <summary>Gets the certificates of this computer.</summary>
    internal LinkCertificates Certificates { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Certificates.Dispose();

    /// <summary>Finds the sharing state of an open database, reading it from its file at the first time.</summary>
    /// <param name="session">Open database.</param>
    /// <returns>Its state, which is disposed by <see cref="CloseAsync"/>.</returns>
    internal SharedDatabase For(IDataSession session)
    {
        Lazy<SharedDatabase> database;
        lock (_gate)
        {
            ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_shared, session, out _);
            database = entry ??= new(() => new(session, Files, Certificates));
        }

        return database.Value;
    }

    /// <summary>Finds a database that clients can use now.</summary>
    /// <param name="session">Open database.</param>
    /// <returns>Its state, or null when it is not shared now.</returns>
    internal SharedDatabase? FindRunning(IDataSession session)
    {
        lock (_gate)
        {
            return _shared.GetValueOrDefault(session) is { IsValueCreated: true, Value: { IsRunning: true } database } ? database : null;
        }
    }

    /// <summary>Stops sharing a database before it closes.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Completion after the last operation has ended.</returns>
    internal async Task CloseAsync(IDataSession session)
    {
        Lazy<SharedDatabase>? database;
        lock (_gate)
        {
            _ = _shared.Remove(session, out database);
        }

        if (database is not null)
        {
            await database.Value.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Lets every shared database use new certificates, which closes its connections.</summary>
    /// <returns>Completion after clients can connect again.</returns>
    internal async Task RestartAsync()
    {
        Lazy<SharedDatabase>[] shared;
        lock (_gate)
        {
            shared = [.. _shared.Values];
        }

        foreach (var entry in shared)
        {
            if (entry is not { IsValueCreated: true, Value: { IsRunning: true } database })
            {
                continue;
            }

            await database.StopAsync().ConfigureAwait(false);
            await database.StartAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Stores a connection, so that it can be opened again without the invitation file.</summary>
    /// <param name="invitation">Opened invitation with the private key.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Save(LinkInvitation invitation) =>
        Files.Write(FileOf(invitation.Target.Location, invitation.Name), JsonSerializer.SerializeToUtf8Bytes(invitation, LinkStateJson.Default.LinkInvitation));

    /// <summary>Reads a stored connection.</summary>
    /// <param name="location">First address with its port.</param>
    /// <param name="name">Database name.</param>
    /// <returns>The invitation, or null when it was not stored.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal LinkInvitation? Saved(string location, string name) => Read(FileOf(location, name));

    /// <summary>Reads every stored connection.</summary>
    /// <returns>The invitations.</returns>
    internal IReadOnlyList<LinkInvitation> Saved()
    {
        var saved = new List<LinkInvitation>();
        foreach (var name in Files.Find(ConnectionPrefix))
        {
            if (Read(name) is { } invitation)
            {
                saved.Add(invitation);
            }
        }

        return saved;
    }

    /// <summary>Deletes a stored connection with its private key.</summary>
    /// <param name="location">First address with its port.</param>
    /// <param name="name">Database name.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Forget(string location, string name) => Files.Delete(FileOf(location, name));

    /// <summary>Names the file of a connection.</summary>
    /// <param name="location">First address with its port.</param>
    /// <param name="name">Database name.</param>
    /// <returns>A file name that is valid on every system.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string FileOf(string location, string name) => $"{ConnectionPrefix}{SharedDatabase.Digest($"{location}\n{name}")}.json";

    /// <summary>Reads a stored connection.</summary>
    /// <param name="file">File name.</param>
    /// <returns>The invitation, or null when it does not exist.</returns>
    private LinkInvitation? Read(string file)
    {
        try
        {
            return Files.Read(file) is { } content && JsonSerializer.Deserialize(content, LinkStateJson.Default.LinkInvitation) is { IsComplete: true } invitation ? invitation : null;
        }
        catch (JsonException)
        {
            // An unreadable connection is the same as a missing one: the invitation file opens it again.
            return null;
        }
    }
}
