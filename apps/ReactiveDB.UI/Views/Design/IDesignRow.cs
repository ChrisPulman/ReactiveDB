// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>A line of the table designer.</summary>
internal interface IDesignRow
{
    /// <summary>Gets the place that the line shows.</summary>
    DesignLine Line { get; }

    /// <summary>Shows the current definition.</summary>
    void Refresh();

    /// <summary>Moves the keyboard focus into the line.</summary>
    /// <param name="cell">Wanted place of a column line.</param>
    /// <returns>Whether the line accepted the focus.</returns>
    bool Focus(DesignCell cell);
}
