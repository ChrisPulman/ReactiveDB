// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Parts of SQL text.</summary>
internal enum SqlTokenKind
{
    /// <summary>Unquoted word or number.</summary>
    Word = 0,

    /// <summary>Quoted name.</summary>
    Name = 1,

    /// <summary>Quoted text.</summary>
    Text = 2,

    /// <summary>Single symbol.</summary>
    Symbol = 3,
}
