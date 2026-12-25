// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views;

/// <summary>Vector icons drawn with the surrounding text color.</summary>
internal static class Icons
{
    /// <summary>Gets a storage cylinder.</summary>
    internal static Geometry Database { get; } = StreamGeometry.Parse(
        "M12 3C7 3 4 4.6 4 6.5V17.5C4 19.4 7 21 12 21S20 19.4 20 17.5V6.5C20 4.6 17 3 12 3ZM12 8C8.3 8 6 7 6 6.5S8.3 5 12 5 18 6 18 6.5 15.7 8 12 8Z"
        + "M6 9.1C7.4 9.7 9.5 10 12 10S16.6 9.7 18 9.1V12C18 12.5 15.7 13.5 12 13.5S6 12.5 6 12ZM6 14.6C7.4 15.2 9.5 15.5 12 15.5S16.6 15.2 18 14.6V17.5C18 18 15.7 19 12 19S6 18 6 17.5Z");

    /// <summary>Gets a grid.</summary>
    internal static Geometry Table { get; } = StreamGeometry.Parse(
        "M4 4H20V20H4ZM6 6V9H18V6ZM6 11V14H11V11ZM13 11V14H18V11ZM6 16V18H11V16ZM13 16V18H18V16Z");

    /// <summary>Gets an eye.</summary>
    internal static Geometry View { get; } = StreamGeometry.Parse(
        "M12 5C7 5 3 8.5 1.5 12 3 15.5 7 19 12 19S21 15.5 22.5 12C21 8.5 17 5 12 5ZM12 16A4 4 0 1 1 12 8 4 4 0 0 1 12 16Z");

    /// <summary>Gets a single column.</summary>
    internal static Geometry Column { get; } = StreamGeometry.Parse("M9 5H15V19H9ZM11 7V17H13V7Z");

    /// <summary>Gets a folder.</summary>
    internal static Geometry Schema { get; } = StreamGeometry.Parse("M3 5H10L12 7H21V19H3ZM5 9V17H19V9Z");

    /// <summary>Gets a collapsed marker.</summary>
    internal static Geometry Collapsed { get; } = StreamGeometry.Parse("M9 6L15 12 9 18 7.6 16.6 12.2 12 7.6 7.4Z");

    /// <summary>Gets an expanded marker.</summary>
    internal static Geometry Expanded { get; } = StreamGeometry.Parse("M6 9L12 15 18 9 16.6 7.6 12 12.2 7.4 7.6Z");

    /// <summary>Gets a sun.</summary>
    internal static Geometry Light { get; } = StreamGeometry.Parse(
        "M12 8A4 4 0 1 0 12 16 4 4 0 0 0 12 8ZM11 2H13V5H11ZM11 19H13V22H11ZM2 11H5V13H2ZM19 11H22V13H19ZM4.2 5.6L5.6 4.2 7.7 6.3 6.3 7.7Z"
        + "M16.3 17.7L17.7 16.3 19.8 18.4 18.4 19.8ZM4.2 18.4L6.3 16.3 7.7 17.7 5.6 19.8ZM16.3 6.3L18.4 4.2 19.8 5.6 17.7 7.7Z");

    /// <summary>Gets a moon.</summary>
    internal static Geometry Dark { get; } = StreamGeometry.Parse("M20 14.5A8.5 8.5 0 0 1 9.5 4 8.5 8.5 0 1 0 20 14.5Z");

    /// <summary>Gets a monitor.</summary>
    internal static Geometry System { get; } = StreamGeometry.Parse("M3 4H21V17H13V19H16V21H8V19H11V17H3ZM5 6V15H19V6Z");

    /// <summary>Gets a play symbol.</summary>
    internal static Geometry Run { get; } = StreamGeometry.Parse("M7 4L20 12 7 20Z");

    /// <summary>Gets a stop symbol.</summary>
    internal static Geometry Stop { get; } = StreamGeometry.Parse("M6 6H18V18H6Z");

    /// <summary>Gets a cross.</summary>
    internal static Geometry Close { get; } = StreamGeometry.Parse(
        "M6.4 5L12 10.6 17.6 5 19 6.4 13.4 12 19 17.6 17.6 19 12 13.4 6.4 19 5 17.6 10.6 12 5 6.4Z");
}
