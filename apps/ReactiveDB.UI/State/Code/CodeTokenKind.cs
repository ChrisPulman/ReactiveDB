// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Kinds of SQL tokens.</summary>
internal enum CodeTokenKind
{
    /// <summary>Name without quotes, such as a table or column.</summary>
    Word = 0,

    /// <summary>Word of the language.</summary>
    Keyword = 1,

    /// <summary>Name followed by a list of arguments.</summary>
    Function = 2,

    /// <summary>Data type.</summary>
    Type = 3,

    /// <summary>A number.</summary>
    Number = 4,

    /// <summary>Quoted text.</summary>
    Text = 5,

    /// <summary>Quoted name.</summary>
    Name = 6,

    /// <summary>A comment.</summary>
    Comment = 7,

    /// <summary>Parameter or variable.</summary>
    Parameter = 8,

    /// <summary>Operators, or one bracket, comma, dot or semicolon.</summary>
    Symbol = 9,
}
