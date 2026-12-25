// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Icons of the table designer.</summary>
internal static class DesignIcons
{
    /// <summary>Gets the icon for undoing a change.</summary>
    internal static Geometry Undo { get; } = StreamGeometry.Parse("M8 4L9.4 5.4 6.8 8H14A6 6 0 0 1 14 20H7V18H14A4 4 0 0 0 14 10H6.8L9.4 12.6 8 14 3 9Z");

    /// <summary>Gets the icon for making a change again.</summary>
    internal static Geometry Redo { get; } = StreamGeometry.Parse("M16 4L14.6 5.4 17.2 8H10A6 6 0 0 0 10 20H17V18H10A4 4 0 0 1 10 10H17.2L14.6 12.6 16 14 21 9Z");
}
