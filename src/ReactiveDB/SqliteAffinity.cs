// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies the affinity of an SQLite column.</summary>
public enum SqliteAffinity
{
    /// <summary>Values have no preferred storage class.</summary>
    Blob = 0,

    /// <summary>Values prefer text storage.</summary>
    Text = 1,

    /// <summary>Values prefer integer storage.</summary>
    Integer = 2,

    /// <summary>Values prefer real storage.</summary>
    Real = 3,

    /// <summary>Values prefer numeric storage.</summary>
    Numeric = 4,

    /// <summary>Values retain their storage class in a STRICT table.</summary>
    Any = 5,
}
