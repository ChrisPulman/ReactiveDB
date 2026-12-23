// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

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
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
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
    internal static async Task<IDataSession> OpenDatabaseAsync(string path, bool create, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var store = await NativeStore.OpenAsync(full, create, cancellationToken).ConfigureAwait(false);
        return new NativeSession(store, Path.GetFileName(full), full);
    }

    /// <summary>Creates an in-memory database.</summary>
    /// <param name="number">Number shown when several are open.</param>
    /// <returns>The session.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IDataSession CreateMemory(int number) => new NativeSession(NativeStore.CreateMemory(null), $"memory {number}", "In memory, discarded when closed");

    /// <summary>Opens or creates a SQLite database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether the database must be new.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The session.</returns>
    /// <exception cref="IOException">A new database would replace an existing file.</exception>
    internal static async Task<IDataSession> OpenSqliteAsync(string path, bool create, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        if (create && File.Exists(full))
        {
            throw new IOException($"'{Path.GetFileName(full)}' already exists. Open it instead, or choose another name.");
        }

        var session = new ProviderSession(ProviderDialect.Sqlite, ProviderText.Sqlite(full, create), Path.GetFileName(full), full);

        // Rewriting the header value makes SQLite create the file and verifies that an existing one is a database.
        var sql = create ? "PRAGMA user_version = 0" : "SELECT count(*) FROM sqlite_master";
        await VerifyAsync(session, sql, cancellationToken).ConfigureAwait(false);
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
        var session = new ProviderSession(dialect, dialect.Build(server), name, server.Location);
        await VerifyAsync(session, "SELECT 1", cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>Recognizes SQLite by extension or content.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Whether the SQLite adapter applies.</returns>
    private static bool IsSqlite(string path)
    {
        using var stream = TableFiles.OpenShared(path);
        Span<byte> header = stackalloc byte[MagicLength];
        var length = stream.ReadAtLeast(header, header.Length, false);
        return header[..length].SequenceEqual(SqliteMagic) || (length == 0 && SqliteExtensions.Contains(Path.GetExtension(path)));
    }

    /// <summary>Runs a query so that connection errors surface before the session is shown.</summary>
    /// <param name="session">New session.</param>
    /// <param name="sql">Inexpensive query.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task VerifyAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.ConfigureAwait(false))
        {
            _ = row;
        }
    }
}
