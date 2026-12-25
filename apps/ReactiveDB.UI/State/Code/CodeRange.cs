// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Selected text. The caret is at one of its ends.</summary>
/// <param name="Anchor">End that stays while the selection is extended.</param>
/// <param name="Caret">End that moves.</param>
internal readonly record struct CodeRange(CodePosition Anchor, CodePosition Caret)
{
    /// <summary>Initializes a new instance of the <see cref="CodeRange"/> struct without selected text.</summary>
    /// <param name="caret">Place of the caret.</param>
    internal CodeRange(CodePosition caret)
        : this(caret, caret)
    {
    }

    /// <summary>Gets the first selected place.</summary>
    internal CodePosition Start => Anchor < Caret ? Anchor : Caret;

    /// <summary>Gets the place after the last selected character.</summary>
    internal CodePosition End => Anchor < Caret ? Caret : Anchor;

    /// <summary>Gets a value indicating whether nothing is selected.</summary>
    internal bool IsEmpty => Anchor == Caret;
}
