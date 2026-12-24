// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Tracks aligned integer rows and preserves remaining matches during type promotion.</summary>
internal interface ISqlIntegerSetTracker
{
    /// <summary>Indexes a right-hand occurrence.</summary>
    /// <param name="row">Aligned record.</param>
    void AddRight(Row row);

    /// <summary>Consumes one logical occurrence.</summary>
    /// <param name="row">Aligned record.</param>
    /// <returns>Whether to emit this row.</returns>
    bool Accept(Row row);
}
