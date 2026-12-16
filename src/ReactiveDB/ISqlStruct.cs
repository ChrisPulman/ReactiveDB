// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Retains ordered struct fields across a derived table boundary.</summary>
internal interface ISqlStruct
{
    /// <summary>Reads a materialized struct without rerunning its constructor.</summary>
    /// <param name="readColumn">Derived column selector.</param>
    /// <returns>Selector carrying the same nested fields.</returns>
    Func<Row, object?> Rebind(Func<Row, object?> readColumn);
}
