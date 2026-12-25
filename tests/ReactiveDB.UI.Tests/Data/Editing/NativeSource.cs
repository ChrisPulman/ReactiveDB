// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>An empty ReactiveDB database in memory or in a temporary file.</summary>
internal sealed class NativeSource : IAsyncDisposable
{
    /// <summary>Directory of the file.</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Database in memory, used when there is no file.</summary>
    private readonly Database _memory = new();

    /// <summary>Open file, or null.</summary>
    private DatabaseFile? _file;

    /// <summary>Gets the current state.</summary>
    internal DatabaseSnapshot Current => _file?.Current ?? _memory.Current;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_file is not null)
        {
            await _file.DisposeAsync();
        }

        _directory.Dispose();
    }

    /// <summary>Opens an empty database.</summary>
    /// <param name="onDisk">Whether to use a file.</param>
    /// <param name="sql">Statements that create its content, separated by semicolons.</param>
    /// <returns>The source.</returns>
    internal static async Task<NativeSource> OpenAsync(bool onDisk, string sql)
    {
        var source = new NativeSource();
        if (onDisk)
        {
            source._file = await DatabaseFile.OpenAsync(source._directory.File("test.dbrx"), new(), CancellationToken.None);
        }

        foreach (var statement in SqlScript.Split(sql))
        {
            _ = await source.ExecuteAsync(statement);
        }

        return source;
    }

    /// <summary>Runs a query on a snapshot and joins its values.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<string> TextAsync(DatabaseSnapshot snapshot, string sql) =>
        SessionReader.TextAsync(ResultSet.FromNamed(snapshot.QuerySql(sql, CancellationToken.None), CancellationToken.None).Rows);

    /// <summary>Runs one statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Affected rows.</returns>
    internal ValueTask<long> ExecuteAsync(string sql) =>
        _file?.ExecuteSqlAsync(sql, CancellationToken.None) ?? _memory.ExecuteSqlAsync(sql, CancellationToken.None);

    /// <summary>Runs one transaction.</summary>
    /// <param name="write">Changes to stage.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    internal ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        _file?.WriteAsync(write, cancellationToken) ?? _memory.WriteAsync(write, cancellationToken);

    /// <summary>Runs a query and joins its values.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<string> TextAsync(string sql) => TextAsync(Current, sql);
}
