// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Columns that cannot be read before a test allows it. A worker that needs them waits.</summary>
/// <param name="columns">Columns.</param>
/// <param name="release">Lets the worker continue.</param>
internal sealed class HeldColumns(IReadOnlyList<ColumnModel> columns, ManualResetEventSlim release) : IReadOnlyList<ColumnModel>
{
    /// <inheritdoc/>
    public int Count => Read().Count;

    /// <inheritdoc/>
    public ColumnModel this[int index] => Read()[index];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IEnumerator<ColumnModel> GetEnumerator() => Read().GetEnumerator();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Waits for the test.</summary>
    /// <returns>The columns.</returns>
    private IReadOnlyList<ColumnModel> Read()
    {
        release.Wait(CancellationToken.None);
        return columns;
    }
}
