// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Kinds of changes. Neighboring changes of the same kind are undone together.</summary>
internal enum CodeEditKind
{
    /// <summary>A command that is undone alone.</summary>
    Command = 0,

    /// <summary>Typed characters of one word.</summary>
    Typing = 1,

    /// <summary>Characters removed before the caret.</summary>
    Backspace = 2,

    /// <summary>Characters removed after the caret.</summary>
    Delete = 3,
}
