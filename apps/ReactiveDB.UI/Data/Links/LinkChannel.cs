// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Runs operations of a database link one after another. A link has no transactions.</summary>
/// <param name="session">Session of the link.</param>
internal sealed class LinkChannel(LinkSession session) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => false;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var operation in LinkNames.Split(sql))
        {
            yield return await session.RunAsync(operation, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
