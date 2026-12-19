// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Physical layouts that share one logical column interface.</summary>
internal enum VectorEncoding
{
    /// <summary>One stored value per physical row.</summary>
    Flat = 0,

    /// <summary>One value, or one null, repeated for every physical row.</summary>
    Constant = 1,

    /// <summary>Per-row codes into a table of entries.</summary>
    Dictionary = 2,

    /// <summary>An arithmetic progression described by its first term and step.</summary>
    Sequence = 3,
}
