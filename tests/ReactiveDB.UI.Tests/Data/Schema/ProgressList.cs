// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Records progress at once, unlike <see cref="Progress{T}"/>.</summary>
internal sealed class ProgressList : IProgress<long>
{
    /// <summary>Gets the reported numbers.</summary>
    internal List<long> Reports { get; } = [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(long value) => Reports.Add(value);
}
