// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes a whole ReactiveDB database as a folder with one file for each table, and reads such a folder.</summary>
internal static class DatabaseFolder
{
    /// <summary>Format that stores every type.</summary>
    internal const string Json = "json";

    /// <summary>Format of text files, which has no lists or structures.</summary>
    internal const string Csv = "csv";

    /// <summary>Format that has no exact numbers and no times in this engine.</summary>
    internal const string Parquet = "parquet";

    /// <summary>Column names in the answer about the types.</summary>
    private const string ColumnsSql = "SELECT table_schema, table_name, column_name, data_type FROM information_schema.columns ORDER BY table_schema, table_name, ordinal_position";

    /// <summary>Lists the macros of the user.</summary>
    private const string MacrosSql = "SELECT DISTINCT function_name FROM reactivedb_functions() WHERE internal = false ORDER BY function_name";

    /// <summary>Kinds of values that the Parquet writer of an export knows.</summary>
    private static readonly ValueKind[] ParquetKinds =
        [ValueKind.Text, ValueKind.Boolean, ValueKind.Integer, ValueKind.Real, ValueKind.Date, ValueKind.Identifier, ValueKind.Binary, ValueKind.Json];

    /// <summary>Finds what the folder would not hold.</summary>
    /// <param name="session">Database.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Limits.</returns>
    internal static async Task<FolderLimits> LimitsAsync(NativeSession session, CancellationToken cancellationToken)
    {
        List<string> macros = [];
        List<string> notCsv = [];
        List<string> notParquet = [];
        List<string> reserved = [];
        await foreach (var row in TransferSource.ReadAsync(session, MacrosSql, null, new(), cancellationToken).ConfigureAwait(false))
        {
            macros.Add(CellText.Format(row[0]));
        }

        await foreach (var row in TransferSource.ReadAsync(session, ColumnsSql, null, new(), cancellationToken).ConfigureAwait(false))
        {
            var kind = ColumnFormats.For(null, CellText.Format(row[^1])).Kind;
            var table = CellText.Format(row[1]);
            if (LocalNames.Safe(table) != table && !reserved.Contains(table))
            {
                reserved.Add(table);
            }

            var name = $"{(row[0] is NativeNames.DefaultSchema ? string.Empty : $"{row[0]}.")}{string.Join('.', row[1..^1])} ({row[^1]})";
            if (kind is ValueKind.Nested)
            {
                notCsv.Add(name);
            }

            // No integers above 64 bits either.
            if (Array.IndexOf(ParquetKinds, kind) < 0 || name.EndsWith("HUGEINT)", StringComparison.Ordinal))
            {
                notParquet.Add(name);
            }
        }

        return new(macros, notCsv, notParquet, reserved);
    }

    /// <summary>Writes the database.</summary>
    /// <param name="session">Database.</param>
    /// <param name="path">Folder that does not exist yet.</param>
    /// <param name="format">Format of the rows.</param>
    /// <param name="cancellationToken">Stops the work. Nothing stays then.</param>
    /// <returns>Number of rows.</returns>
    /// <exception cref="IOException">The folder exists.</exception>
    internal static async Task<long> ExportAsync(NativeSession session, string path, string format, CancellationToken cancellationToken)
    {
        if (Path.Exists(path))
        {
            throw new IOException($"'{path}' already exists. Choose the name of a new folder.");
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return await RunAsync(session, path, $"EXPORT DATABASE {{0}} (FORMAT {format})", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the description of a folder.</summary>
    /// <param name="path">Folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Contents.</returns>
    /// <exception cref="InputException">The folder does not hold an exported database.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<FolderContents> ReadAsync(string path, CancellationToken cancellationToken) => FolderManifest.ReadAsync(FolderPlace.Of(path).Path, cancellationToken);

    /// <summary>Creates everything that a folder holds. Either all of it is stored or nothing.</summary>
    /// <param name="session">Database.</param>
    /// <param name="path">Folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Number of rows.</returns>
    /// <exception cref="InputException">A table exists already.</exception>
    internal static async Task<long> ImportAsync(NativeSession session, string path, CancellationToken cancellationToken)
    {
        var contents = await CheckAsync(session, path, cancellationToken).ConfigureAwait(false);
        var rows = await RunAsync(session, path, "IMPORT DATABASE {0}", cancellationToken).ConfigureAwait(false);

        // The engine stores the tables of other schemas, but shows them only after their schema exists.
        foreach (var schema in contents.Schemas)
        {
            _ = await session.ExecuteAsync($"CREATE SCHEMA IF NOT EXISTS {NativeNames.Declared(schema)}", cancellationToken).ConfigureAwait(false);
        }

        return rows;
    }

    /// <summary>Creates a database from a folder. A failed import leaves no file behind.</summary>
    /// <param name="path">New database.</param>
    /// <param name="folder">Folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Database.</returns>
    internal static async Task<IDataSession> CreateAsync(string path, string folder, CancellationToken cancellationToken)
    {
        var session = await SourceFactory.OpenDatabaseAsync(path, new Native.NativeOpenOptions { Create = true }, cancellationToken).ConfigureAwait(false);
        try
        {
            _ = await ImportAsync(session, folder, cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            File.Delete(path);
            Native.DatabaseFiles.DeleteStaleLock(path);
            if (Directory.Exists(Native.DatabaseFiles.Log(path)))
            {
                Directory.Delete(Native.DatabaseFiles.Log(path), true);
            }

            throw;
        }
    }

    /// <summary>Checks that a folder is complete and that none of its tables exists.</summary>
    /// <param name="session">Database.</param>
    /// <param name="path">Folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Contents.</returns>
    /// <exception cref="InputException">The import would fail.</exception>
    internal static async Task<FolderContents> CheckAsync(NativeSession session, string path, CancellationToken cancellationToken)
    {
        var contents = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var item in RelationList.ReadAsync(session, null, cancellationToken).ConfigureAwait(false))
        {
            // The tables of attached databases do not collide with those of the folder.
            if (item.Database is null)
            {
                _ = existing.Add(item.Schema is null or NativeNames.DefaultSchema ? item.Name : $"{item.Schema}.{item.Name}");
            }
        }

        var taken = new List<string>(contents.Tables).FindAll(existing.Contains);
        return taken.Count == 0
            ? contents
            : throw new InputException($"{session.Name} already has {StatusText.Count(taken.Count, "table")} of this folder: {string.Join(", ", taken)}. Import the folder into a new database.");
    }

    /// <summary>Runs a statement that may use the files beside a folder.</summary>
    /// <param name="session">Database.</param>
    /// <param name="path">Folder.</param>
    /// <param name="sql">Statement with a place for the name of the folder.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Number of rows.</returns>
    private static async Task<long> RunAsync(NativeSession session, string path, string sql, CancellationToken cancellationToken)
    {
        var place = FolderPlace.Of(path);
        return await session.Store.RunInFolderAsync(place.Parent, string.Format(CultureInfo.InvariantCulture, sql, place.Literal), cancellationToken).ConfigureAwait(false);
    }
}
