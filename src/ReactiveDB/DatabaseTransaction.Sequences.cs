// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages generated identifiers with their consuming statements.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Catalog at the previous flush.</summary>
    private ImmutableDictionary<string, SqlSequence> _sequences;

    /// <summary>Last counter used by a batch, flushed on a counter or statement change.</summary>
    private SqlSequenceCursor? _cursor;

    /// <summary>Gets the latest statement boundary.</summary>
    private ImmutableDictionary<string, SqlSequence> Sequences
    {
        get
        {
            if (_cursor is { } cursor)
            {
                _sequences = _sequences.SetItem(cursor.Name, cursor.Sequence);
                _cursor = null;
            }

            return _sequences;
        }
    }

    /// <summary>Advances a sequence in this transaction.</summary>
    /// <param name="name">SQL sequence identifier.</param>
    /// <returns>Generated integer.</returns>
    public long NextValue(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_cursor is null || !name.Equals(_cursor.Name, StringComparison.OrdinalIgnoreCase))
        {
            _cursor = new(name, Sequences[name]);
        }

        var next = _cursor.Sequence.Next();
        _cursor.Sequence = _cursor.Sequence with { Current = next };
        return next;
    }

    /// <summary>Reads a sequence including earlier allocations in this transaction.</summary>
    /// <param name="name">SQL sequence identifier.</param>
    /// <returns>Last generated integer.</returns>
    /// <exception cref="InvalidOperationException">No value has been generated.</exception>
    public long CurrentValue(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var sequence = _cursor is not null && name.Equals(_cursor.Name, StringComparison.OrdinalIgnoreCase)
            ? _cursor.Sequence
            : _sequences[name];
        return sequence.Current ?? throw new InvalidOperationException($"Sequence '{name}' has no current value.");
    }

    /// <summary>Restores counters when the caller catches a statement error.</summary>
    /// <param name="sql">Write statement.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="cancellationToken">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    internal ValueTask<long> ExecuteCoreAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken)
    {
        var limits = Basis.RandomState.Limits;
        return limits is { QueryMemoryBytes: < long.MaxValue } or { SharedBudget: not null }
            ? ExecuteBudgetedAsync(limits, sql, output, cancellationToken)
            : ExecuteStatementCoreAsync(limits, sql, output, cancellationToken);
    }

    /// <summary>Finishes a sequence query within the current transaction.</summary>
    /// <param name="result">Bound query.</param>
    /// <param name="output">Statement result buffer.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows produced.</returns>
    private static async ValueTask<long> CollectRowsAsync(SqlResult result, List<IReadOnlyDictionary<string, object?>> output, CancellationToken token)
    {
        Dictionary<string, int>? labels = null;
        await using var cursor = result.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            output.Add(SqlQuotedNames.Present(cursor.Current, ref labels));
        }

        return output.Count;
    }

    /// <summary>Shares one account across the operators of a byte-budgeted statement.</summary>
    /// <param name="limits">Captured statement limits.</param>
    /// <param name="sql">Write statement.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> ExecuteBudgetedAsync(
        SqlStatementLimits limits,
        string sql,
        List<IReadOnlyDictionary<string, object?>>? output,
        CancellationToken token)
    {
        using var account = await limits.CreateAccountAsync(token).ConfigureAwait(false);
        using var registration = new SqlStatementLimits.AccountScope(account);
        return await ExecuteStatementCoreAsync(limits, sql, output, token).ConfigureAwait(false);
    }

    /// <summary>Normalizes, binds and executes a transaction statement.</summary>
    /// <param name="limits">Captured statement limits.</param>
    /// <param name="sql">Write statement.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="cancellationToken">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> ExecuteStatementCoreAsync(
        SqlStatementLimits? limits,
        string sql,
        List<IReadOnlyDictionary<string, object?>>? output,
        CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            using var budget = new SqlStatementLimits.Scope(limits);
            if (SqlPermissionContext.Current is null && SqlSession.IsExecute(sql))
            {
                return await Basis.Session.Execute(sql, cancellationToken).ExecutePreparedAsync(this, output, cancellationToken).ConfigureAwait(false);
            }

            var transaction = Started;
            Started = transaction.Statement(sql, SqlSequenceBindings.UsesConnection(sql) ? Basis.RandomState : null);
            try
            {
                if (SqlPermissionContext.Current is null && await Basis.Session.TryApplyQueryVariableAsync(sql, this, cancellationToken).ConfigureAwait(false))
                {
                    return 0;
                }

                var before = Sequences;
                var affected = before.IsEmpty
                    ? await ExecuteStatementAsync(sql, output, cancellationToken).ConfigureAwait(false)
                    : await GuardAsync(before, sql, output, cancellationToken).ConfigureAwait(false);
                Basis.RandomState.ActiveLog?.Completed(Started, SqlDiagnosticLog.TransactionComponent, "statement");
                return affected;
            }
            catch (Exception error)
            {
                Basis.RandomState.ActiveLog?.Failed(Started, SqlDiagnosticLog.TransactionComponent, error);
                throw;
            }
            finally
            {
                Started = transaction;
            }
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original, sql);
            throw;
        }
    }

    /// <summary>Binds a WITH prefix once before dispatching the outer operation.</summary>
    /// <param name="sql">Complete statement.</param>
    /// <param name="output">Optional result buffer.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of affected rows.</returns>
    /// <exception cref="FormatException">The body is not a row mutation or returning sequence query.</exception>
    private async ValueTask<long> ExecuteWithAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        var scope = WriteScope(sql, token);
        try
        {
            var body = scope.OpenWrite();
            if (SqlPermissionContext.Current is null && output is not null && SqlSequenceQuery.IsSelection(body))
            {
                return scope.HasSequences
                    ? await CollectRowsAsync(scope.Input(body), output, token).ConfigureAwait(false)
                    : throw new FormatException("Use QuerySql for ordinary queries.");
            }

            var command = SqlCommand.Parse(body, output is not null);
            if (!command.Groups["mutation"].Success)
            {
                throw new FormatException("Expected a row mutation after WITH.");
            }

            var name = command.Groups[SqlCommand.TableGroup].Value;
            AuthorizeMutation(command, name);
            var destination = Writable(name);
            return await destination.ExecuteAsync(command, new(this, scope), output, token).ConfigureAwait(false);
        }
        finally
        {
            await scope.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Materializes a counter query before committing the transaction.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows produced.</returns>
    /// <exception cref="FormatException">The query has no sequence operations.</exception>
    private async ValueTask<long> CollectSequenceAsync(string sql, List<IReadOnlyDictionary<string, object?>> output, CancellationToken token)
    {
        if (SqlSequenceQuery.Evaluate(sql, Sequences, this, token) is { } scalar)
        {
            output.Add(scalar);
            return 1;
        }

        var bindings = SqlSequenceBindings.Bind(sql, Sequences, this) ?? throw new FormatException("Use QuerySql for ordinary queries.");
        var capture = Basis.Extensions?.CaptureStatement();
        var result = CatalogQuery.Execute(sql, new(CaptureSource(capture), 0, Started, Basis.RandomState, capture?.Bindings), token, bindings);
        return await CollectRowsAsync(result, output, token).ConfigureAwait(false);
    }

    /// <summary>Runs a statement with sequence rollback.</summary>
    /// <param name="before">Previous values.</param>
    /// <param name="sql">Write statement.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> GuardAsync(ImmutableDictionary<string, SqlSequence> before, string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        try
        {
            return await ExecuteStatementAsync(sql, output, token).ConfigureAwait(false);
        }
        catch
        {
            _cursor = null;
            _sequences = before;
            throw;
        }
    }

    /// <summary>Validates sequence references before publishing a table definition.</summary>
    /// <param name="table">Created or altered table.</param>
    private void ValidateDefaults(SqlTable table)
    {
        foreach (var column in table.Layout.Columns)
        {
            if (column.DefaultValue is SqlSequenceCall next)
            {
                _ = Sequences[next.Name];
            }
        }
    }

    /// <summary>Applies sequence DDL while protecting dependent defaults.</summary>
    /// <param name="name">Sequence name.</param>
    /// <param name="groups">Parsed statement.</param>
    /// <exception cref="InvalidOperationException">Name or dependency conflict.</exception>
    /// <exception cref="KeyNotFoundException">Unknown sequence.</exception>
    /// <exception cref="FormatException">Contradictory creation options.</exception>
    private void ChangeSequence(string name, GroupCollection groups)
    {
        if (groups["drop"].Success)
        {
            RequireUnused(name);
            var remaining = _sequences.Remove(name);
            if (ReferenceEquals(remaining, _sequences) && !groups[Optional].Success)
            {
                throw new KeyNotFoundException(name);
            }

            _sequences = remaining;
            return;
        }

        if (SqlQuotedNames.IsEncoded(name))
        {
            throw new FormatException("Sequence names must be ordinary words.");
        }

        var sequence = SqlSequence.Parse(groups["options"].Value);
        var replace = groups["replace"].Success;
        if (replace && groups[Preserve].Success)
        {
            throw new FormatException("Cannot combine OR REPLACE and IF NOT EXISTS.");
        }

        if (_sequences.ContainsKey(name))
        {
            if (groups[Preserve].Success)
            {
                return;
            }

            if (!replace)
            {
                throw new InvalidOperationException($"Sequence '{name}' already exists.");
            }

            RequireUnused(name);
        }

        _sequences = _sequences.SetItem(name, sequence);
    }

    /// <summary>Checks the current catalog for live references.</summary>
    /// <param name="name">Counter to drop or replace.</param>
    /// <exception cref="InvalidOperationException">A column depends on the counter.</exception>
    private void RequireUnused(string name)
    {
        foreach (var entry in _originals.SetItems(_writes).Values)
        {
            if (entry is SqlTable table)
            {
                foreach (var column in table.Layout.Columns)
                {
                    if (column.DefaultValue is SqlSequenceCall next && name.Equals(next.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Column '{SqlQuotedNames.Decode(column.Name)}' depends on sequence '{name}'.");
                    }
                }
            }
        }
    }
}
