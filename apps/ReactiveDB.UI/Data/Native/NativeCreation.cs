// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>What a statement creates.</summary>
internal enum NativeCreation
{
    /// <summary>Nothing new.</summary>
    None = 0,

    /// <summary>A table or view stored in a schema.</summary>
    Stored = 1,

    /// <summary>A temporary table.</summary>
    Temporary = 2,

    /// <summary>An index, whose table follows the word ON.</summary>
    Index = 3,
}
