// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Everything that the page of a file tells about it apart from its rows.</summary>
/// <param name="Facts">Names and values of the overview.</param>
/// <param name="Lists">Further lists.</param>
internal sealed record FileReport(IReadOnlyList<(string Name, object? Value)> Facts, IReadOnlyList<FileList> Lists)
{
    /// <summary>Title of the first list.</summary>
    internal const string OverviewTitle = "Overview";

    /// <summary>Gets every list, the overview first.</summary>
    internal FileList[] All { get; } = [Overview(Facts), .. Lists];

    /// <summary>Writes the facts as a list.</summary>
    /// <param name="facts">Names and values.</param>
    /// <returns>The list without empty values.</returns>
    private static FileList Overview(IReadOnlyList<(string Name, object? Value)> facts)
    {
        var rows = new List<object?[]>(facts.Count);
        foreach (var (name, value) in facts)
        {
            if (value is not (null or ""))
            {
                rows.Add([name, Text(value)]);
            }
        }

        return new(OverviewTitle, ["Property", "Value"], [.. rows]);
    }

    /// <summary>Writes a value for people, because one column holds values of every kind.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text. Times end with their seconds.</returns>
    private static string Text(object value) => value switch
    {
        long number => number.ToString("N0", CultureInfo.CurrentCulture),
        DateTime time => CellText.Format(time.AddTicks(-(time.Ticks % TimeSpan.TicksPerSecond))),
        _ => CellText.Format(value),
    };
}
