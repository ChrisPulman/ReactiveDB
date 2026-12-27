// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quoted labels and binding diagnostics at SQL expression boundaries.</summary>
public sealed class SqlBindingBoundaryTests
{
    /// <summary>Expands double-quoted capture labels and rejects an absent capture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedCaptureLabels()
    {
        var columns = new SqlColumns(new SqlStar(["amount"], ["amount"]));
        var projected = columns.Project(["COLUMNS('(amount)') AS \"picked \\1\""]);
        await Assert.That(projected.Count).IsEqualTo(1);
        await Assert.That(projected[0]).IsEqualTo("amount AS \"picked amount\"");
        await Assert.That(() => columns.Project(["COLUMNS('(amount)') AS \"picked \\2\""])).Throws<FormatException>();
    }

    /// <summary>Resolves encoded field segments and refuses an unknown field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EncodedStructField()
    {
        const string label = "first name";
        var literal = new SqlExpression<int>("({'first name': 1}).\"first name\"", []).Bind();
        await Assert.That(literal(0)).IsEqualTo(1);
        var schema = new SqlStructReader<int>([label], [static value => value], static value => value);
        var columns = new Dictionary<string, Func<int, object?>> { ["record"] = schema.Read };
        var read = SqlStructReader<int>.Resolve(columns, $"record.{SqlQuotedNames.Encode(label)}");
        await Assert.That(read).IsNotNull();
        await Assert.That(read?.Invoke(1)).IsEqualTo(1);
        await Assert.That(SqlStructReader<int>.Resolve(columns, $"record.{SqlQuotedNames.Encode("missing field")}")).IsNull();
    }

    /// <summary>Reports a missing collation name from the scalar binder itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollationName()
    {
        var read = new SqlExpression<int>("'value' COLLATE nocase", []).Bind();
        await Assert.That(read(0)).IsEqualTo("value");
        await Assert.That(static () => new SqlExpression<int>("'value' COLLATE", []).Bind()).Throws<FormatException>();
    }

    /// <summary>Allows a hidden aggregate key while rejecting invalid aggregate operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenAggregateOperand()
    {
        var db = new Database();
        const string valid = "SELECT k FROM (VALUES (1, 2), (2, 1)) t(k, v) GROUP BY k ORDER BY sum(v)";
        var rows = await db.Current.QuerySql(valid, CancellationToken.None).ToArrayAsync();
        const int two = 2;
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[0]["k"]).IsEqualTo(two);
        await Assert.That(rows[1]["k"]).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(() => db.Current.QuerySql("SELECT k FROM (VALUES (1, 2)) t(k, v) GROUP BY k ORDER BY sum(missing)", CancellationToken.None)).Throws<FormatException>();
    }
}
