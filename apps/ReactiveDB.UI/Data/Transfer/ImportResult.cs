// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Outcome of an import.</summary>
/// <param name="Stored">Rows that were stored or updated.</param>
/// <param name="Rejected">Rows that were left out because of a problem.</param>
/// <param name="Problems">First problems.</param>
internal sealed record ImportResult(long Stored, long Rejected, IReadOnlyList<ImportProblem> Problems)
{
    /// <summary>Most problems that are listed.</summary>
    internal const int MaximumProblems = 1000;
}
