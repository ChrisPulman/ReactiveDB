// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Kinds of text inside a stored SQL definition.</summary>
internal enum StoredTokenKind
{
    /// <summary>A space or comment.</summary>
    Space = 0,

    /// <summary>A keyword, number or name without quotes.</summary>
    Word = 1,

    /// <summary>A name in quotes or brackets.</summary>
    Quoted = 2,

    /// <summary>A text literal.</summary>
    Literal = 3,

    /// <summary>Any other character.</summary>
    Symbol = 4,
}
