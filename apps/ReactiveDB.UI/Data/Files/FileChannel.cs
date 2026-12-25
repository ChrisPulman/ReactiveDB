// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Runs scripts over data files. The engine runs every statement except queries of files that the application decodes.</summary>
/// <param name="engine">Private channel of the in-memory database.</param>
/// <param name="catalog">Discovered files.</param>
internal sealed class FileChannel(IQueryChannel engine, FileCatalog catalog) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => engine.InTransaction;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pending = new List<string>();
        foreach (var statement in SqlScript.Split(sql))
        {
            if (Source(statement) is not { } relation)
            {
                pending.Add(statement);
                continue;
            }

            await foreach (var result in RunAsync(pending, options, cancellationToken).ConfigureAwait(false))
            {
                yield return result;
            }

            pending.Clear();
            yield return await QueryAsync(statement, relation, options, cancellationToken).ConfigureAwait(false);
        }

        await foreach (var result in RunAsync(pending, options, cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => engine.DisposeAsync();

    /// <summary>Queries a file that the application decodes.</summary>
    /// <param name="sql">One query.</param>
    /// <param name="relation">Its only source.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Its rows.</returns>
    private static async ValueTask<StatementResult> QueryAsync(string sql, FileRelation relation, ExecutionOptions options, CancellationToken cancellationToken)
    {
        var complete = RowLimit.Apply(SqlMarkers.Inline(sql, options.Parameters), options.RowLimit);
        return NativeRows.Create(sql, await relation.QueryAsync(complete, cancellationToken).ConfigureAwait(false), cancellationToken);
    }

    /// <summary>Runs consecutive statements through the engine, which keeps a transaction in them together.</summary>
    /// <param name="statements">Statements.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statements.</param>
    /// <returns>Outcomes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<StatementResult> RunAsync(List<string> statements, ExecutionOptions options, CancellationToken cancellationToken) =>
        statements.Count == 0 ? AsyncEnumerable.Empty<StatementResult>() : engine.ExecuteAsync(string.Join(";\n", statements), options, cancellationToken);

    /// <summary>Finds the decoded file that a query reads.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The file, or null when the engine must run the statement.</returns>
    /// <exception cref="NotSupportedException">The query combines a decoded file with something else.</exception>
    private FileRelation? Source(string sql)
    {
        FileRelation? decoded = null;
        var sources = 0;
        var isSource = false;
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            if (isSource)
            {
                sources++;
                decoded ??= catalog.FindDecoded(words.Current);
            }

            isSource = words.Current.Equals("FROM", StringComparison.OrdinalIgnoreCase) || words.Current.Equals("JOIN", StringComparison.OrdinalIgnoreCase);
        }

        if (decoded is null)
        {
            return null;
        }

        var isQuery = sources == 1 && SqlScript.Classify(sql) is StatementKind.Query && NativeStatement.StartsWith(sql, "SELECT");
        return isQuery
            ? decoded
            : throw new NotSupportedException($"'{decoded.Source}' can only be read by a SELECT of its own. To join it with other data, choose \"Combine sources…\" in the Open menu.");
    }
}
