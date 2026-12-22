// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Builds an import declaration for a SQLite check predicate.</summary>
internal static class SqliteCheckPlan
{
    /// <summary>Declares a single-column table with the specified check predicate.</summary>
    /// <param name="predicate">SQLite check predicate.</param>
    /// <param name="type">Declared SQLite column type.</param>
    /// <param name="sample">Optional observed SQLite storage value.</param>
    /// <returns>Imported destination declaration.</returns>
    internal static string Declare(string predicate, string type = "INTEGER", object? sample = null)
    {
        const int rootPage = 2;
        var plan = new SqliteImportPlan(new("table", "readings", "readings", rootPage, $"CREATE TABLE readings(value {type}, CHECK({predicate}))"));
        SqliteStorageProfile profile = default;
        profile.Observe(sample);
        return plan.Declaration([profile], []);
    }
}
