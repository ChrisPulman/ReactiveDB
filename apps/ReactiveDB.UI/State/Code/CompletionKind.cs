// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Kind of a proposal.</summary>
internal enum CompletionKind
{
    /// <summary>Condition or table from a foreign key.</summary>
    Join = 0,

    /// <summary>Column of a table.</summary>
    Column = 1,

    /// <summary>Table, view or common table expression that a statement can read.</summary>
    Table = 2,

    /// <summary>Alias or name of a table of the statement.</summary>
    Source = 3,

    /// <summary>Schema or database.</summary>
    Schema = 4,

    /// <summary>Function of the source.</summary>
    Function = 5,

    /// <summary>Macro or function of the database.</summary>
    Macro = 6,

    /// <summary>Keyword or type.</summary>
    Keyword = 7,
}
