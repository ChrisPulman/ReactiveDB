// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>What the owner of a table designer does for it.</summary>
/// <param name="Edit">Asks for the details of a part and changes the design. An index after the last item adds one. Returns the place of the part afterwards, or null when it is gone.</param>
/// <param name="Open">Opens another table.</param>
/// <param name="Review">Shows the statements that make the changes.</param>
/// <param name="ReviewText">Text of the button that starts the review.</param>
internal sealed record DesignerActions(Func<DesignLine, Task<DesignLine?>> Edit, Action<CatalogItem> Open, Func<Task> Review, string ReviewText)
{
    /// <summary>Gets the reason why the table cannot be changed, or null.</summary>
    internal string? Reason { get; init; }

    /// <summary>Gets a value indicating whether an unchanged design can be reviewed, because it does not exist yet.</summary>
    internal bool IsNew { get; init; }
}
