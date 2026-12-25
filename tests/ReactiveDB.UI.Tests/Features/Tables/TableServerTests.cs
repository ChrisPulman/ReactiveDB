// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks values that only one server has.</summary>
public sealed class TableServerTests
{
    /// <summary>Position of the checked column.</summary>
    private const int Value = 1;

    /// <summary>Connections that are stopped before the check gives up.</summary>
    private const int Attempts = 5;

    /// <summary>Name of the table with the checked column.</summary>
    private const string Facts = "facts";

    /// <summary>Statements that create types of the user after the session was opened, and one table with them.</summary>
    private const string Script = """
        CREATE TYPE mood AS ENUM ('sad', 'ok');
        CREATE TYPE pair AS (a int, b text);
        CREATE TYPE span AS RANGE (subtype = float8);
        CREATE DOMAIN amount AS int CHECK (VALUE > 0);
        """;

    /// <summary>Text with the marks that end literals, names, comments and patterns in one of the sources.</summary>
    private const string Difficult = "x'); DROP TABLE kept; -- \"y\" `z` [w] \\ 100%_! é";

    /// <summary>Waits until a session of the program NAME waits for a lock, and ends it. The query reads a row, so that its end can be awaited.</summary>
    private const string StopBlocked = """
        DECLARE @stop nvarchar(max), @end datetime2 = DATEADD(second, 20, SYSDATETIME());
        WHILE @stop IS NULL AND SYSDATETIME() < @end
        BEGIN
            WAITFOR DELAY '00:00:00.020';
            SELECT @stop = STRING_AGG(CONCAT(N'KILL ', s.session_id), N';') FROM sys.dm_exec_sessions s JOIN sys.dm_exec_requests r ON r.session_id = s.session_id
            WHERE s.program_name = 'NAME' AND r.blocking_session_id <> 0;
        END;
        EXEC(@stop);
        SELECT 1
        """;

    /// <summary>Names and values with quotes, wildcards and statements are only names and values.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task KeepsDifficultNames(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        const string table = "it's \"a\" `t` [x]; --";
        const string column = "sel'ect \"b\" `c` %_";
        const string key = "order";
        const int last = 2;
        var session = await scope.AnotherAsync();
        var dialect = session.Dialect;
        var name = dialect.Declared(table);
        _ = await session.ExecuteAsync(
            $"""
            CREATE TABLE kept (id integer PRIMARY KEY);
            CREATE TABLE {name} ({dialect.Declared(key)} integer PRIMARY KEY, {dialect.Declared(column)} varchar(100));
            INSERT INTO {name} VALUES (1, {dialect.Literal(Difficult)}), (2, 'plain'), (3, NULL);
            """,
            CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, table, scope.Schema));
            page.Select(0, column);
            page.Section.FilterByValue(FilterOperator.Equal);
            await page.SettleAsync();
            await Assert.That(page.Texts(key)).IsEqualTo("1");
            page.Section.ShowAll();
            page.Layout.Find.Text = Difficult;
            page.Section.FocusFind();
            page.Press(PhysicalKey.Enter);
            await page.SettleAsync();
            await Assert.That(page.Texts(key)).IsEqualTo("1");
            page.Section.ShowAll();
            page.Section.Sort(Value, true, false);
            await page.SettleAsync();
            await Assert.That(page.Rows.Pages.Status.Value.Error).IsNull();
            page.Section.ShowAll();
            await page.SettleAsync();
            var edits = page.Rows.Edits!;
            await Assert.That(edits.Type(1, Value, Difficult)).IsNull();
            var added = edits.Duplicate(0);
            await Assert.That(edits.Type(added, 0, "4")).IsNull();
            await Assert.That(await edits.DeleteAsync(last, 1, CancellationToken.None)).IsEqualTo(1);
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
            await Assert.That(page.Texts(key)).IsEqualTo("1 2 4");
            await Assert.That(page.Texts(column)).IsEqualTo($"{Difficult} {Difficult} {Difficult}");
            await Assert.That(page.Problems()).IsEmpty();
            await Assert.That(await page.ReadAsync("SELECT count(*) FROM kept")).IsEqualTo("0");
        });
    }

    /// <summary>A lost connection is explained, keeps the changes and is opened again by the next attempt.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.SqlServer)]
    public async Task SurvivesLostConnections(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        // The provider of SQL Server replaces a connection that waits in its pool without a word, so there a statement has to run when the server stops it.
        var isRunning = adapter is Servers.SqlServer;
        await using var other = scope.Session.OpenChannel();

        var name = $"lost_{Guid.NewGuid():N}";
        var session = await scope.AnotherAsync(scope.Details with { Extra = $"{scope.Details.Extra};Application Name={name}" });
        _ = await session.ExecuteAsync("CREATE TABLE facts (id integer PRIMARY KEY, v text); INSERT INTO facts VALUES (1, 'a');", CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Facts, scope.Schema));

            // The explorer still reads. When it uses the connection that is stopped, the rows get a new one and nothing fails here.
            for (var attempt = 0; attempt < Attempts && !page.Layout.Notice.IsVisible; attempt++)
            {
                await StopAsync(page.Rows.Pages.Refresh);
                await Interface.UntilAsync(() => page.Layout.Notice.IsVisible || page.Rows.Pages.Status.Value is { IsLoading: false, Error: null });
            }

            await Assert.That(page.Layout.Notice.Text).IsEqualTo("The server closed the connection. Try again to reconnect.");
            page.Click("Try again");
            await page.SettleAsync();
            await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
            await Assert.That(page.Texts("v")).IsEqualTo("a");
            await Assert.That(page.Rows.Edits!.Type(0, Value, "b")).IsNull();
            var saving = Task.CompletedTask;
            await StopAsync(() => saving = page.SaveAsync());
            await saving;
            await Assert.That(page.Message).Contains("The server closed the connection.").And.DoesNotContain("rollback");
            await Assert.That(page.Section.IsChanged).IsTrue();
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
            await Assert.That(await page.ReadAsync("SELECT v FROM facts")).IsEqualTo("b");

            async Task StopAsync(Action start)
            {
                if (!isRunning)
                {
                    _ = await TablePage.ReadAsync(scope.Session, $"SELECT count(pg_terminate_backend(pid, 5000)) FROM pg_stat_activity WHERE application_name = '{name}'");
                    start();
                    return;
                }

                _ = await ChannelReader.RunAsync(other, "BEGIN TRANSACTION; UPDATE facts WITH (TABLOCKX) SET v = v");
                start();
                _ = await TablePage.ReadAsync(scope.Session, StopBlocked.Replace("NAME", name, StringComparison.Ordinal));
                _ = await ChannelReader.RunAsync(other, "ROLLBACK");
            }
        });
    }

    /// <summary>The words of an enumeration are offered as a list, and a domain has the rules of its own type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KnowsPostgreSqlTypesOfUsers()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync(
            "CREATE TYPE mood AS ENUM ('sad', 'it''s ok'); CREATE DOMAIN amount AS int; CREATE TABLE facts (id amount PRIMARY KEY, v mood); INSERT INTO facts VALUES (1, 'sad');",
            CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Facts, scope.Schema));
            await Assert.That(string.Join('|', page.Rows.Choices(Value))).IsEqualTo("sad|it's ok");
            await Assert.That(page.Rows.Edits!.Type(0, 0, "x")).Contains("Enter a whole number");
            await Assert.That(page.Rows.Edits.Type(0, 0, "7")).IsNull();
            await Assert.That(page.Rows.Edits.Type(0, Value, "IT'S OK")).IsNull();
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
            await Assert.That(await page.ReadAsync("SELECT id || ' ' || v FROM facts")).IsEqualTo("7 it's ok");
        });
    }

    /// <summary>Every value looks as the server writes it, finds its own row and can be written back.</summary>
    /// <param name="type">Type of the column.</param>
    /// <param name="text">Stored value and its text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("mood", "ok")]
    [Arguments("mood[]", "{ok,sad}")]
    [Arguments("pair", "(1,x)")]
    [Arguments("span", "[1,2]")]
    [Arguments("amount", "5")]
    [Arguments("inet", "10.0.0.1/8")]
    [Arguments("inet", "10.0.0.1")]
    [Arguments("macaddr", "08:00:2b:01:02:03")]
    [Arguments("time with time zone", "10:11:12+02")]
    [Arguments("money", "12.34")]
    [Arguments("daterange", "[2024-01-01,2024-02-01)")]
    [Arguments("int4multirange", "{[1,3),[5,7)}")]
    [Arguments("jsonpath", "$.\"a\"")]
    [Arguments("xid", "5")]
    [Arguments("regclass", "pg_class")]
    public async Task ShowsPostgreSqlValues(string type, string text)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync($"{Script} CREATE TABLE facts (id integer PRIMARY KEY, v {type}); INSERT INTO facts VALUES (1, '{text}'), (2, NULL);", CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, Facts, scope.Schema));
            await Assert.That(page.Text(0, "v")).IsEqualTo(text);
            page.Select(0, "v");
            page.Section.FilterByValue(FilterOperator.Equal);
            await page.SettleAsync();
            await Assert.That(page.Texts("id")).IsEqualTo("1");
            page.Section.ShowAll();
            page.Section.Sort(Value, false, false);
            await page.SettleAsync();
            await Assert.That(page.Texts("id")).IsEqualTo("1 2");

            // Copies the value to the other row and then removes the first one, which compares both rows with what was read.
            await Assert.That(page.Rows.Edits!.Type(1, Value, page.Rows.Edits.Text(0, Value))).IsNull();
            await page.SaveAsync();
            await Assert.That(page.Rows.Edits.Set(0, Value, null)).IsNull();
            await page.SaveAsync();
            await Assert.That(page.Section.IsChanged).IsFalse().Because(page.Message);
            await Assert.That(page.Texts("v")).IsEqualTo($"{text} ");
        });
    }
}
