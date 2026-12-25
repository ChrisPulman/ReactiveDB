// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>The private execution scope of one editor. It lets the engine read the tables of other sources.</summary>
/// <param name="hub">Combined sources.</param>
/// <param name="inner">Channel of the engine.</param>
internal sealed class HubChannel(HubSession hub, IQueryChannel inner) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => inner.InTransaction;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var statements = SqlScript.Split(sql);
        var bound = new string[statements.Count];
        var scans = hub.BeginScans();
        var isComplete = false;
        try
        {
            for (var index = 0; index < bound.Length; index++)
            {
                bound[index] = scans.Bind(statements[index], options);
            }

            // Each separator starts a new line because a statement can end with a comment.
            var position = 0;
            await foreach (var result in inner.ExecuteAsync(string.Join("\n;\n", bound), options, cancellationToken).ConfigureAwait(false))
            {
                var isKnown = position < bound.Length && result.Sql == bound[position];
                yield return result with { Sql = isKnown ? statements[position] : result.Sql, Rows = result.Rows is null ? null : scans.Follow(result.Rows) };
                position++;
            }

            isComplete = true;
        }
        finally
        {
            if (isComplete)
            {
                scans.Complete();
            }
            else
            {
                scans.End();
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
