// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>How several files are read as one table.</summary>
internal sealed record GroupOptions
{
    /// <summary>Column that tells which file a row comes from.</summary>
    internal const string FileColumn = "filename";

    /// <summary>Gets the pattern that finds the files, or an empty string when they were chosen one by one.</summary>
    internal string Pattern { get; init; } = string.Empty;

    /// <summary>Gets the full path of the opened directory. Only directories below it become columns.</summary>
    internal string Folder { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether directories such as <c>year=2026</c> become columns.</summary>
    internal bool HasPartitions { get; init; }

    /// <summary>Gets a value indicating whether every row tells which file it comes from.</summary>
    internal bool HasFileColumn { get; init; }

    /// <summary>Gets a value indicating whether SQL names the files one by one, because the pattern also matches files that belong to a lake table.</summary>
    internal bool IsListed { get; init; }

    /// <summary>Writes the options as arguments of a SQL file function.</summary>
    /// <returns>Arguments that each start with a comma.</returns>
    internal string Arguments() => $", union_by_name = true{(HasPartitions ? ", hive_partitioning = true" : string.Empty)}{(HasFileColumn ? $", {FileColumn} = true" : string.Empty)}";
}
