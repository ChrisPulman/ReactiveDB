// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.UI.Tests.Data.Results;

/// <summary>A list whose elements cannot be read.</summary>
internal sealed class BrokenList : IReadOnlyList<object?>
{
    /// <inheritdoc/>
    public int Count => 1;

    /// <inheritdoc/>
    public object this[int index] => throw new NotSupportedException();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IEnumerator<object?> GetEnumerator() => throw new NotSupportedException();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
