// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Answers every script with one row, which can be held back until a check allows it.</summary>
/// <param name="read">Returns the value of the row when a script starts, or null for the script itself.</param>
internal sealed class HeldAnswers(Func<string, string>? read = null)
{
    /// <summary>Lets the rows pass once it is completed.</summary>
    private TaskCompletionSource? _gate;

    /// <summary>Script whose rows always pass, or null.</summary>
    private string? _free;

    /// <summary>Holds the rows of later scripts back.</summary>
    internal void Hold() => _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets the rows pass that are held back.</summary>
    internal void Release()
    {
        _ = _gate?.TrySetResult();
        _gate = null;
    }

    /// <summary>Lets the rows of one script pass, while those of others stay held back.</summary>
    /// <param name="sql">Script.</param>
    internal void Release(string sql) => _free = sql;

    /// <summary>Creates the outcome of a script.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>One result.</returns>
    internal IEnumerable<StatementResult> Answer(string sql)
    {
        var columns = new ColumnNames();
        columns.Set(["script"]);
        return [new(sql, new(columns, ReadAsync(read?.Invoke(sql) ?? sql, sql == _free || _gate is null ? Task.CompletedTask : _gate.Task)), 0)];
    }

    /// <summary>Reads the row of a script.</summary>
    /// <param name="value">Value of the row.</param>
    /// <param name="gate">Completes when the row can pass.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>The row.</returns>
    private static async IAsyncEnumerable<object?[]> ReadAsync(string value, Task gate, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        yield return [value];
    }
}
