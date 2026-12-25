// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Forwards progress on the calling thread.</summary>
/// <param name="report">Receives the count.</param>
internal sealed class ActionProgress(Action<long> report) : IProgress<long>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(long value) => report(value);
}
