// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>What a script contains.</summary>
/// <param name="Target">Dialect of the script.</param>
/// <param name="TargetName">Product that runs it.</param>
internal sealed record ScriptOptions(ISqlDialect Target, string TargetName)
{
    /// <summary>Gets a value indicating whether existing entries are removed first.</summary>
    internal bool HasDrops { get; init; }

    /// <summary>Gets a value indicating whether the rows are added.</summary>
    internal bool HasRows { get; init; }

    /// <summary>Gets the most rows of each table, or null for all.</summary>
    internal long? RowLimit { get; init; }
}
