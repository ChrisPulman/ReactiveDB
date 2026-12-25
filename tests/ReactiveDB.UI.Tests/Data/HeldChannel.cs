// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Runs the scripts of another channel as soon as a test lets them pass.</summary>
/// <param name="inner">Channel that answers.</param>
/// <param name="pass">Waits while a script is stopped.</param>
internal sealed class HeldChannel(IQueryChannel inner, Func<string, CancellationToken, Task> pass) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => inner.InTransaction;

    /// <inheritdoc/>
    public string? OtherDatabase => inner.OtherDatabase;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await pass(sql, cancellationToken);
        await foreach (var result in inner.ExecuteAsync(sql, options, cancellationToken))
        {
            yield return result;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
