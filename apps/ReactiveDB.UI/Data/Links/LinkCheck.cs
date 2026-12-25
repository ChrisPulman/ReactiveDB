// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Finds out whether a statement can be shared, before clients see it.</summary>
internal static class LinkCheck
{
    /// <summary>Ending of the suggested name for the rows of a table.</summary>
    private const string ListEnding = ".list";

    /// <summary>Start of the suggested name for a table whose own name is reserved.</summary>
    private const string TableStart = "table-";

    /// <summary>Number that is added first to a name that exists.</summary>
    private const int SecondName = 2;

    /// <summary>Checks the name of an operation.</summary>
    /// <param name="name">Name.</param>
    /// <param name="previous">Name before a change, or null for a new operation.</param>
    /// <param name="operations">Existing operations.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? Name(string name, string? previous, IReadOnlyList<SharedOperation> operations)
    {
        if (!LinkNames.IsValid(name))
        {
            return $"Use up to {LinkNames.MaximumLength} letters, digits, periods, hyphens and underscores.";
        }

        if (name.StartsWith(LinkProtocol.ReservedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return $"Names that start with '{LinkProtocol.ReservedPrefix}' are reserved.";
        }

        foreach (var operation in operations)
        {
            if (operation.Name == name && name != previous)
            {
                return $"'{name}' exists already.";
            }
        }

        return null;
    }

    /// <summary>Checks the SQL of an operation without running it.</summary>
    /// <param name="sql">SQL.</param>
    /// <param name="isCommand">Whether it changes the database instead of returning rows.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? Sql(string sql, bool isCommand)
    {
        var statements = SqlScript.Split(sql);
        if (statements.Count == 0)
        {
            return "Enter the SQL that runs when a client asks for this operation.";
        }

        if (SqlMarkers.Find(sql) is [var marker, ..])
        {
            return $"Clients cannot send values. Replace {marker} by a fixed value, or share one operation for each value.";
        }

        if (isCommand)
        {
            return SqlScript.IsReadOnly(sql) ? "This only reads rows. Share it as a query, so that clients receive them." : Transaction(sql);
        }

        if (statements.Count > 1)
        {
            return "A query is one statement. Share several statements as a command, or combine them with UNION ALL or WITH.";
        }

        return SqlScript.IsReadOnly(sql) ? null : "This changes the database. Share it as a command.";
    }

    /// <summary>Reads the statements of a command that succeed or fail together.</summary>
    /// <param name="sql">Command.</param>
    /// <returns>The statements without BEGIN at the start and COMMIT at the end, or null when others start or end a transaction.</returns>
    internal static List<string>? Body(string sql)
    {
        var statements = SqlScript.Split(sql);
        if (statements.Count > 1 && NativeStatement.Route(statements[0]) is NativeRoute.Begin && NativeStatement.Route(statements[^1]) is NativeRoute.Commit)
        {
            statements = statements[1..^1];
        }

        return statements.Exists(static statement => NativeStatement.Route(statement) is NativeRoute.Begin or NativeRoute.Commit or NativeRoute.Rollback) ? null : statements;
    }

    /// <summary>Reports whether a transaction cannot contain or undo a statement.</summary>
    /// <param name="statement">One statement.</param>
    /// <returns>Whether it works outside of transactions, for example because it writes a file.</returns>
    internal static bool IsPermanent(string statement) => IsAlone(statement) || NativeStatement.ChangesOnlySettings(statement);

    /// <summary>Suggests a name for the rows of a table that no other operation has.</summary>
    /// <param name="table">Table name.</param>
    /// <param name="operations">Existing operations.</param>
    /// <returns>A valid name such as <c>orders.list</c>.</returns>
    internal static string Suggest(string table, IReadOnlyList<SharedOperation> operations)
    {
        var name = $"{SqlName.Simple(table, "table").Trim('_')}{ListEnding}";
        if (name.StartsWith(LinkProtocol.ReservedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            name = $"{TableStart}{name}";
        }

        var candidate = name;
        for (var number = SecondName; Name(candidate, null, operations) is not null; number++)
        {
            candidate = $"{name}-{number}";
        }

        return candidate;
    }

    /// <summary>Finds the columns of a query and their types. It also proves that the query can run.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The columns.</returns>
    internal static async Task<IReadOnlyList<SharedColumn>> ColumnsAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var words = new SqlWords(sql);
        if (words.MoveNext() && words.Current is var word && !word.Equals("SELECT", StringComparison.OrdinalIgnoreCase) && !word.Equals("WITH", StringComparison.OrdinalIgnoreCase))
        {
            // Other statements that return rows, such as PRAGMA, cannot be described. Their values arrive as text.
            return [];
        }

        var columns = await DescribeAsync(session, sql, cancellationToken).ConfigureAwait(false);
        return columns?.TrueForAll(static column => column.Type.Length > 0) is true ? columns : await CompleteAsync(session, sql, columns, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks that a command is one transaction, so that it changes everything or nothing.</summary>
    /// <param name="sql">Command.</param>
    /// <returns>The problem, or null.</returns>
    private static string? Transaction(string sql)
    {
        if (Body(sql) is not { Count: > 0 } statements)
        {
            return "A command is one transaction, so that it changes everything or nothing. Remove BEGIN, COMMIT and ROLLBACK, or use only one BEGIN at the start and one COMMIT at the end.";
        }

        return statements.Count > 1 && statements.Find(IsAlone) is { } alone ? $"'{alone}' cannot run together with other statements. Share it as a command of its own." : null;
    }

    /// <summary>Reports whether a statement cannot run inside a transaction.</summary>
    /// <param name="statement">One statement.</param>
    /// <returns>Whether it has to run alone.</returns>
    private static bool IsAlone(string statement) =>
        NativeStatement.Route(statement) is NativeRoute.Use or NativeRoute.Attach or NativeRoute.Detach or NativeRoute.Maintenance or NativeRoute.Files;

    /// <summary>Removes the quotation marks around names, because DESCRIBE does not know them.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>The same query. Names that need quotation marks keep them.</returns>
    private static string Unquote(string sql)
    {
        var text = new StringBuilder(sql.Length);
        var copied = 0;
        var tokens = new SqlTokens(sql);
        while (tokens.MoveNext())
        {
            if (tokens.Kind is not SqlTokenKind.Name || !IsWord(tokens.Name))
            {
                continue;
            }

            _ = text.Append(sql, copied, tokens.Start - copied).Append(tokens.Name);
            copied = tokens.End;
        }

        return text.Append(sql, copied, sql.Length - copied).ToString();
    }

    /// <summary>Reports whether a name is one word.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether it can be written without quotation marks.</returns>
    private static bool IsWord(string name)
    {
        var tokens = new SqlTokens(name);
        return tokens.MoveNext() && tokens.Kind is SqlTokenKind.Word && tokens.End == name.Length;
    }

    /// <summary>Asks the database for the columns of a query without running it.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The columns, or null when the database cannot describe this query.</returns>
    private static async Task<List<SharedColumn>?> DescribeAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        try
        {
            var result = await session.ExecuteAsync($"DESCRIBE {Unquote(sql)}", cancellationToken).ConfigureAwait(false);
            var columns = new List<SharedColumn>();
            await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                columns.Add(new(CellText.Format(row[0]!), CellText.Format(row[1]!)));
            }

            return columns;
        }
        catch (Exception error) when (error is FormatException or NotSupportedException)
        {
            // DESCRIBE knows less SQL than a query. A wrong query fails again when its first row is read.
            return null;
        }
    }

    /// <summary>Finds what the description lacks. Calculated columns of a view have no declared type, so the first row shows what they contain.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="known">Described columns, or null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The columns.</returns>
    private static async Task<List<SharedColumn>> CompleteAsync(IDataSession session, string sql, List<SharedColumn>? known, CancellationToken cancellationToken)
    {
        var (names, first) = await ReadFirstAsync(session, sql, cancellationToken).ConfigureAwait(false);
        var columns = known ?? [.. Array.ConvertAll(names, static name => new SharedColumn(name, string.Empty))];
        for (var index = 0; index < Math.Min(columns.Count, first.Length); index++)
        {
            if (columns[index].Type.Length == 0)
            {
                columns[index] = columns[index] with { Type = LinkColumns.TypeOf(RowShape.Normalize(first[index])) };
            }
        }

        return columns;
    }

    /// <summary>Reads the first row of a query.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query, which can end with a comment.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The column names, and the values unless the query has no rows.</returns>
    private static async Task<(string[] Names, object?[] Values)> ReadFirstAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        await using var channel = session.OpenChannel();
        await using var results = channel.ExecuteAsync(sql, new(1), cancellationToken).GetAsyncEnumerator(cancellationToken);
        if (!await results.MoveNextAsync().ConfigureAwait(false) || results.Current.Rows is not { } rows)
        {
            return ([], []);
        }

        var values = await rows.Rows.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? [];
        return (rows.Columns.Current, values);
    }
}
