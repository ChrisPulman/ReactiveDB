// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.Data;
using System.Data.Common;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks provider-free multiple-result streaming in the Native AOT smoke consumer.</summary>
internal static class RelationalResultsChecks
{
    /// <summary>First identifier.</summary>
    private const int FirstId = 10;

    /// <summary>Second identifier.</summary>
    private const int SecondId = 20;

    /// <summary>Index of the final result, after an empty intermediate set.</summary>
    private const int FinalSet = 2;

    /// <summary>Total emitted rows across nonempty result sets.</summary>
    private const int RowCount = 4;

    /// <summary>Final result text.</summary>
    private const string FinalText = "third";

    /// <summary>Expected physical values across emitted rows.</summary>
    private static readonly object?[] ExpectedValues = [FirstId, SecondId, FinalText, null];

    /// <summary>Case-varied dictionary lookup names.</summary>
    private static readonly string[] LookupNames = ["id", "ID", "name", "NAME"];

    /// <summary>Checks dictionary and typed projections, empty-set indexing and SQL null normalization.</summary>
    /// <returns>Whether the public multiple-result APIs retain row and set positions.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = CreateDatabase();
        var rows = await database.QueryMultipleAsync(Configure, null, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (!CheckDictionaryRows(rows))
        {
            return false;
        }

        var typed = await CreateDatabase().QueryMultipleAsync(
            Configure,
            null,
            static (set, record) => set == 0
                ? new Projected(record.GetInt32(0), null)
                : new Projected(null, record.IsDBNull(0) ? null : record.GetString(0)),
            CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return typed.Length == RowCount
            && typed[0] == new RelationalResult<Projected>(0, 0, new(FirstId, null))
            && typed[1] == new RelationalResult<Projected>(0, 1, new(SecondId, null))
            && typed[FinalSet] == new RelationalResult<Projected>(FinalSet, 0, new(null, FinalText))
            && typed[^1] == new RelationalResult<Projected>(FinalSet, 1, new(null, null));
    }

    /// <summary>Checks positions and case-insensitive dictionary access for every emitted row.</summary>
    /// <param name="rows">Physical result rows.</param>
    /// <returns>Whether all fixture values and result positions agree.</returns>
    private static bool CheckDictionaryRows(RelationalResult<IReadOnlyDictionary<string, object?>>[] rows)
    {
        if (rows.Length != RowCount)
        {
            return false;
        }

        for (var index = 0; index < rows.Length; index++)
        {
            if (rows[index].ResultIndex != (index < FinalSet ? 0 : FinalSet) || rows[index].RowIndex != index % FinalSet
                || !Equals(rows[index].Value[LookupNames[index]], ExpectedValues[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Creates a database whose provider supplies deterministic result sets.</summary>
    /// <returns>Provider-free relational database.</returns>
    private static RelationalDatabase CreateDatabase() => new(static () => new SqliteLiveProjectionChecks.ProjectionConnection { ReaderFactory = static _ => Reader() });

    /// <summary>Configures an opaque provider command without engine-specific SQL.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command) => command.CommandText = "multiple results";

    /// <summary>Provides two nonempty results separated by an empty result.</summary>
    /// <returns>Independent in-memory provider reader.</returns>
    private static DataTableReader Reader()
    {
        var first = new DataTable();
        _ = first.Columns.Add("Id", typeof(int));
        _ = first.Rows.Add(FirstId);
        _ = first.Rows.Add(SecondId);
        var empty = new DataTable();
        _ = empty.Columns.Add("Blank", typeof(int));
        var last = new DataTable();
        _ = last.Columns.Add("Name", typeof(string));
        _ = last.Rows.Add(FinalText);
        _ = last.Rows.Add(DBNull.Value);
        return new([first, empty, last]);
    }

    /// <summary>Typed result carrier requiring no reflection or runtime code generation.</summary>
    /// <param name="Id">Identifier from the first result.</param>
    /// <param name="Name">Nullable text from the final result.</param>
    private readonly record struct Projected(int? Id, string? Name);
}
#endif
