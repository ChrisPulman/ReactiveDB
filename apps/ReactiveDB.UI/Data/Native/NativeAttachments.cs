// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.UI.Data.Native;

/// <summary>The databases attached to a session. Every editor of the session sees them.</summary>
/// <param name="primary">Database of the session.</param>
internal sealed class NativeAttachments(NativeStore primary) : IAsyncDisposable
{
    /// <summary>Characters allowed in a name.</summary>
    private static readonly System.Buffers.SearchValues<char> NameCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Names that ReactiveDB keeps for itself.</summary>
    private static readonly HashSet<string> Reserved = NativeWords.Set("main", "temp", NativeScope.PrimaryCatalog, "information_schema", "pg_catalog");

    /// <summary>A session without attachments.</summary>
    private static readonly ImmutableDictionary<string, NativeAttachment> None = ImmutableDictionary.Create<string, NativeAttachment>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Allows one change of the list at a time.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Attachments by name. The dictionary is replaced and never changed.</summary>
    private volatile ImmutableDictionary<string, NativeAttachment> _items = None;

    /// <summary>Attachment names, which SQL compares without regard to case.</summary>
    private volatile HashSet<string> _aliases = [];

    /// <summary>Raised after the list changed.</summary>
    internal event EventHandler? Changed;

    /// <summary>Gets the attachments by name.</summary>
    internal IReadOnlyDictionary<string, NativeAttachment> Items => _items;

    /// <summary>Gets the attachment names.</summary>
    internal IReadOnlySet<string> Aliases => _aliases;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        var items = _items;
        _items = None;
        foreach (var item in items.Values)
        {
            if (item.IsOwned)
            {
                await item.Store.DisposeAsync().ConfigureAwait(false);
            }
        }

        _gate.Dispose();
    }

    /// <summary>Explains why a name cannot be used for an attachment.</summary>
    /// <param name="alias">Requested name.</param>
    /// <returns>The problem, or null when the name is valid.</returns>
    internal static string? Problem(string alias)
    {
        if (alias.Length == 0 || char.IsAsciiDigit(alias[0]) || alias.ContainsAnyExcept(NameCharacters))
        {
            return "Start the name with a letter and use only letters, digits and underscores.";
        }

        return Reserved.Contains(alias) ? $"'{alias}' is reserved by ReactiveDB. Choose another name." : null;
    }

    /// <summary>Suggests an unused name for a database file.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>A valid name.</returns>
    internal string Suggest(string path)
    {
        var name = SqlName.Simple(System.IO.Path.GetFileNameWithoutExtension(path), "other").ToLowerInvariant();
        var candidate = name;
        for (var number = 2; Problem(candidate) is not null || _items.ContainsKey(candidate); number++)
        {
            candidate = $"{name}_{number}";
        }

        return candidate;
    }

    /// <summary>Gets a database by the name used in the catalog.</summary>
    /// <param name="catalog">Attachment name, or null for the database of the session.</param>
    /// <returns>The open database.</returns>
    /// <exception cref="InvalidOperationException">The database was detached.</exception>
    internal NativeStore Store(string? catalog) => catalog is null
        ? primary
        : _items.GetValueOrDefault(catalog)?.Store ?? throw new InvalidOperationException($"No database is attached as '{catalog}'.");

    /// <summary>Reports whether a database can be changed through this session.</summary>
    /// <param name="catalog">Attachment name, or null for the database of the session.</param>
    /// <returns>Whether changes are refused.</returns>
    internal bool IsReadOnly(string? catalog) => catalog is null ? primary.IsReadOnly : _items.GetValueOrDefault(catalog)?.IsReadOnly ?? false;

    /// <summary>Gets a database that this session can change.</summary>
    /// <param name="catalog">Attachment name, or null for the database of the session.</param>
    /// <returns>The open database.</returns>
    /// <exception cref="InvalidOperationException">The database was attached read-only.</exception>
    internal NativeStore Writable(string? catalog) => catalog is not null && IsReadOnly(catalog)
        ? throw new InvalidOperationException($"'{catalog}' was attached read-only, so it cannot be changed. Detach it and attach it again with write access to make changes.")
        : Store(catalog);

    /// <summary>Opens a database file, or an empty database in memory, and attaches it.</summary>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="path">Database path, or ":memory:".</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The attachment.</returns>
    internal async ValueTask<NativeAttachment> AttachAsync(string alias, string path, bool readOnly, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Check(alias);
            var store = path is ":memory:"
                ? NativeStore.CreateMemory(primary.WorkingFolder)
                : await NativeStore.OpenAsync(path, new(), cancellationToken).ConfigureAwait(false);
            return Add(new(alias, store, readOnly, true));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Attaches a database that another session opened. Detach it before that session closes.</summary>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="store">Open database.</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <param name="cancellationToken">Stops waiting for another change of the list.</param>
    /// <returns>The attachment.</returns>
    /// <exception cref="InvalidOperationException">The database is the one of this session.</exception>
    internal async ValueTask<NativeAttachment> AttachAsync(string alias, NativeStore store, bool readOnly, CancellationToken cancellationToken)
    {
        if (ReferenceEquals(store, primary))
        {
            throw new InvalidOperationException("A database cannot be attached to itself.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Check(alias);
            return Add(new(alias, store, readOnly || store.IsReadOnly, false));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Attaches an opened database and closes it when it is detached. When this fails, the database is closed at once.</summary>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="store">Database that belongs to this session from now on.</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion after every editor can use the database.</returns>
    /// <exception cref="ArgumentException">The name cannot be used.</exception>
    internal async ValueTask AdoptAsync(string alias, NativeStore store, bool readOnly, CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Check(alias);
                _ = Add(new(alias, store, readOnly || store.IsReadOnly, true));
            }
            finally
            {
                _ = _gate.Release();
            }
        }
        catch
        {
            await store.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Removes an attachment and closes its database when the session opened it.</summary>
    /// <param name="alias">Attachment name.</param>
    /// <param name="cancellationToken">Stops waiting for a write to that database.</param>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="InvalidOperationException">The name is unknown, or an open transaction uses the database.</exception>
    internal async ValueTask DetachAsync(string alias, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_items.TryGetValue(alias, out var attachment))
            {
                throw new InvalidOperationException($"No database is attached as '{alias}'.");
            }

            if (!attachment.IsOwned)
            {
                Remove(attachment);
                return;
            }

            using (await attachment.Store.Writer.EnterAsync(cancellationToken).ConfigureAwait(false))
            {
                Remove(attachment);
            }

            await attachment.Store.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Attaches missing databases to a connection and detaches those that are gone.</summary>
    /// <param name="connection">Connection of one editor.</param>
    /// <param name="known">Attachments that the connection has now. It is updated.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    /// <returns>Completion of the change.</returns>
    internal async ValueTask SynchronizeAsync(DatabaseConnection connection, Dictionary<string, NativeAttachment> known, CancellationToken cancellationToken)
    {
        var items = _items;
        foreach (var (alias, item) in known)
        {
            if (ReferenceEquals(items.GetValueOrDefault(alias), item))
            {
                continue;
            }

            await connection.DetachAsync(alias, cancellationToken).ConfigureAwait(false);
            _ = known.Remove(alias);
        }

        foreach (var (alias, item) in items)
        {
            if (known.GetValueOrDefault(alias) is not null)
            {
                continue;
            }

            await item.Store.AttachToAsync(connection, alias, item.IsReadOnly, cancellationToken).ConfigureAwait(false);
            known[alias] = item;
        }
    }

    /// <summary>Requires a valid and unused name.</summary>
    /// <param name="alias">Requested name.</param>
    /// <exception cref="ArgumentException">The name cannot be used.</exception>
    private void Check(string alias)
    {
        if (Problem(alias) is { } problem)
        {
            throw new ArgumentException(problem, nameof(alias));
        }

        if (_items.ContainsKey(alias))
        {
            throw new ArgumentException($"Another database is already attached as '{alias}'.", nameof(alias));
        }
    }

    /// <summary>Publishes a list with one more attachment.</summary>
    /// <param name="attachment">New attachment.</param>
    /// <returns>The same attachment.</returns>
    private NativeAttachment Add(NativeAttachment attachment)
    {
        Publish(_items.Add(attachment.Alias, attachment));
        return attachment;
    }

    /// <summary>Publishes a list without an attachment.</summary>
    /// <param name="attachment">Removed attachment.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Remove(NativeAttachment attachment) => Publish(_items.Remove(attachment.Alias));

    /// <summary>Replaces the list and reports the change.</summary>
    /// <param name="items">New list.</param>
    private void Publish(ImmutableDictionary<string, NativeAttachment> items)
    {
        _aliases = NativeWords.Set(items.Keys);
        _items = items;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
