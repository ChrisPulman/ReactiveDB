// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Row of a list of differences.</summary>
/// <param name="difference">Difference.</param>
/// <param name="name">Shown name of the table or view.</param>
internal sealed class DifferenceRow(StructureDifference difference, string name)
{
    /// <summary>Most sentences that a row shows.</summary>
    private const int MostDetails = 12;

    /// <summary>Gets the difference.</summary>
    internal StructureDifference Difference { get; } = difference;

    /// <summary>Gets or sets a value indicating whether the difference is removed by the script. Nothing is deleted unless someone chooses it.</summary>
    internal bool IsChosen { get; set; } = difference is { CanChange: true, Kind: not DifferenceKind.Extra };

    /// <summary>Gets the name of the table or view, with its schema when several schemas are compared.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the kind of difference in a few words.</summary>
    internal string State { get; } = difference.Kind switch
    {
        DifferenceKind.Missing => "Missing",
        DifferenceKind.Extra => "Only here",
        DifferenceKind.Changed when difference.Details.Count > 0 => Counts.Of(difference.Details.Count, "difference"),
        DifferenceKind.Changed => "Different",
        _ => "Same",
    };

    /// <summary>Gets what differs.</summary>
    internal string Details { get; } = Describe(difference);

    /// <summary>Gets a spoken description.</summary>
    internal string Description => $"{Name}, {State}, {(Difference.Problem.Length == 0 ? Details : Difference.Problem)}{(IsChosen ? ", chosen" : null)}";

    /// <summary>Joins the sentences.</summary>
    /// <param name="difference">Difference.</param>
    /// <returns>One line for each sentence.</returns>
    private static string Describe(StructureDifference difference)
    {
        List<string> lines = [.. difference.Details, .. difference.Notes];
        if (lines.Count > MostDetails)
        {
            var others = lines.Count - MostDetails;
            lines.RemoveRange(MostDetails, others);
            lines.Add($"And {others:N0} more");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
