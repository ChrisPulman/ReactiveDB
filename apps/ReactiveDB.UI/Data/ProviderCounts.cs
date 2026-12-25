// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace ReactiveDB.UI.Data;

/// <summary>Tells the rows changed by the statement of a result from those of the statements after it. SQL Server counts the next statements together with the end of a result.</summary>
internal sealed class ProviderCounts
{
    /// <summary>Changed rows before the current result.</summary>
    private long _start;

    /// <summary>Rows of the first statement that ended since the current result began, or null.</summary>
    private long? _first;

    /// <summary>Rows of every statement that ended since the current result began.</summary>
    private long _sum;

    /// <summary>Counts the statements of a command.</summary>
    /// <param name="command">Command that did not run yet.</param>
    /// <returns>The counter, which counts nothing when the provider keeps results apart.</returns>
    internal static ProviderCounts For(DbCommand command)
    {
        var counts = new ProviderCounts();
        if (command is SqlCommand sql)
        {
            sql.StatementCompleted += counts.Add;
        }

        return counts;
    }

    /// <summary>Starts to count for a result.</summary>
    /// <param name="affected">Changed rows so far.</param>
    internal void Begin(long affected) => (_start, _first, _sum) = (affected, null, 0);

    /// <summary>Counts the changed rows up to the end of the current result.</summary>
    /// <param name="affected">Changed rows so far.</param>
    /// <returns>Changed rows without those of the statements after the result.</returns>
    internal long Settled(long affected)
    {
        // A query counts its rows as a statement but not as changed rows.
        return _first is { } own ? _start + Math.Clamp(affected - _start - (_sum - own), 0, own) : affected;
    }

    /// <summary>Counts a statement.</summary>
    /// <param name="sender">Command.</param>
    /// <param name="arguments">Rows of the statement.</param>
    private void Add(object? sender, StatementCompletedEventArgs arguments)
    {
        _first ??= arguments.RecordCount;
        _sum += arguments.RecordCount;
    }
}
