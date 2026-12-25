// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Shows the rows of a comparison as progress.</summary>
/// <param name="target">Receives the progress.</param>
/// <param name="total">Rows of both sides, or null.</param>
internal sealed class CountProgress(IProgress<WorkProgress> target, long? total) : IProgress<CompareCounts>
{
    /// <inheritdoc/>
    public void Report(CompareCounts value)
    {
        var read = value.Left + value.Right;
        target.Report(new($"{StatusText.Rows(read)}, {StatusText.Count(value.Added + value.Removed + value.Changed, "difference")}", total is > 0 ? Math.Min(1, (double)read / total.Value) : null));
    }
}
