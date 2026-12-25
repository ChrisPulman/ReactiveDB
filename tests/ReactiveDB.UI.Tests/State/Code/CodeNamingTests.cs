// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks how proposals write names for servers and SQLite.</summary>
public sealed class CodeNamingTests
{
    /// <summary>Language with the strictest names.</summary>
    private const string PostgreSql = nameof(CodeLanguage.PostgreSql);

    /// <summary>Words that a language can reserve, besides those that a server lists.</summary>
    private const string Words = "user order group select table index key value name type status date data level count first last window rows rank cube default check left end";

    /// <summary>Words that the documentation of SQL Server calls reserved. The server cannot list them.</summary>
    private const string ServerWords =
        """
        ADD ALL ALTER AND ANY AS ASC AUTHORIZATION BACKUP BEGIN BETWEEN BREAK BROWSE BULK BY CASCADE CASE CHECK CHECKPOINT CLOSE CLUSTERED COALESCE COLLATE COLUMN COMMIT COMPUTE
        CONSTRAINT CONTAINS CONTAINSTABLE CONTINUE CONVERT CREATE CROSS CURRENT CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP CURRENT_USER CURSOR DATABASE DBCC DEALLOCATE DECLARE
        DEFAULT DELETE DENY DESC DISK DISTINCT DISTRIBUTED DOUBLE DROP DUMP ELSE END ERRLVL ESCAPE EXCEPT EXEC EXECUTE EXISTS EXIT EXTERNAL FETCH FILE FILLFACTOR FOR FOREIGN
        FREETEXT FREETEXTTABLE FROM FULL FUNCTION GOTO GRANT GROUP HAVING HOLDLOCK IDENTITY IDENTITY_INSERT IDENTITYCOL IF IN INDEX INNER INSERT INTERSECT INTO IS JOIN KEY KILL
        LEFT LIKE LINENO LOAD MERGE NATIONAL NOCHECK NONCLUSTERED NOT NULL NULLIF OF OFF OFFSETS ON OPEN OPENDATASOURCE OPENQUERY OPENROWSET OPENXML OPTION OR ORDER OUTER OVER
        PERCENT PIVOT PLAN PRECISION PRIMARY PRINT PROC PROCEDURE PUBLIC RAISERROR READ READTEXT RECONFIGURE REFERENCES REPLICATION RESTORE RESTRICT RETURN REVERT REVOKE RIGHT
        ROLLBACK ROWCOUNT ROWGUIDCOL RULE SAVE SCHEMA SECURITYAUDIT SELECT SEMANTICKEYPHRASETABLE SEMANTICSIMILARITYDETAILSTABLE SEMANTICSIMILARITYTABLE SESSION_USER SET SETUSER
        SHUTDOWN SOME STATISTICS SYSTEM_USER TABLE TABLESAMPLE TEXTSIZE THEN TO TOP TRAN TRANSACTION TRIGGER TRUNCATE TRY_CONVERT TSEQUAL UNION UNIQUE UNPIVOT UPDATE UPDATETEXT USE
        USER VALUES VARYING VIEW WAITFOR WHEN WHERE WHILE WITH WITHIN WRITETEXT
        """;

    /// <summary>Names get quotes only where the source needs them.</summary>
    /// <param name="language">Language.</param>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <param name="expected">Expected first inserted text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(PostgreSql, "SELECT * FROM us|", "users")]
    [Arguments(PostgreSql, "SELECT * FROM Mix|", "\"Mixed\"")]
    [Arguments(PostgreSql, "SELECT * FROM ord|", "\"order\"")]
    [Arguments(PostgreSql, "SELECT * FROM inv|", "sales.invoices")]
    [Arguments(PostgreSql, "SELECT * FROM odd|", "\"odd name\"")]
    [Arguments(PostgreSql, "SELECT i| FROM users U JOIN sales.invoices V ON true", "U.id")]
    [Arguments(PostgreSql, "SELECT * FROM users U JOIN sales.invoices V ON |", "V.user_id = U.id")]
    [Arguments(PostgreSql, "SELECT U.gr| FROM users U", "\"group\"")]
    [Arguments(nameof(CodeLanguage.MySql), "SELECT * FROM us|", "users")]
    [Arguments(nameof(CodeLanguage.MySql), "SELECT * FROM ord|", "`order`")]
    [Arguments(nameof(CodeLanguage.Sqlite), "SELECT * FROM Mix|", "Mixed")]
    [Arguments(nameof(CodeLanguage.SqlServer), "SELECT * FROM ord|", "[order]")]
    [Arguments(nameof(CodeLanguage.SqlServer), "SELECT * FROM us|", "users")]
    public async Task QuotesOnlyWhereNeeded(string language, string sql, string expected)
    {
        var found = Find(CodeScannerTests.Syntax(language), sql);
        await Assert.That(found.Items[0].Insert).IsEqualTo(expected);
    }

    /// <summary>After a table only words that continue the statement are proposed, and none is selected, so that Enter keeps an alias.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <param name="expected">Every proposal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("select * from users c|", "cross")]
    [Arguments("select * from users wh|", "where")]
    [Arguments("select * from sales.invoices i, users j|", "join")]
    [Arguments("select * from (select 1 as id) h|", "having")]
    [Arguments("update users se|", "set;select;offset;intersect")]
    [Arguments("insert into users va|", "values")]
    [Arguments("select * from users u left join sales.invoices o|", "on;order;offset")]
    public async Task AliasIsNotReplaced(string sql, string expected)
    {
        var found = Find(CodeSyntax.PostgreSql, sql);
        await Assert.That(string.Join(';', ((List<CompletionItem>)[.. found.Items]).ConvertAll(static item => item.Insert))).IsEqualTo(expected);
    }

    /// <summary>Places that only look like the one after a table still offer everything.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <param name="expected">Expected first inserted text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("select * from users where id in (select 1) an|", "and")]
    [Arguments("select * from users u where na|", "name")]
    [Arguments("select na|, id from users", "name")]
    [Arguments("alter table users ad|", "add")]
    public async Task OtherPlacesStayComplete(string sql, string expected) => await Assert.That(Find(CodeSyntax.PostgreSql, sql).Items[0].Insert).IsEqualTo(expected);

    /// <summary>Data files are read with a function, and their columns are known behind it.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <param name="expected">Expected first inserted text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM pri|", "read_csv_auto('prices.csv')")]
    [Arguments("SELECT * FROM bud|", "budget")]
    [Arguments("SELECT p.it| FROM read_csv_auto('PRICES.csv', header = true) AS p", "item")]
    [Arguments("SELECT it| FROM read_csv_auto('prices.csv')", "item")]
    [Arguments("SELECT * FROM read_csv_auto('odd ''name''.csv') o WHERE o.|", "\"first name\"")]
    public async Task DataFilesAreRead(string sql, string expected)
    {
        var dialect = SqlDialects.Files(static item => item.Name.Contains('.', StringComparison.Ordinal) ? $"read_csv_auto({SqlName.Literal(item.Name)})" : item.Name);
        var catalog = new CodeCatalog([], [Table("prices.csv", null, "item", "price"), Table("odd 'name'.csv", null, "first name"), Table("budget", null, "id")], new([]));
        await Assert.That(Find(CodeSyntax.Native, dialect, catalog, sql).Items[0].Insert).IsEqualTo(expected);
    }

    /// <summary>Every name that is written without quotes is accepted by its source.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task BareNamesAreAccepted(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        var session = scope.Session;
        var syntax = CodeSyntax.For(session);
        var naming = new CodeNaming(syntax, session.Dialect);
        var names = new SortedSet<string>(Words.Split(' '), StringComparer.Ordinal);
        foreach (var language in (CodeSyntax[])[CodeSyntax.Native, CodeSyntax.Sqlite, CodeSyntax.PostgreSql, CodeSyntax.MySql, CodeSyntax.SqlServer])
        {
            names.UnionWith(((List<string>)[.. language.Words.Keywords, .. language.Words.Types]).ConvertAll(static word => word.ToLowerInvariant()));
        }

        if (adapter is Servers.SqlServer)
        {
            names.UnionWith(ServerWords.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }
        else if (adapter is not Servers.Sqlite)
        {
            // The others cannot list their words.
            var sql = adapter is Servers.PostgreSql ? "SELECT word FROM pg_get_keywords()" : "SELECT word FROM information_schema.keywords";
            await foreach (var row in (await session.ExecuteAsync(sql, CancellationToken.None)).Rows!.Rows)
            {
                _ = names.Add($"{row[0]}".ToLowerInvariant());
            }
        }

        var failures = new List<string>();
        var number = 0;
        foreach (var name in names)
        {
            if (naming.Table(name) != name || naming.Column(name) != name)
            {
                continue;
            }

            number++;
            try
            {
                _ = await session.ExecuteAsync(
                    $"""
                    CREATE TABLE {name} ({name} INTEGER); INSERT INTO {name} VALUES (1);
                    SELECT {name} FROM {name} WHERE {name} = 1 ORDER BY {name}; SELECT {name}.{name} FROM {name}; DROP TABLE {name}
                    """,
                    CancellationToken.None);
            }
            catch (Exception error)
            {
                failures.Add($"{name}: {error.Message}");
            }
        }

        await Assert.That(string.Join(Environment.NewLine, failures)).IsEmpty();
        await Assert.That(number).IsNotEqualTo(0);
    }

    /// <summary>Finds proposals over a prepared catalog.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <returns>The proposals.</returns>
    private static CompletionList Find(CodeSyntax syntax, string sql)
    {
        var dialect = syntax.Language switch
        {
            CodeLanguage.PostgreSql => SqlDialects.PostgreSql,
            CodeLanguage.MySql => SqlDialects.MySql,
            CodeLanguage.SqlServer => SqlDialects.SqlServer,
            _ => SqlDialects.Sqlite,
        };
        var users = Table("users", null, "id", "name", "group");
        var invoices = Table("invoices", "sales", "id", "user_id") with { ForeignKeys = [new("belongs", ["user_id"], users.Item, ["id"])] };
        var archived = users with { Item = users.Item with { Schema = "archive" }, Columns = [] };
        var catalog = new CodeCatalog([], [archived, users, invoices, Table("Mixed", null, "id"), Table("order", null, "id"), Table("odd name", null, "id")], new([]));
        return Find(syntax, dialect, catalog, sql);
    }

    /// <summary>Finds proposals over a catalog.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="catalog">Names of the source.</param>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <returns>The proposals.</returns>
    private static CompletionList Find(CodeSyntax syntax, ISqlDialect dialect, CodeCatalog catalog, string sql)
    {
        using var buffer = new CodeBuffer();
        var caret = sql.IndexOf('|', StringComparison.Ordinal);
        buffer.Load(sql.Remove(caret, 1));
        var excerpt = CodeExcerpt.Read(buffer.Text, new(buffer.Text, syntax), syntax, buffer.Text.Position(caret));
        return new CodeCompletion(syntax, dialect, catalog, null).Find(excerpt, true);
    }

    /// <summary>Describes a table.</summary>
    /// <param name="name">Name.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="columns">Names of the columns.</param>
    /// <returns>The table.</returns>
    private static TableModel Table(string name, string? schema, params string[] columns) =>
        new(new(CatalogKind.Table, name, schema), [.. ((List<string>)[.. columns]).ConvertAll(static column => new ColumnModel(column, "text"))], [], [], [], []);
}
