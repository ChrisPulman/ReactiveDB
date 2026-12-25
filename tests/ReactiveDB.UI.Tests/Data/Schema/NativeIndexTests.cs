// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the indexes of ReactiveDB tables that use a text function or hold only some of the rows.</summary>
public sealed class NativeIndexTests
{
    /// <summary>Table of the checks.</summary>
    private const string Members = "members";

    /// <summary>Index that uses a function and holds only the open rows.</summary>
    private const string OpenNames = "open_names";

    /// <summary>Condition of the open rows.</summary>
    private const string Open = "closed IS NULL";

    /// <summary>Column with a number that a condition compares.</summary>
    private const string State = "state";

    /// <summary>Condition of an added check.</summary>
    private const string Known = "id > 0";

    /// <summary>Function of the unique index.</summary>
    private const string LowerName = "LOWER(name)";

    /// <summary>Table with a unique index over open rows and a plain one over rows with a number.</summary>
    private const string Setup = """
        CREATE TABLE members (id INTEGER PRIMARY KEY, name VARCHAR(40), city VARCHAR, closed DATE, state INTEGER, big BIGINT, small SMALLINT, tags VARCHAR[]);
        CREATE UNIQUE INDEX open_names ON members (lower(name), city) WHERE closed IS NULL;
        CREATE INDEX new_cities ON members (sqlite_rtrim(city)) WHERE state = -007;
        INSERT INTO members (id, name, city, closed) VALUES (1, 'Ann', 'Oslo', NULL), (2, 'ANN', 'Oslo', DATE '2024-01-01');
        """;

    /// <summary>The catalog returns the functions and the conditions.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CatalogReturnsFunctionsAndConditions()
    {
        await using var session = await OpenAsync();
        await Assert.That(Describe(await ReadAsync(session, Members))).IsEqualTo("""
            new_cities: SQLITE_RTRIM(city) where state = -7
            unique open_names: LOWER(name), city where closed IS NULL
            """);
    }

    /// <summary>An index keeps its functions and condition when the table is renamed, a used column is renamed, and the table is written again.</summary>
    /// <param name="change">Change.</param>
    /// <param name="expected">Indexes afterwards.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("rename table", "new_cities: SQLITE_RTRIM(city) where state = -7\nunique open_names: LOWER(name), city where closed IS NULL")]
    [Arguments("rename columns", "new_cities: SQLITE_RTRIM(city) where phase = -7\nunique open_names: LOWER(label), city where ended IS NULL")]
    [Arguments("add check", "new_cities: SQLITE_RTRIM(city) where state = -7\nunique open_names: LOWER(name), city where closed IS NULL")]
    [Arguments("rename and check", "new_cities: SQLITE_RTRIM(city) where phase = -7\nunique open_names: LOWER(label), city where ended IS NULL")]
    [Arguments("move column", "new_cities: SQLITE_RTRIM(city) where state = -7\nunique open_names: LOWER(name), city where closed IS NULL")]
    [Arguments("widen number", "new_cities: SQLITE_RTRIM(city) where state = -7\nunique open_names: LOWER(name), city where closed IS NULL")]
    [Arguments("drop condition", "new_cities: SQLITE_RTRIM(city)\nunique open_names: LOWER(name), city where closed IS NULL")]
    public async Task ChangesKeepIndexes(string change, string expected)
    {
        await using var session = await OpenAsync();
        var before = await ReadAsync(session, Members);
        var after = Change(before, change);
        foreach (var step in session.Dialect.Alter(before, after))
        {
            _ = await session.ExecuteAsync(step.Sql, CancellationToken.None);
        }

        var stored = await ReadAsync(session, after.Item.Name);
        await Assert.That(Describe(stored)).IsEqualTo(expected);
        await Assert.That(session.Dialect.Alter(stored, stored)).IsEmpty();
        await Assert.That(session.Dialect.Alter(stored, after with { Item = stored.Item, Columns = stored.Columns })).IsEmpty();
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {after.Item.Name}")).IsEqualTo("2");
    }

    /// <summary>Generated statements create the same indexes again, also from other spellings.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ScriptsCreateTheSameIndexes()
    {
        await using var session = await OpenAsync();
        var model = await ReadAsync(session, Members);
        var copy = model with
        {
            Item = model.Item with { Name = "copies" },
            Indexes = [new("ix1", true, ["Lower( \"NAME\" )", "CITY"], Filter: "((CLOSED) is null)"), new("ix2", false, [State], Filter: "\"big\" = (+07)")],
        };
        var script = session.Dialect.Script(session.Dialect.Create(copy));
        await Assert.That(script).Contains("CREATE UNIQUE INDEX ix1 ON main.copies (LOWER(name), city) WHERE closed IS NULL;");
        await Assert.That(script).Contains("CREATE INDEX ix2 ON main.copies (state) WHERE big = 7;");
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        var stored = await ReadAsync(session, "copies");
        await Assert.That(Describe(stored)).IsEqualTo("unique ix1: LOWER(name), city where closed IS NULL\nix2: state where big = 7");
        await Assert.That(session.Dialect.Alter(stored, copy)).IsEmpty();
    }

    /// <summary>What the engine rejects is explained before anything runs, and the engine does reject it.</summary>
    /// <param name="part">Part of the index.</param>
    /// <param name="filter">Condition, or an empty string.</param>
    /// <param name="message">Start of the explanation, or an empty string when the engine accepts the index.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("name", "", "")]
    [Arguments("ltrim(name)", "tags IS NULL", "")]
    [Arguments("sqlite_upper(city)", "id = 2147483647", "")]
    [Arguments("id", "big = -9223372036854775808", "")]
    [Arguments("length(name)", "", "length(name) cannot be part of an index here.")]
    [Arguments("lower(trim(name))", "", "lower(trim(name)) cannot be part of an index here.")]
    [Arguments("trim(name, 'x')", "", "trim(name, 'x') cannot be part of an index here.")]
    [Arguments("name DESC", "", "name DESC cannot be part of an index here.")]
    [Arguments("lower(missing)", "", "This table has no column missing.")]
    [Arguments("lower(state)", "", "state holds no text, so LOWER cannot be used with it.")]
    [Arguments("tags", "", "tags holds lists or structures, which cannot be indexed.")]
    [Arguments("trim(city), sqlite_trim(city)", "", "")]
    [Arguments("name, upper(name), NAME", "", "name is listed twice.")]
    [Arguments("name", "state > 1", "The condition can only be")]
    [Arguments("name", "state = 1 AND closed IS NULL", "The condition can only be")]
    [Arguments("name", "city = 'Oslo'", "The condition can only be")]
    [Arguments("name", "state = 1.5", "The condition can only be")]
    [Arguments("name", "gone IS NULL", "This table has no column gone.")]
    [Arguments("name", "small = 1", "small is SMALLINT.")]
    [Arguments("name", "state = 2147483648", "2147483648 does not fit into state, which is INTEGER.")]
    public async Task RulesMatchTheEngine(string part, string filter, string message)
    {
        await using var session = await OpenAsync();
        var model = await ReadAsync(session, Members);
        var after = model with { Indexes = [.. model.Indexes, new("ix", false, SqlParts.Split(part), Filter: filter.Length == 0 ? null : filter)] };
        var direct = $"CREATE INDEX ix ON main.members ({part}){(filter.Length == 0 ? string.Empty : $" WHERE {filter}")}";
        if (message.Length == 0)
        {
            var steps = session.Dialect.Alter(model, after);
            await Assert.That(steps[0].Sql).IsEqualTo(direct, StringComparison.OrdinalIgnoreCase);
            _ = await session.ExecuteAsync(steps[0].Sql, CancellationToken.None);
            return;
        }

        var error = await Assert.That(() => session.Dialect.Alter(model, after)).Throws<ArgumentException>();
        await Assert.That(error!.Message).StartsWith($"Index ix: {message}");
        await Assert.That(async () => await session.ExecuteAsync(direct, CancellationToken.None)).Throws<Exception>();
    }

    /// <summary>A type that an index cannot use is explained before the table changes.</summary>
    /// <param name="column">Changed column.</param>
    /// <param name="type">New type.</param>
    /// <param name="message">Start of the explanation.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(State, "VARCHAR", "Index new_cities: state is VARCHAR.")]
    [Arguments("name", "BLOB", "Index open_names: name holds no text, so LOWER cannot be used with it.")]
    public async Task TypesThatBreakAnIndexAreExplained(string column, string type, string message)
    {
        await using var session = await OpenAsync();
        var model = await ReadAsync(session, Members);
        var after = Replace(model, column, stored => stored with { Type = type });
        var error = await Assert.That(() => session.Dialect.Alter(model, after)).Throws<ArgumentException>();
        await Assert.That(error!.Message).StartsWith(message);
    }

    /// <summary>A unique index that holds only some rows is not a key that other tables can refer to.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ConditionsKeepRepeatedRows()
    {
        await using var session = await OpenAsync();
        await Assert.That(async () => await session.ExecuteAsync("INSERT INTO members (id, name, city) VALUES (3, 'aNN', 'Oslo')", CancellationToken.None)).Throws<Exception>();
        var model = await ReadAsync(session, Members);
        var after = model with { Checks = [new(null, Known)] };
        foreach (var step in session.Dialect.Alter(model, after))
        {
            _ = await session.ExecuteAsync(step.Sql, CancellationToken.None);
        }

        _ = await session.ExecuteAsync("INSERT INTO members (id, name, city, closed) VALUES (3, 'aNN', 'Oslo', DATE '2024-02-02')", CancellationToken.None);
        await Assert.That(async () => await session.ExecuteAsync("INSERT INTO members (id, name, city) VALUES (4, 'aNN', 'Oslo')", CancellationToken.None)).Throws<Exception>();
    }

    /// <summary>Opens the database of the checks.</summary>
    /// <returns>The session.</returns>
    private static async Task<IDataSession> OpenAsync()
    {
        var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Setup, CancellationToken.None);
        return session;
    }

    /// <summary>Reads a table.</summary>
    /// <param name="session">Session.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    private static async Task<TableModel> ReadAsync(IDataSession session, string name) =>
        await session.DescribeAsync(new(CatalogKind.Table, name, "main"), CancellationToken.None);

    /// <summary>Writes the indexes of a table, sorted by name.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>One line for each index.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Describe(TableModel table) => string.Join('\n', SqlList.Map(
        table.Indexes,
        static index => $"{(index.IsUnique ? "unique " : string.Empty)}{index.Name}: {string.Join(", ", index.Parts)}{(index.Filter is { } filter ? $" where {filter}" : string.Empty)}"));

    /// <summary>Changes a table.</summary>
    /// <param name="table">Stored definition.</param>
    /// <param name="change">Name of the change.</param>
    /// <returns>The requested definition.</returns>
    private static TableModel Change(TableModel table, string change)
    {
        switch (change)
        {
            case "rename table":
            {
                return table with { Item = table.Item with { Name = "people" } };
            }

            case "rename columns" or "rename and check":
            {
                var renamed = Replace(table, "name", static column => column with { Name = "label", Original = "name" });
                renamed = Replace(renamed, "closed", static column => column with { Name = "ended", Original = "closed" });
                renamed = Replace(renamed, State, static column => column with { Name = "phase", Original = State });
                return renamed with
                {
                    Checks = change is "rename columns" ? [] : [new(null, Known)],
                    Indexes =
                    [
                        new("new_cities", false, ["sqlite_rtrim(city)"], Filter: "phase = -7"),
                        new(OpenNames, true, ["lower(label)", "city"], Filter: "ended IS NULL"),
                    ],
                };
            }

            case "move column":
            {
                return DialectEdit.Rotate(table, 1);
            }

            case "widen number":
            {
                return Replace(table, State, static column => column with { Type = "BIGINT" });
            }

            case "drop condition":
            {
                return table with { Indexes = [table.Indexes[0] with { Filter = null }, new(OpenNames, true, [LowerName, "city"], Filter: Open)] };
            }

            default:
            {
                return table with { Checks = [new(null, Known)] };
            }
        }
    }

    /// <summary>Changes one column.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="name">Column name.</param>
    /// <param name="change">Creates the new column.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel Replace(TableModel table, string name, Func<ColumnModel, ColumnModel> change) =>
        table with { Columns = SqlList.Map(table.Columns, column => column.Name == name ? change(column) : column) };
}
