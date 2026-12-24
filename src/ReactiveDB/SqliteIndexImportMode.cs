// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls how catalog migration handles explicit indexes on selected SQLite tables.</summary>
public enum SqliteIndexImportMode
{
    /// <summary>Rebuild supported indexes and skip unsupported definitions.</summary>
    Supported = 0,

    /// <summary>Reject the migration before loading rows if any selected explicit index cannot be rebuilt.</summary>
    RequireAll = 1,
}
