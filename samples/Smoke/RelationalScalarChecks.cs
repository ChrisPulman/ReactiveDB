// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.Data;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks provider-free scalar command result distinctions in the Native AOT consumer.</summary>
internal static class RelationalScalarChecks
{
    /// <summary>Expected exact provider integer value.</summary>
    private const int Expected = 42;

    /// <summary>Verifies no row, database null and exact typed values through the sample provider.</summary>
    /// <returns>Whether public scalar command results preserve provider semantics.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var missing = await ReadAsync(false, false);
        var empty = await ReadAsync(true, true);
        var value = await ReadAsync(true, false);
        return Missing(missing) && Null(empty) && Value(value);
    }

    /// <summary>Executes one scalar command on a fresh sample provider connection.</summary>
    /// <param name="hasRow">Whether the first result contains a row.</param>
    /// <param name="isNull">Whether that row's first value is SQL null.</param>
    /// <returns>Public scalar result.</returns>
    private static async Task<RelationalScalar> ReadAsync(bool hasRow, bool isNull)
    {
        var database = new RelationalDatabase(() => new SqliteLiveProjectionChecks.ProjectionConnection { ReaderFactory = _ => Reader(hasRow, isNull) });
        return await database.ExecuteScalarAsync(
            static command => command.CommandText = "scalar smoke",
            null,
            CancellationToken.None);
    }

    /// <summary>Constructs a deterministic first-column scalar result.</summary>
    /// <param name="hasRow">Whether to emit a row.</param>
    /// <param name="isNull">Whether to emit DBNull.</param>
    /// <returns>Independent in-memory provider reader.</returns>
    private static DataTableReader Reader(bool hasRow, bool isNull)
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        if (hasRow)
        {
            _ = table.Rows.Add(isNull ? (object)DBNull.Value : Expected);
        }

        return table.CreateDataReader();
    }

    /// <summary>Checks that an empty provider result remains distinct from SQL null.</summary>
    /// <param name="scalar">Returned scalar.</param>
    /// <returns>Whether no row is represented correctly.</returns>
    private static bool Missing(RelationalScalar scalar) => !scalar.HasRow && !scalar.IsNull && scalar.Value is null;

    /// <summary>Checks normalization of a present database null.</summary>
    /// <param name="scalar">Returned scalar.</param>
    /// <returns>Whether SQL null is represented correctly.</returns>
    private static bool Null(RelationalScalar scalar) => scalar.HasRow && scalar.IsNull && scalar.Value is null;

    /// <summary>Checks an exact typed provider value without conversion.</summary>
    /// <param name="scalar">Returned scalar.</param>
    /// <returns>Whether the provider value and exact typed access agree.</returns>
    private static bool Value(RelationalScalar scalar) => scalar.HasRow && !scalar.IsNull && Equals(scalar.Value, Expected) && scalar.TryGet(out int value) && value == Expected;
}
#endif
