// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>A proposal for the text at the caret.</summary>
/// <param name="Text">Displayed name, which the typed letters are compared with.</param>
/// <param name="Insert">Inserted text.</param>
/// <param name="Kind">Kind.</param>
/// <param name="Detail">Type, table or arguments.</param>
internal sealed record CompletionItem(string Text, string Insert, CompletionKind Kind, string Detail)
{
    /// <summary>Gets an order before the kind. Smaller numbers come first.</summary>
    internal int Order { get; init; }
}
