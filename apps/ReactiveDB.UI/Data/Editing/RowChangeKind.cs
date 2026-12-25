// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>How a row changes.</summary>
internal enum RowChangeKind
{
    /// <summary>Some values change.</summary>
    Update = 0,

    /// <summary>The row is new.</summary>
    Insert = 1,

    /// <summary>The row is removed.</summary>
    Delete = 2,
}
