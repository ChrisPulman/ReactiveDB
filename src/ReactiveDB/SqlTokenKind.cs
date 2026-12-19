// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Token categories used by name binding and macro expansion.</summary>
internal enum SqlTokenKind
{
    /// <summary>Identifier, keyword or number.</summary>
    Word = 0,

    /// <summary>Double-quoted identifier.</summary>
    Quoted = 1,

    /// <summary>Single-quoted string constant.</summary>
    Text = 2,

    /// <summary>Qualification dot.</summary>
    Dot = 3,

    /// <summary>Opening parenthesis.</summary>
    Open = 4,

    /// <summary>Closing parenthesis.</summary>
    Close = 5,

    /// <summary>Argument separator.</summary>
    Comma = 6,

    /// <summary>Any other symbol, and the end marker.</summary>
    Other = 7,
}
