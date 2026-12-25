// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Columns whose combined values must differ in every row.</summary>
/// <param name="Columns">Positions of the columns.</param>
/// <param name="Used">Stored values, written by <see cref="Write"/>.</param>
internal sealed record SampleKey(IReadOnlyList<int> Columns, IReadOnlySet<string> Used)
{
    /// <summary>Writes the values of a key.</summary>
    /// <param name="values">Values in the order of the key.</param>
    /// <returns>Text, or null when a value is missing, because such rows never conflict.</returns>
    internal static string? Write(IReadOnlyList<object?> values)
    {
        var parts = new string[values.Count];
        for (var index = 0; index < parts.Length; index++)
        {
            if (values[index] is not { } value)
            {
                return null;
            }

            parts[index] = CellText.Format(value);
        }

        return string.Join('\0', parts);
    }
}
