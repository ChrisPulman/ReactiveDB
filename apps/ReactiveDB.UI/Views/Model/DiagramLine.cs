// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Views.Model;

/// <summary>A reference in a diagram.</summary>
internal sealed class DiagramLine
{
    /// <summary>Space around the boxes in which a line can run.</summary>
    private const double Margin = 80;

    /// <summary>Distance between the ends of optional and required references to the same column.</summary>
    private const double MixedShift = 5;

    /// <summary>Initializes a new instance of the <see cref="DiagramLine"/> class.</summary>
    /// <param name="link">Reference.</param>
    /// <param name="from">Referring table.</param>
    /// <param name="to">Referenced table.</param>
    internal DiagramLine(ModelLink link, DiagramBox from, DiagramBox to)
    {
        Link = link;
        From = from;
        To = to;
        IsUnique = Matches(from.Model.Keys, link.Key.Columns);
        IsOptional = IsNullable(from.Model, link.Key.Columns);
    }

    /// <summary>Gets the reference.</summary>
    internal ModelLink Link { get; }

    /// <summary>Gets the referring table.</summary>
    internal DiagramBox From { get; }

    /// <summary>Gets the referenced table.</summary>
    internal DiagramBox To { get; }

    /// <summary>Gets a value indicating whether at most one row refers to each row.</summary>
    internal bool IsUnique { get; }

    /// <summary>Gets a value indicating whether a row can refer to nothing.</summary>
    internal bool IsOptional { get; }

    /// <summary>Gets or sets a value indicating whether optional and required references end at the same column, so that their marks need places of their own.</summary>
    internal bool IsMixed { get; set; }

    /// <summary>Gets the area that contains the line.</summary>
    internal Rect Area => From.Bounds.Union(To.Bounds).Inflate(Margin);

    /// <summary>Gets the first referenced column, or an empty string.</summary>
    internal string Target => Link.Key.TargetColumns is [var target, ..] ? target : string.Empty;

    /// <summary>Gets the distance between the end of the line and the center of the referenced column.</summary>
    private double Shift => (IsMixed, IsOptional) switch
    {
        (false, _) => 0,
        (true, true) => MixedShift,
        _ => -MixedShift,
    };

    /// <summary>Calculates the course of the line.</summary>
    /// <returns>The course at the present place of the boxes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal DiagramRoute Route() => DiagramRoute.Create(
        this,
        From.Anchor(Link.Key.Columns is [var column, ..] ? column : string.Empty),
        To.Anchor(Target) + Shift);

    /// <summary>Reports whether columns form a complete key.</summary>
    /// <param name="keys">Keys of the referring table.</param>
    /// <param name="columns">Referring columns.</param>
    /// <returns>Whether their values are unique.</returns>
    private static bool Matches(IReadOnlyList<KeyModel> keys, IReadOnlyList<string> columns)
    {
        foreach (var key in keys)
        {
            if (key.Columns.Count == columns.Count && Contains(columns, key.Columns))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a list contains every name of another one.</summary>
    /// <param name="names">Names to search.</param>
    /// <param name="wanted">Names to find.</param>
    /// <returns>Whether all were found.</returns>
    private static bool Contains(IReadOnlyList<string> names, IReadOnlyList<string> wanted)
    {
        foreach (var name in wanted)
        {
            if (!NameList.Contains(names, name))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether a referring column accepts missing values.</summary>
    /// <param name="table">Referring table.</param>
    /// <param name="columns">Referring columns.</param>
    /// <returns>Whether the reference can be empty.</returns>
    private static bool IsNullable(TableModel table, IReadOnlyList<string> columns)
    {
        foreach (var column in columns)
        {
            if (table.Column(column) is { Required: false })
            {
                return true;
            }
        }

        return false;
    }
}
