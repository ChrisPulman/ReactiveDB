// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Shell;

/// <summary>Controls result formatting independently of query execution.</summary>
[System.Diagnostics.DebuggerDisplay("{Mode}")]
public sealed record ShellRenderOptions
{
    /// <summary>Gets the output mode.</summary>
    public string Mode { get; init; } = "list";

    /// <summary>Gets whether text headers are written.</summary>
    public bool Headers { get; init; }

    /// <summary>Gets the SQL null marker.</summary>
    public string NullValue { get; init; } = string.Empty;

    /// <summary>Gets the list field separator.</summary>
    public string Separator { get; init; } = "|";

    /// <summary>Gets the record separator.</summary>
    public string RowSeparator { get; init; } = Environment.NewLine;

    /// <summary>Gets the INSERT destination identifier.</summary>
    public string InsertTable { get; init; } = "result";

    /// <summary>Gets optional display widths.</summary>
    public IReadOnlyList<int> Widths { get; init; } = [];

    /// <summary>Gets the display row limit, with zero meaning unlimited.</summary>
    public int MaxRows { get; init; }
}
