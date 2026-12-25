// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data;

/// <summary>Opens the session that suits a path or server.</summary>
internal static class SourceFactory
{
    /// <summary>ReactiveDB database extension.</summary>
    internal const string DatabaseExtension = ".dbrx";

    /// <summary>Length of the SQLite file signature.</summary>
    private const int MagicLength = 16;

    /// <summary>Gets extensions used for SQLite databases.</summary>
    internal static IReadOnlySet<string> SqliteExtensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".db", ".db3", ".sqlite", ".sqlite3" };

    /// <summary>Gets the first bytes of a SQLite database.</summary>
    private static ReadOnlySpan<byte> SqliteMagic => "SQLite format 3\0"u8;

    /// <summary>Opens an existing file or directory.</summary>
    /// <param name="path">Database, data file, lakehouse table or directory.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    internal static async Task<IDataSession> OpenPathAsync(string path, CancellationToken cancellationToken)
    {
        var full = await StoredPath.FullAsync(path).ConfigureAwait(false);
        if (Directory.Exists(full))
        {
            return await FileSession.OpenAsync(full, cancellationToken).ConfigureAwait(false);
        }

        if (Path.GetExtension(full).Equals(DatabaseExtension, StringComparison.OrdinalIgnoreCase))
        {
            return await OpenDatabaseAsync(full, false, cancellationToken).ConfigureAwait(false);
        }

        return IsSqlite(full)
            ? await OpenSqliteAsync(full, false, cancellationToken).ConfigureAwait(false)
            : await FileSession.OpenAsync(full, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens or creates a ReactiveDB database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether the database must be new.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    internal static async Task<IDataSession> OpenDatabaseAsync(string path, bool create, CancellationToken cancellationToken) =>
        await OpenDatabaseAsync(path, new NativeOpenOptions { Create = create }, cancellationToken).ConfigureAwait(false);

    /// <summary>Opens or creates a ReactiveDB database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="options">Read-only access, and the question about tables created by .NET applications.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    internal static async Task<NativeSession> OpenDatabaseAsync(string path, NativeOpenOptions options, CancellationToken cancellationToken)
    {
        var full = await StoredPath.FullAsync(path).ConfigureAwait(false);
        var store = await NativeStore.OpenAsync(full, options, cancellationToken).ConfigureAwait(false);
        MemoryTrim.Shared.AfterOpening();
        return new(store, Path.GetFileName(full), full);
    }

    /// <summary>Creates an in-memory database.</summary>
    /// <param name="number">Number shown when several are open.</param>
    /// <returns>The session.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static NativeSession CreateMemory(int number) => new(NativeStore.CreateMemory(null), $"memory {number}", "In memory, discarded when closed");

    /// <summary>Opens or creates a SQLite database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether the database must be new.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    /// <exception cref="IOException">A new database would replace an existing file.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<IDataSession> OpenSqliteAsync(string path, bool create, CancellationToken cancellationToken) => OpenSqliteAsync(path, create, false, cancellationToken);

    /// <summary>Opens or creates a SQLite database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether the database must be new.</param>
    /// <param name="isReadOnly">Whether changes to an existing database are refused.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    /// <exception cref="IOException">A new database would replace an existing file.</exception>
    internal static async Task<IDataSession> OpenSqliteAsync(string path, bool create, bool isReadOnly, CancellationToken cancellationToken)
    {
        var full = await StoredPath.FullAsync(path).ConfigureAwait(false);
        if (create && File.Exists(full))
        {
            throw new IOException($"'{Path.GetFileName(full)}' already exists. Open it instead, or choose another name.");
        }

        var session = new ProviderSession(ProviderDialect.Sqlite, ProviderText.Sqlite(full, false, isReadOnly), Path.GetFileName(full), full, isReadOnly);
        if (create)
        {
            // SQLite fills an empty file. The connections never create one, so a file that is deleted later does not come back empty.
            await new FileStream(full, FileMode.CreateNew).DisposeAsync().ConfigureAwait(false);
        }

        // Rewriting the header value makes SQLite fill the file and verifies that an existing one is a database.
        var sql = create ? "PRAGMA user_version = 0" : "SELECT count(*) FROM sqlite_master";
        await session.VerifyAsync(sql, cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>Connects to a database server.</summary>
    /// <param name="dialect">Server adapter.</param>
    /// <param name="server">Connection form values.</param>
    /// <param name="cancellationToken">Stops the connection.</param>
    /// <returns>The session.</returns>
    internal static async Task<IDataSession> OpenServerAsync(ProviderDialect dialect, ServerDetails server, CancellationToken cancellationToken)
    {
        var name = server.Database.Length == 0 ? server.Host : server.Database;
        var session = new ProviderSession(dialect, dialect.Build(server), server.Label.Length == 0 ? name : server.Label, server.Location, server.IsReadOnly) { DatabaseName = server.Database };
        await session.VerifyAsync("SELECT 1", cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>Recognizes SQLite by content or extension. The adapter then explains what is wrong with a file that only has the extension.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether the SQLite adapter applies.</returns>
    internal static bool IsSqlite(string path)
    {
        using var stream = TableFiles.OpenShared(path);
        Span<byte> header = stackalloc byte[MagicLength];
        var length = stream.ReadAtLeast(header, header.Length, false);
        return header[..length].SequenceEqual(SqliteMagic) || SqliteExtensions.Contains(Path.GetExtension(path));
    }
}
