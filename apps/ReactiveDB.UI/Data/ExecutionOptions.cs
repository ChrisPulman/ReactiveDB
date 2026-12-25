// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Settings for one script execution.</summary>
/// <param name="RowLimit">Rows the caller will keep from each result, or zero for all. Sources can use it to stop early.</param>
/// <param name="Parameters">Values for named markers, or null.</param>
internal sealed record ExecutionOptions(int RowLimit = 0, IReadOnlyDictionary<string, object?>? Parameters = null)
{
    /// <summary>Gets options that read every row without parameters.</summary>
    internal static ExecutionOptions Everything { get; } = new();
}
