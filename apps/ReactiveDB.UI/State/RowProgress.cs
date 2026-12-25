// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Turns row counts from the data layer into progress for the interface.</summary>
/// <param name="target">Receives the progress.</param>
/// <param name="total">Expected rows, or null when unknown.</param>
internal sealed class RowProgress(IProgress<WorkProgress> target, long? total = null) : IProgress<long>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(long value) => target.Report(WorkProgress.Rows(value, total));
}
