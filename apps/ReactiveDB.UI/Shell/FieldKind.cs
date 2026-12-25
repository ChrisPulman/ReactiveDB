// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Inputs of a declarative form.</summary>
internal enum FieldKind
{
    /// <summary>One line of text.</summary>
    Text = 0,

    /// <summary>Several lines of text.</summary>
    MultiLine = 1,

    /// <summary>A number.</summary>
    Number = 2,

    /// <summary>One of several values.</summary>
    Choice = 3,

    /// <summary>One of several values, or any other text.</summary>
    EditableChoice = 4,

    /// <summary>A yes or no option.</summary>
    Check = 5,

    /// <summary>A calendar date.</summary>
    Date = 6,

    /// <summary>Hidden text that is never stored.</summary>
    Password = 7,

    /// <summary>An existing file.</summary>
    OpenFile = 8,

    /// <summary>A new file, or one to replace.</summary>
    SaveFile = 9,

    /// <summary>An existing folder.</summary>
    Folder = 10,

    /// <summary>Several columns in an order chosen by the user.</summary>
    Columns = 11,

    /// <summary>A paragraph without an input.</summary>
    Note = 12,

    /// <summary>The heading of the following fields.</summary>
    Heading = 13,
}
