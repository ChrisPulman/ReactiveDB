// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Shapes used by charts, profiles, plans and dashboards.</summary>
internal static class ChartIcons
{
    /// <summary>Gets a triangle with an exclamation mark.</summary>
    internal static Geometry Warning { get; } = StreamGeometry.Parse("M12 3L22 20H2ZM12 7L5.4 18H18.6ZM11 10H13V14H11ZM11 15H13V17H11Z");

    /// <summary>Gets a round arrow.</summary>
    internal static Geometry Refresh { get; } = StreamGeometry.Parse("M17.65 6.35A8 8 0 1 0 19.73 14H17.65A6 6 0 1 1 12 6C13.66 6 15.14 6.69 16.22 7.78L13 11H20V4Z");

    /// <summary>Gets two lines in the corner that changes a size.</summary>
    internal static Geometry Grip { get; } = StreamGeometry.Parse("M20 6L21.4 7.4 7.4 21.4 6 20ZM20 13L21.4 14.4 14.4 21.4 13 20Z");

    /// <summary>Gets two lines that meet.</summary>
    internal static Geometry Join { get; } = StreamGeometry.Parse("M4 4H7L13 11H20V13H13L7 20H4V18H6L11.2 12 6 6H4Z");

    /// <summary>Gets lines inside a bracket.</summary>
    internal static Geometry Group { get; } = StreamGeometry.Parse("M4 4H9V6H6V18H9V20H4ZM11 7H20V9H11ZM11 11H20V13H11ZM11 15H20V17H11Z");

    /// <summary>Gets a lamp for advice.</summary>
    internal static Geometry Advice { get; } = StreamGeometry.Parse("M12 3A6 6 0 0 0 8.5 13.9V17H15.5V13.9A6 6 0 0 0 12 3ZM9 18.5H15V21H9Z");
}
