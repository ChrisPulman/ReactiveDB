// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Progress and result of a comparison.</summary>
/// <param name="Left">Rows read from the left relation.</param>
/// <param name="Right">Rows read from the right relation.</param>
/// <param name="Added">Rows that only the right relation has.</param>
/// <param name="Removed">Rows that only the left relation has.</param>
/// <param name="Changed">Rows with different values.</param>
internal readonly record struct CompareCounts(long Left, long Right, long Added, long Removed, long Changed)
{
    /// <summary>Gets the number of equal rows.</summary>
    internal long Same => Left - Removed - Changed;

    /// <summary>Counts a difference.</summary>
    /// <param name="kind">Kind of difference.</param>
    /// <returns>The new numbers.</returns>
    internal CompareCounts Add(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Added => this with { Added = Added + 1 },
        DifferenceKind.Removed => this with { Removed = Removed + 1 },
        _ => this with { Changed = Changed + 1 },
    };
}
