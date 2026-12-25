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

    /// <summary>Gets a key.</summary>
    internal static Geometry Key { get; } = StreamGeometry.Parse(
        "M8 7A5 5 0 1 0 12.6 14H15V17H18V14H21V10H12.6A5 5 0 0 0 8 7ZM8 10A2 2 0 1 1 8 14 2 2 0 0 1 8 10Z");

    /// <summary>Gets two linked boxes.</summary>
    internal static Geometry ForeignKey { get; } = StreamGeometry.Parse("M3 4H11V10H8V14H13V11H21V20H13V16H6V10H3ZM5 6V8H9V6ZM15 13V18H19V13Z");

    /// <summary>Gets a check mark in a box.</summary>
    internal static Geometry Check { get; } = StreamGeometry.Parse("M4 4H20V20H4ZM6 6V18H18V6ZM8.4 11.2L11 13.8 15.8 9 17.2 10.4 11 16.6 7 12.6Z");

    /// <summary>Gets a sorted list.</summary>
    internal static Geometry Index { get; } = StreamGeometry.Parse("M4 5H20V7H4ZM4 9H16V11H4ZM4 13H12V15H4ZM4 17H9V19H4Z");

    /// <summary>Gets a lightning bolt.</summary>
    internal static Geometry Trigger { get; } = StreamGeometry.Parse("M13 2L5 13H10.5L9 22 19 10H13Z");

    /// <summary>Gets ascending steps.</summary>
    internal static Geometry Sequence { get; } = StreamGeometry.Parse("M4 15H8V20H4ZM10 10H14V20H10ZM16 5H20V20H16Z");

    /// <summary>Gets a pair of brackets around a line.</summary>
    internal static Geometry Routine { get; } = StreamGeometry.Parse(
        "M8 4V6C6.7 6 6.5 6.8 6.5 8.5S6 11.4 4.9 12C6 12.6 6.5 13.8 6.5 15.5S6.7 18 8 18V20C5.2 20 4.5 18.3 4.5 15.8 4.5 13.8 4.2 13 3 13V11C4.2 11 4.5 10.2 4.5 8.2 4.5 5.7 5.2 4 8 4Z"
        + "M16 4C18.8 4 19.5 5.7 19.5 8.2 19.5 10.2 19.8 11 21 11V13C19.8 13 19.5 13.8 19.5 15.8 19.5 18.3 18.8 20 16 20V18C17.3 18 17.5 17.2 17.5 15.5S18 12.6 19.1 12"
        + "C18 11.4 17.5 10.2 17.5 8.5S17.3 6 16 6ZM9 11H15V13H9Z");

    /// <summary>Gets a plug.</summary>
    internal static Geometry Operation { get; } = StreamGeometry.Parse("M8 2H10V7H14V2H16V7H18V11C18 14 16 16.3 13 16.9V22H11V16.9C8 16.3 6 14 6 11V7H8Z");

    /// <summary>Gets two servers.</summary>
    internal static Geometry Server { get; } = StreamGeometry.Parse("M3 4H21V11H3ZM5 6V9H19V6ZM6 7H8V8H6ZM3 13H21V20H3ZM5 15V18H19V15ZM6 16H8V17H6Z");

    /// <summary>Gets a padlock.</summary>
    internal static Geometry Lock { get; } = StreamGeometry.Parse("M7 10V8A5 5 0 0 1 17 8V10H19V21H5V10ZM9 10H15V8A3 3 0 0 0 9 8Z");

    /// <summary>Gets a magnifying glass.</summary>
    internal static Geometry Search { get; } = StreamGeometry.Parse(
        "M10 3A7 7 0 1 0 14.2 15.6L19.6 21 21 19.6 15.6 14.2A7 7 0 0 0 10 3ZM10 5A5 5 0 1 1 10 15 5 5 0 0 1 10 5Z");

    /// <summary>Gets three dots.</summary>
    internal static Geometry More { get; } = StreamGeometry.Parse(
        "M5 10A2 2 0 1 0 5 14 2 2 0 0 0 5 10ZM12 10A2 2 0 1 0 12 14 2 2 0 0 0 12 10ZM19 10A2 2 0 1 0 19 14 2 2 0 0 0 19 10Z");

    /// <summary>Gets a window with a side panel.</summary>
    internal static Geometry Panel { get; } = StreamGeometry.Parse("M3 4H21V20H3ZM10 6V18H19V6ZM5 7H8V9H5ZM5 11H8V13H5Z");

    /// <summary>Gets a gear.</summary>
    internal static Geometry Settings { get; } = StreamGeometry.Parse(
        "M10.6 2H13.4L14 4.7 16.1 5.6 18.4 4.1 20.4 6.1 18.9 8.4 19.8 10.5 22.5 11.1V13.9L19.8 14.5 18.9 16.6 20.4 18.9 18.4 20.9 16.1 19.4 14 20.3 13.4 23H10.6L10 20.3 7.9 19.4 5.6 20.9 "
        + "3.6 18.9 5.1 16.6 4.2 14.5 1.5 13.9V11.1L4.2 10.5 5.1 8.4 3.6 6.1 5.6 4.1 7.9 5.6 10 4.7ZM12 8.8A3.7 3.7 0 1 0 12 16.2 3.7 3.7 0 0 0 12 8.8Z");

    /// <summary>Gets an upward arrow.</summary>
    internal static Geometry Up { get; } = StreamGeometry.Parse("M12 5L19 12 17.6 13.4 13 8.8V19H11V8.8L6.4 13.4 5 12Z");

    /// <summary>Gets a downward arrow.</summary>
    internal static Geometry Down { get; } = StreamGeometry.Parse("M12 19L5 12 6.4 10.6 11 15.2V5H13V15.2L17.6 10.6 19 12Z");

    /// <summary>Gets a document.</summary>
    internal static Geometry Page { get; } = StreamGeometry.Parse("M5 3H14L19 8V21H5ZM7 5V19H17V9H13V5Z");

    /// <summary>Gets a clock.</summary>
    internal static Geometry Recent { get; } = StreamGeometry.Parse("M12 3A9 9 0 1 0 12 21 9 9 0 0 0 12 3ZM12 5A7 7 0 1 1 12 19 7 7 0 0 1 12 5ZM11 7H13V11.6L16.2 14.8 14.8 16.2 11 12.4Z");

    /// <summary>Gets a command prompt.</summary>
    internal static Geometry Command { get; } = StreamGeometry.Parse("M4 6.4L5.4 5 12.4 12 5.4 19 4 17.6 9.6 12ZM12 17H20V19H12Z");
}
