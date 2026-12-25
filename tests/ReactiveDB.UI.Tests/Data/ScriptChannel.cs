// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Returns prepared outcomes and remembers how it was used.</summary>
/// <param name="answer">Creates the outcomes of a script.</param>
internal sealed class ScriptChannel(Func<string, IEnumerable<StatementResult>> answer) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => false;

    /// <summary>Gets the row limit of each execution.</summary>
    internal List<int> Limits { get; } = [];

    /// <summary>Gets a value indicating whether the owner closed the channel.</summary>
    internal bool IsClosed { get; private set; }

    /// <summary>Gets or sets the failure raised after the prepared outcomes.</summary>
    internal Exception? Failure { get; set; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        IsClosed = true;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Limits.Add(options.RowLimit);
        await Task.Yield();
        foreach (var result in answer(sql))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return result;
        }

        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
