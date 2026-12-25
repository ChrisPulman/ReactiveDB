// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Sections of the start page. A section appears when a command names it.</summary>
[Flags]
internal enum StartRoles
{
    /// <summary>Not on the start page.</summary>
    None = 0,

    /// <summary>Look at data.</summary>
    Look = 1 << 0,

    /// <summary>Ask a question with choices or SQL.</summary>
    Ask = 1 << 1,

    /// <summary>Design tables.</summary>
    Design = 1 << 2,

    /// <summary>Move data.</summary>
    Move = 1 << 3,

    /// <summary>Look after a database.</summary>
    Maintain = 1 << 4,
}
