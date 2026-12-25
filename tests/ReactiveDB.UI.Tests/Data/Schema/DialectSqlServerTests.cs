// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the statements for SQL Server without a server.</summary>
public sealed class DialectSqlServerTests
{
    /// <summary>Schema of the tests.</summary>
    private const string Schema = "dbo";

    /// <summary>Whole number type.</summary>
    private const string Whole = "int";

    /// <summary>Text type.</summary>
    private const string Text = "nvarchar(20)";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Text column.</summary>
    private const string Name = "name";

    /// <summary>Number column with a default.</summary>
    private const string Size = "size";

    /// <summary>Table name with a closing bracket.</summary>
    private const string Items = "odd ]items";

    /// <summary>Statement that gives a routine another name.</summary>
    private const string Renamed = "EXEC sp_rename N'[dbo].[twice]', N'tw ice', N'OBJECT';";

    /// <summary>Rows to skip.</summary>
    private const long Offset = 20;

    /// <summary>Rows to return.</summary>
    private const int Count = 10;

    /// <summary>Bytes to write.</summary>
    private static readonly byte[] Bytes = [0, 1];

    /// <summary>Gets the stored definition.</summary>
    private static TableModel Stored { get; } = new(
        new(CatalogKind.Table, Items, Schema),
        [new(Id, Whole, true, IsIdentity: true), new(Name, Text), new(Size, Whole, false, "1")],
        [new("pk_items", true, [Id])],
        [new("fk_items", [Size], new(CatalogKind.Table, "sizes", Schema), [Id], "CASCADE", "RESTRICT")],
        [new("ck_items", "size > 0")],
        [new("ix_items", true, [Name], Filter: "name IS NOT NULL")]);

    /// <summary>Gets the definition that a form starts with.</summary>
    private static TableModel Edited => DialectEdit.Start(Stored);

    /// <summary>A table is created with every part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TablesAreCreated() => await Assert.That(Script(SqlDialects.SqlServer.Create(Stored))).IsEqualTo("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        CREATE TABLE [dbo].[odd ]]items] (
            [id] int NOT NULL IDENTITY(1,1),
            [name] nvarchar(20) NULL,
            [size] int NULL DEFAULT (1),
            CONSTRAINT [pk_items] PRIMARY KEY ([id]),
            CONSTRAINT [ck_items] CHECK (size > 0),
            CONSTRAINT [fk_items] FOREIGN KEY ([size]) REFERENCES [dbo].[sizes] ([id]) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX [ix_items] ON [dbo].[odd ]]items] ([name]) WHERE name IS NOT NULL;
        COMMIT;

        """);

    /// <summary>A default is removed by its generated name, and the parts that use a column are removed while its type changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypesChangeWithoutTheirDependents()
    {
        var steps = SqlDialects.SqlServer.Alter(Stored with { ForeignKeys = [] }, DialectEdit.Retype(Edited, Size, "bigint") with { ForeignKeys = [] });
        string[] expected =
        [
            "ALTER TABLE [dbo].[odd ]]items] DROP CONSTRAINT [ck_items]",
            "EXEC(N'DECLARE @sql nvarchar(max) = (SELECT N''ALTER TABLE [dbo].[odd ]]items] DROP CONSTRAINT '' + QUOTENAME(d.name) FROM sys.default_constraints AS d",
            "ALTER TABLE [dbo].[odd ]]items] ALTER COLUMN [size] bigint NULL",
            "ALTER TABLE [dbo].[odd ]]items] ADD DEFAULT (1) FOR [size]",
            "ALTER TABLE [dbo].[odd ]]items] ADD CONSTRAINT [ck_items] CHECK (size > 0)",
        ];
        await Assert.That(steps.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(steps[index].Sql).StartsWith(expected[index]);
        }

        await Assert.That(Script(steps)).Contains("OBJECT_ID(N''[dbo].[odd ]]items]'') AND c.name = N''size'');");
    }

    /// <summary>Names change through the system procedure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesChange()
    {
        var after = DialectEdit.Rename(Edited, Name, "it's") with
        {
            Item = Stored.Item with { Name = "plain", Schema = "sales" },
            Keys = [Stored.Keys[0] with { Name = "pk_plain" }],
            Indexes = [],
        };
        var script = Script(SqlDialects.SqlServer.Alter(Stored, after));
        await Assert.That(script).Contains("ALTER SCHEMA [sales] TRANSFER [dbo].[odd ]]items];");
        await Assert.That(script).Contains("EXEC sp_rename N'[sales].[odd ]]items]', N'plain', N'OBJECT';");
        await Assert.That(script).Contains("EXEC sp_rename N'[sales].[plain].[name]', N'it''s', N'COLUMN';");
        await Assert.That(script).Contains("EXEC sp_rename N'[sales].[pk_items]', N'pk_plain', N'OBJECT';");
        await Assert.That(script).Contains("DROP INDEX [ix_items] ON ");
        var renamed = SqlDialects.SqlServer.Alter(Stored, Edited with { Indexes = [Stored.Indexes[0] with { Name = "ix_names" }] });
        await Assert.That(renamed[0].Sql).IsEqualTo("EXEC sp_rename N'[dbo].[odd ]]items].[ix_items]', N'ix_names', N'INDEX'");
    }

    /// <summary>Columns are added with values for existing rows and removed after their default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsAreAddedAndRemoved()
    {
        var added = DialectEdit.Add(DialectEdit.Add(Edited, new("city", Text, false, "N'Oslo'")), new("twice", Whole, Computed: "size * 2"));
        var script = Script(SqlDialects.SqlServer.Alter(Stored, added));
        await Assert.That(script).Contains("ADD [city] nvarchar(20) NULL DEFAULT (N'Oslo') WITH VALUES;");
        await Assert.That(script).Contains("ADD [twice] AS (size * 2);");
        var removed = SqlDialects.SqlServer.Alter(Stored, DialectEdit.Drop(Edited, Size) with { Checks = [], ForeignKeys = [] });
        await Assert.That(removed[^1].Sql).IsEqualTo("ALTER TABLE [dbo].[odd ]]items] DROP COLUMN [size]");
        await Assert.That(removed[^1].LosesData).IsTrue();
        await Assert.That(Script(removed)).Contains("EXEC(N'DECLARE @sql");
    }

    /// <summary>Rows are read with national text, typed values and pages that need an order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowsAreRead()
    {
        var name = new ColumnFilter(Stored.Column(Name)!, FilterOperator.Contains, ["5%[a"]);
        var size = new ColumnFilter(Stored.Column(Size)!, FilterOperator.Equal, [Count]);
        const string columns = "SELECT [id], [name], [size] FROM [dbo].[odd ]]items]";
        await Assert.That(SqlDialects.SqlServer.Select(new(Stored, [size], [new(Name, true)]), Offset, Count))
            .IsEqualTo($"{columns} WHERE [size] = 10 ORDER BY [name] DESC, [id] OFFSET 20 ROWS FETCH NEXT 10 ROWS ONLY");
        await Assert.That(SqlDialects.SqlServer.Select(new(Stored with { Keys = [] }, [name], []), 0, Count))
            .IsEqualTo($"{columns} WHERE CONVERT(nvarchar(max), [name]) COLLATE Latin1_General_100_CI_AS LIKE N'%5!%![a%' ESCAPE '!' ORDER BY (SELECT NULL) OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY");
        await Assert.That(SqlDialects.SqlServer.Count(new(Stored, [], []))).IsEqualTo("SELECT COUNT_BIG(*) AS n FROM [dbo].[odd ]]items]");
    }

    /// <summary>Values are written in the type of their column.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="value">Value.</param>
    /// <param name="expected">Literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("nvarchar(20)", "it's é", "N'it''s é'")]
    [Arguments("varchar(20)", "plain", "'plain'")]
    [Arguments("varchar(20)", "é", "N'é'")]
    [Arguments("nvarchar(20)", "a\\\nb", "N'a\\' + N'\nb'")]
    [Arguments("bit", true, "1")]
    [Arguments("float", 0.1, "0.1E0")]
    [Arguments("real", 0.5F, "CAST(0.5E0 AS real)")]
    [Arguments("bigint", 5L, "5")]
    public async Task LiteralsFitTheirColumn(string type, object value, string expected) => await Assert.That(SqlDialects.SqlServer.Literal(value, type)).IsEqualTo(expected);

    /// <summary>Dates, identifiers and bytes are converted explicitly, so that no language setting changes them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatesDoNotDependOnTheLanguage()
    {
        var moment = new DateTime(2024, 2, 29, 1, 2, 3, 456, DateTimeKind.Unspecified);
        await Assert.That(SqlDialects.SqlServer.Literal(moment, "datetime")).IsEqualTo("CAST('2024-02-29T01:02:03.456' AS datetime)");
        await Assert.That(SqlDialects.SqlServer.Literal(moment, "datetime2")).IsEqualTo("CAST('2024-02-29T01:02:03.4560000' AS datetime2(7))");
        await Assert.That(SqlDialects.SqlServer.Literal(moment, "date")).IsEqualTo("CAST('2024-02-29' AS date)");
        await Assert.That(SqlDialects.SqlServer.Literal(new DateTimeOffset(moment, TimeSpan.Zero))).IsEqualTo("CAST('2024-02-29T01:02:03.4560000+00:00' AS datetimeoffset(7))");
        await Assert.That(SqlDialects.SqlServer.Literal(Guid.Empty)).IsEqualTo("CAST('00000000-0000-0000-0000-000000000000' AS uniqueidentifier)");
        await Assert.That(SqlDialects.SqlServer.Literal(Bytes)).IsEqualTo("0x0001");
    }

    /// <summary>Statements that must start a batch run on their own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectsAreWrapped()
    {
        var view = new TableModel(new(CatalogKind.View, "names", Schema), [], [], [], [], []) { Definition = "SELECT name FROM dbo.items WHERE name = 'x'" };
        await Assert.That(SqlDialects.SqlServer.Create(view)[0].Sql).IsEqualTo("EXEC(N'CREATE VIEW [dbo].[names] AS\nSELECT name FROM dbo.items WHERE name = ''x''')");
        await Assert.That(SqlDialects.SqlServer.Alter(view, view with { Definition = "SELECT 1 AS a" })[0].Sql).IsEqualTo("EXEC(N'CREATE OR ALTER VIEW [dbo].[names] AS\nSELECT 1 AS a')");
        await Assert.That(SqlDialects.SqlServer.Create(new SchemaObject(new(CatalogKind.Schema, "sales")))[0].Sql).IsEqualTo("EXEC(N'CREATE SCHEMA [sales]')");
        var sequence = new SchemaObject(new(CatalogKind.Sequence, "counter", Schema)) { Sequence = new() };
        await Assert.That(SqlDialects.SqlServer.Create(sequence)[0].Sql).IsEqualTo("CREATE SEQUENCE [dbo].[counter] START WITH 1 INCREMENT BY 1");
        await Assert.That(SqlDialects.SqlServer.Alter(sequence, sequence with { Sequence = new(1, Count) })[0].Sql)
            .IsEqualTo("ALTER SEQUENCE [dbo].[counter] INCREMENT BY 10 NO MINVALUE NO MAXVALUE NO CYCLE");
        var procedure = new CatalogItem(CatalogKind.Routine, "clean", Schema, "SQL_STORED_PROCEDURE");
        await Assert.That(SqlDialects.SqlServer.Drop(procedure).Sql).IsEqualTo("DROP PROCEDURE [dbo].[clean]");
        await Assert.That(SqlDialects.SqlServer.Drop(new(CatalogKind.Index, "ix", Schema) { Owner = "items" }).Sql).IsEqualTo("DROP INDEX [ix] ON [dbo].[items]");
    }

    /// <summary>Functions and procedures change in place, which keeps their rights, unless the server cannot turn one form into the other.</summary>
    /// <param name="stored">Stored statement.</param>
    /// <param name="statement">New statement.</param>
    /// <param name="expected">Script in one line.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        "create proc dbo.twice @returns int as select 1",
        "/* a */ create proc dbo.[tw ice] @returns int as select 2",
        $"{Renamed} EXEC(N'/* a */ CREATE OR ALTER proc dbo.[tw ice] @returns int as select 2');")]
    [Arguments(
        "CREATE FUNCTION twice() RETURNS int AS x",
        "/* b */ CREATE OR ALTER FUNCTION twice() RETURNS money AS y",
        $"{Renamed} EXEC(N'/* b */ CREATE OR ALTER FUNCTION twice() RETURNS money AS y');")]
    [Arguments("CREATE FUNCTION twice() RETURNS TABLE AS x", "ALTER FUNCTION twice() RETURNS TABLE AS y", $"{Renamed} EXEC(N'ALTER FUNCTION twice() RETURNS TABLE AS y');")]
    [Arguments(
        "CREATE FUNCTION twice() RETURNS @r TABLE (a int) AS x",
        "CREATE FUNCTION twice() RETURNS TABLE AS y",
        "DROP FUNCTION [dbo].[twice]; EXEC(N'CREATE FUNCTION twice() RETURNS TABLE AS y');")]
    [Arguments("CREATE FUNCTION twice() RETURNS int AS x", "CREATE PROCEDURE twice AS y", "DROP FUNCTION [dbo].[twice]; EXEC(N'CREATE PROCEDURE twice AS y');")]
    [Arguments("CREATE FUNCTION twice() RETURNS int AS x", "CREATE FUNCTION twice() RETURNS int AS x;", "")]
    public async Task RoutinesChangeInPlace(string stored, string statement, string expected)
    {
        var item = new CatalogItem(CatalogKind.Routine, "twice", Schema);
        var before = new SchemaObject(item) { Definition = stored };
        var steps = SqlDialects.SqlServer.Alter(before, new(item with { Name = "tw ice" }) { Definition = statement });
        await Assert.That(string.Join(' ', Array.ConvertAll([.. steps], static step => $"{step.Sql};"))).IsEqualTo(expected);
    }

    /// <summary>Joins steps.</summary>
    /// <param name="steps">Steps.</param>
    /// <returns>The script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Script(IReadOnlyList<DesignStep> steps) => SqlDialects.SqlServer.Script(steps);
}
