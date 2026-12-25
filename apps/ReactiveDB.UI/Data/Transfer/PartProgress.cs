// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Shows the progress of one part as a share of the whole work.</summary>
/// <param name="target">Receives the progress.</param>
/// <param name="name">Name of the part.</param>
/// <param name="index">Position of the part.</param>
/// <param name="count">Number of parts.</param>
internal sealed class PartProgress(IProgress<WorkProgress> target, string name, int index, int count) : IProgress<WorkProgress>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(WorkProgress value) =>
        target.Report(new($"{name} ({index + 1:N0} of {count:N0}), {value.Text}", (index + Math.Clamp(value.Fraction ?? 0, 0, 1)) / count));
}
