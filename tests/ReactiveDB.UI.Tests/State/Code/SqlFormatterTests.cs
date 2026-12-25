// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.State.Code.Formatting;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks the arrangement of SQL over lines.</summary>
public sealed class SqlFormatterTests
{
    /// <summary>Query with words that only SQL Server has.</summary>
    private const string ServerQuery =
        "select top (3) [id],p.[price] as [the price] from [items] a cross apply(select max(price) as price from prices where item_id=a.id) p where p.price>@@trancount order by a.id";

    /// <summary>Queries whose rows are compared before and after the arrangement.</summary>
    private static readonly string[] Queries =
    [
        """
        select a.id,a.name,b.total from items a left outer join (select item_id,sum(price*2) as total from prices where price>=1 and price<>99
        group by item_id having count(*)>0) b on b.item_id=a.id and b.total>0 where a.name like 'x%' or a.id between 1 and 3 order by a.id desc,a.name limit 10
        """,
        """
        with big as (select id from items where id>1), small as (select id from items where id<=1)
        select 'big' as kind,count(*) as n from big union all select 'small' as kind,count(*) as n from small order by 1
        """,
        """
        select case when id=1 then 'one' when id=2 then 'two and more words that need some room' when id in (3,4,5,6) then 'some' else 'many of them, really' end as word -- a comment
        , id /* inside */ from items -- the end
         order by id
        """,
        "select id from items where id in (1,2,3) and not exists (select 1 from prices where prices.item_id=items.id and price>1000) order by id",
        "select count(*) as n, -5 as m, 2--1\n+1 as k from items",
    ];

    /// <summary>Statements get a line for each clause and keep their words.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("select a,b from t where a=1", "select a, b\nfrom t\nwhere a = 1")]
    [Arguments("SELECT 1;SELECT 2", "SELECT 1;\n\nSELECT 2")]
    [Arguments("SELECT a FROM t LEFT JOIN u ON u.id=t.id", "SELECT a\nFROM t\nLEFT JOIN u ON u.id = t.id")]
    [Arguments("update t set a=1,b=2 where c", "update t\nset a = 1, b = 2\nwhere c")]
    [Arguments("insert into t(a,b) values(1,2),(3,4)", "insert into t(a, b)\nvalues(1, 2), (3, 4)")]
    [Arguments("SELECT a->>'b', c::int, $1, d[1:2] FROM t", "SELECT a->>'b', c::int, $1, d[1:2]\nFROM t")]
    [Arguments("CREATE FUNCTION f() RETURNS int AS $$ SELECT  1 $$ LANGUAGE sql", "CREATE FUNCTION f() RETURNS int AS $$ SELECT  1 $$ LANGUAGE sql")]
    [Arguments("SELECT a -- first\n, b FROM t", "SELECT\n    a -- first\n    , b\nFROM t")]
    [Arguments("SELECT a IS DISTINCT FROM b FROM t", "SELECT a IS DISTINCT FROM b\nFROM t")]
    [Arguments("SELECT 'a'\n'b'", "SELECT 'a'\n'b'")]
    public async Task ArrangesClauses(string sql, string expected) => await Assert.That(SqlFormatter.Format(CodeSyntax.PostgreSql, sql)).IsEqualTo(expected);

    /// <summary>Clauses that are too long get a line for each part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BreaksLongClauses()
    {
        const string sql = """
            SELECT customers.name, customers.address, customers.telephone, sum(orders.total) AS revenue, max(orders.id) FROM customers
            WHERE customers.name LIKE 'A%' AND customers.address BETWEEN 'a' AND 'b' AND customers.telephone = '555' AND id > 5
            """;
        const string expected = """
            SELECT
                customers.name,
                customers.address,
                customers.telephone,
                sum(orders.total) AS revenue,
                max(orders.id)
            FROM customers
            WHERE customers.name LIKE 'A%'
                AND customers.address BETWEEN 'a' AND 'b'
                AND customers.telephone = '555'
                AND id > 5
            """;
        await Assert.That(SqlFormatter.Format(CodeSyntax.Native, sql)).IsEqualTo(expected.ReplaceLineEndings("\n"));
    }

    /// <summary>Arranging an arranged text changes nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsStable()
    {
        foreach (var sql in Queries)
        {
            var once = SqlFormatter.Format(CodeSyntax.PostgreSql, sql);
            await Assert.That(once).IsNotEqualTo(sql);
            await Assert.That(SqlFormatter.Format(CodeSyntax.PostgreSql, once)).IsEqualTo(once);
        }
    }

    /// <summary>Every source returns the same rows for an arranged query.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task RowsStayEqual(string source)
    {
        await using var scope = await Servers.OpenAsync(source);
        await CompareAsync(scope.Session, "INTEGER", "VARCHAR(20)");
    }

    /// <summary>ReactiveDB returns the same rows for an arranged query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NativeRowsStayEqual()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await CompareAsync(session, "INTEGER", "TEXT");
    }

    /// <summary>Compares the rows of every query before and after the arrangement.</summary>
    /// <param name="session">Source.</param>
    /// <param name="number">Type of numbers.</param>
    /// <param name="text">Type of texts.</param>
    /// <returns>Test completion.</returns>
    private static async Task CompareAsync(IDataSession session, string number, string text)
    {
        _ = await session.ExecuteAsync($"CREATE TABLE items(id {number}, name {text})", CancellationToken.None);
        _ = await session.ExecuteAsync($"CREATE TABLE prices(item_id {number}, price {number})", CancellationToken.None);
        _ = await session.ExecuteAsync("INSERT INTO items VALUES (1, 'x1'), (2, 'x2'), (3, 'y3'), (4, 'x4')", CancellationToken.None);
        _ = await session.ExecuteAsync("INSERT INTO prices VALUES (1, 5), (2, 7), (2, 99), (4, 2000)", CancellationToken.None);
        var syntax = CodeSyntax.For(session);
        foreach (var query in session.Adapter is Servers.SqlServer ? [.. Queries, ServerQuery] : Queries)
        {
            var sql = session.Adapter is Servers.SqlServer ? query.Replace(" limit 10", " offset 0 rows fetch next 10 rows only", StringComparison.Ordinal) : query;
            var before = await RowsAsync(session, sql);
            await Assert.That(before).IsNotEmpty();
            await Assert.That(await RowsAsync(session, SqlFormatter.Format(syntax, sql))).IsEqualTo(before);
        }
    }

    /// <summary>Reads the rows of a query as text.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The rows.</returns>
    private static async Task<string> RowsAsync(IDataSession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, CancellationToken.None);
        var rows = new List<string>();
        await foreach (var row in result.Rows!.Rows)
        {
            rows.Add(string.Join('|', row));
        }

        return string.Join('\n', rows);
    }
}
