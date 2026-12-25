// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Design;

/// <summary>Divides the width of a line between its places.</summary>
internal static class DesignWidths
{
    /// <summary>Space between two places.</summary>
    internal const double Gap = 6;

    /// <summary>Width of a place with one icon.</summary>
    private const double IconWidth = 34;

    /// <summary>Width of a place with one check box.</summary>
    private const double CheckWidth = 72;

    /// <summary>Smallest line that shows whether a value is needed.</summary>
    private const double SmallWidth = 460;

    /// <summary>Smallest line that shows default values.</summary>
    private const double MediumWidth = 620;

    /// <summary>Smallest line that shows unique columns.</summary>
    private const double LargeWidth = 820;

    /// <summary>Smallest line that shows descriptions.</summary>
    private const double HugeWidth = 1000;

    /// <summary>Share of a description compared to a name.</summary>
    private const double CommentShare = 1.6;

    /// <summary>Places that every line has.</summary>
    private const DesignCell Always = DesignCell.Key | DesignCell.Name | DesignCell.Type | DesignCell.More;

    /// <summary>Chooses the places that fit into a line. The menu of the line has the other ones.</summary>
    /// <param name="width">Width of the line.</param>
    /// <param name="hasComments">Whether the source has descriptions.</param>
    /// <returns>The places.</returns>
    internal static DesignCell Visible(double width, bool hasComments) =>
        Always
        | (width >= SmallWidth ? DesignCell.Required : DesignCell.None)
        | (width >= MediumWidth ? DesignCell.Default : DesignCell.None)
        | (width >= LargeWidth ? DesignCell.Unique : DesignCell.None)
        | (width >= HugeWidth && hasComments ? DesignCell.Comment : DesignCell.None);

    /// <summary>Gets the width of a place.</summary>
    /// <param name="cell">Place.</param>
    /// <param name="visible">Places of the line.</param>
    /// <param name="width">Width of the line.</param>
    /// <returns>The width.</returns>
    internal static double Of(DesignCell cell, DesignCell visible, double width)
    {
        if (Fixed(cell) is > 0 and var known)
        {
            return known;
        }

        var free = width + Gap;
        var shares = 0D;
        for (var other = DesignCell.Key; other <= DesignCell.More; other = (DesignCell)((int)other << 1))
        {
            if ((visible & other) == 0)
            {
                continue;
            }

            free -= Fixed(other) + Gap;
            shares += Share(other);
        }

        return Math.Max(0, free * Share(cell) / shares);
    }

    /// <summary>Gets the width of a place that does not grow.</summary>
    /// <param name="cell">Place.</param>
    /// <returns>The width, or zero when it grows.</returns>
    private static double Fixed(DesignCell cell) => cell switch
    {
        DesignCell.Key or DesignCell.More => IconWidth,
        DesignCell.Required or DesignCell.Unique => CheckWidth,
        _ => 0,
    };

    /// <summary>Gets the share of the free width.</summary>
    /// <param name="cell">Place.</param>
    /// <returns>The share.</returns>
    private static double Share(DesignCell cell) => cell switch
    {
        DesignCell.Comment => CommentShare,
        _ when Fixed(cell) > 0 => 0,
        _ => 1,
    };
}
