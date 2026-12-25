// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Describes the dialogs that apply advice.</summary>
internal static class PlanAdviceForm
{
    /// <summary>Field with the name of the index.</summary>
    private const string NameField = "name";

    /// <summary>Longest name that every source accepts.</summary>
    private const int LongestName = 60;

    /// <summary>Describes the dialog for a new index.</summary>
    /// <param name="session">Source.</param>
    /// <param name="advice">Table and columns.</param>
    /// <returns>The dialog with a preview of its SQL.</returns>
    internal static FormSpec Index(IDataSession session, PlanAdvice advice)
    {
        var table = advice.Table.Item.Name;
        var name = $"{table}_{string.Join('_', advice.Columns)}_index".ToLowerInvariant();
        var field = FormField.Text(NameField, "Index name", name.Length > LongestName ? name[..LongestName] : name) with { IsRequired = true, Validate = Problem };
        return new($"Create an index on {table}", "Create index", [field])
        {
            Text = $"The index contains {string.Join(", ", advice.Columns)}. It can make this search faster, needs space and slows down changes of the table a little.",
            Session = session,
            Sql = values => session.Dialect.Script(Steps(session, advice, values.Text(NameField))),
            Submit = async (values, _, token) => await RunAsync(session, session.Dialect.Script(Steps(session, advice, values.Text(NameField))), token).ConfigureAwait(false),
        };

        string? Problem(FormValues values)
        {
            foreach (var index in advice.Table.Indexes)
            {
                if (index.Name.Equals(values.Text(NameField), StringComparison.OrdinalIgnoreCase))
                {
                    return "The table already has an index with this name.";
                }
            }

            return null;
        }
    }

    /// <summary>Describes the dialog for new statistics.</summary>
    /// <param name="session">Source.</param>
    /// <param name="advice">Table to count.</param>
    /// <returns>The dialog with its SQL.</returns>
    internal static FormSpec Statistics(IDataSession session, PlanAdvice advice)
    {
        var name = session.Dialect.Relation(advice.Table.Item);
        var command = session switch
        {
            ProviderSession server when server.Provider == ProviderDialect.MySql => "ANALYZE TABLE",
            ProviderSession server when server.Provider == ProviderDialect.SqlServer => "UPDATE STATISTICS",
            _ => "ANALYZE",
        };
        var sql = $"{command} {name}";
        return new($"Update the statistics of {advice.Table.Item.Name}", "Update statistics", [])
        {
            Text = "The source reads the table and counts its values. It uses the numbers to choose the fastest plan. No rows change.",
            Session = session,
            Sql = _ => sql,
            Submit = async (_, _, token) => await RunAsync(session, sql, token).ConfigureAwait(false),
        };
    }

    /// <summary>Writes the change of the table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="advice">Table and columns.</param>
    /// <param name="name">Index name.</param>
    /// <returns>The statements.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyList<DesignStep> Steps(IDataSession session, PlanAdvice advice, string name) =>
        session.Dialect.Alter(advice.Table, advice.Table with { Indexes = [.. advice.Table.Indexes, new(name, false, advice.Columns)] });

    /// <summary>Runs a script and reads its results to the end.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>A task that completes with the script.</returns>
    private static async Task RunAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        if (result.Rows is not { } rows)
        {
            return;
        }

        await foreach (var _ in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            // Some sources report the state of the work as rows.
        }
    }
}
