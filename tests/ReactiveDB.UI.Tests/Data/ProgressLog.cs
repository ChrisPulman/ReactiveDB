// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Keeps every reported value in order.</summary>
internal sealed class ProgressLog : IProgress<long>
{
    /// <summary>Gets the reported values.</summary>
    internal List<long> Values { get; } = [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(long value) => Values.Add(value);
}
