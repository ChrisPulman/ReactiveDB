// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lexical formatting and scalar binding.</summary>
public sealed class SqlFormatTests
{
    /// <summary>Preserves tokens, comments and statement boundaries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Formatting()
    {
        const int sum = 3;
        foreach (var sql in new[]
        {
            string.Empty, "  ",
            "select 1",
            "select a from t where a=1",
            "select (a from t)",
            "select )",
            "select 'é''x', \"MiXeD\";select 2",
            "-- hi\nselect 1",
            "select 1/* hi */+2",
            "select - -1",
            "delete from missing; select 1",
            "select a group by a having a order by a limit 1 returning a union select 1",
        })
        {
            var formatted = SqlFormat.Format(sql, CancellationToken.None)!;
            await Assert.That(SqlFormat.Format(formatted, CancellationToken.None)).IsEqualTo(formatted);
            var expected = Words(sql);
            var actual = Words(formatted);
            await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }

        await GroupingAssertions.CheckAsync("SELECT format_sql('select 1')", [["SELECT 1"]]);
        await GroupingAssertions.CheckAsync("SELECT format_sql(NULL)", [[null]]);
        await GroupingAssertions.CheckAsync(SqlFormat.Format("select 1+2", CancellationToken.None)!, [[sum]]);
        await Assert.That(SqlFormat.Format(null, CancellationToken.None)).IsNull();
        await Assert.That(static () => SqlFormat.Format(1, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => SqlFormat.Format(string.Empty, new(true))).Throws<OperationCanceledException>();
        await Assert.That(SqlFormat.Bind<int>("other", [])).IsNull();
        await Assert.That(static () => SqlFormat.Bind<int>("FORMAT_SQL", [])).Throws<FormatException>();
    }

    /// <summary>Reads normalized lexical spellings.</summary>
    /// <param name="sql">Source SQL.</param>
    /// <returns>Ordered tokens.</returns>
    private static List<string> Words(string sql)
    {
        var words = new List<string>();
        foreach (var item in new SqlTokenize(sql).ReadTokens(CancellationToken.None))
        {
            words.Add(item.Category == "KEYWORD" ? item.Word.ToUpperInvariant() : item.Word);
        }

        return words;
    }
}
