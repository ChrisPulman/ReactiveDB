// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Changes that are undone together.</summary>
/// <param name="kind">Kind of the changes.</param>
/// <param name="before">Selection before the first change.</param>
internal sealed class CodeStep(CodeEditKind kind, CodeRange before)
{
    /// <summary>Gets the changes in the order in which they were made.</summary>
    internal List<CodeEdit> Edits { get; } = [];

    /// <summary>Gets the kind of the changes.</summary>
    internal CodeEditKind Kind => kind;

    /// <summary>Gets the selection before the first change.</summary>
    internal CodeRange Before => before;

    /// <summary>Gets or sets the selection after the last change.</summary>
    internal CodeRange After { get; set; }

    /// <summary>Gets or sets a value indicating whether more changes of the same kind can be added.</summary>
    internal bool IsOpen { get; set; } = kind is not CodeEditKind.Command;

    /// <summary>Gets the number of characters needed to remember the changes.</summary>
    internal long Size { get; private set; }

    /// <summary>Adds a change.</summary>
    /// <param name="edit">Change that was made.</param>
    internal void Add(in CodeEdit edit)
    {
        Edits.Add(edit);
        Size += edit.Size;
    }
}
