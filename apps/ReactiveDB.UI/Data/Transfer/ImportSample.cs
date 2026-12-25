// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>The first rows of an import as they will be stored.</summary>
/// <param name="Columns">Destination columns.</param>
/// <param name="Rows">Converted values, and the original text of values that do not fit.</param>
/// <param name="Invalid">Whether each value does not fit.</param>
/// <param name="Problems">Rows with a problem.</param>
/// <param name="First">First problem, or null.</param>
internal sealed record ImportSample(string[] Columns, object?[][] Rows, bool[][] Invalid, int Problems, ImportProblem? First)
{
    /// <summary>Rows shown in the preview.</summary>
    internal const int ShownRows = 50;

    /// <summary>Gets the number of converted rows.</summary>
    internal int Examined { get; init; }

    /// <summary>Converts the first rows.</summary>
    /// <param name="plan">Import.</param>
    /// <returns>Preview. The problems of all sampled rows are counted.</returns>
    internal static ImportSample Create(ImportPlan plan)
    {
        var converter = new RowConverter(plan);
        var names = converter.Names;
        var sample = plan.Rows.Sample;
        var rows = new object?[Math.Min(sample.Count, ShownRows)][];
        var invalid = new bool[rows.Length][];
        var problems = new List<ImportProblem>();
        var values = new object?[names.Length];
        for (var index = 0; index < sample.Count; index++)
        {
            if (converter.Convert(sample[index], values) is { } problem)
            {
                problems.Add(problem);
            }

            if (index < rows.Length)
            {
                (rows[index], invalid[index]) = Show(converter, sample[index], names.Length);
            }
        }

        return new(names, rows, invalid, problems.Count, problems.Count == 0 ? null : problems[0]) { Examined = sample.Count };
    }

    /// <summary>Converts the values of one row.</summary>
    /// <param name="converter">Conversion.</param>
    /// <param name="row">Row.</param>
    /// <param name="width">Number of columns.</param>
    /// <returns>Values and their marks.</returns>
    private static (object?[] Values, bool[] Invalid) Show(RowConverter converter, in RawRow row, int width)
    {
        var values = new object?[width];
        var invalid = new bool[width];
        for (var column = 0; column < width; column++)
        {
            var parsed = converter.Cell(row, column);
            invalid[column] = row.Problem is not null || !parsed.IsValid;
            values[column] = parsed.IsValid ? parsed.Value : converter.Original(row, column);
        }

        return (values, invalid);
    }
}
