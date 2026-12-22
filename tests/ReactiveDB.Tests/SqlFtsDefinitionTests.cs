// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks full-text definition validation and document construction.</summary>
public sealed class SqlFtsDefinitionTests
{
    /// <summary>Supported tokenizer version.</summary>
    private const int Version = 1;

    /// <summary>Checks wildcard and explicit text fields, including null and empty documents.</summary>
    /// <param name="wildcard">Whether to select every non-key text field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BuildsDocumentsFromTextFields(bool wildcard)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs (id VARCHAR, title VARCHAR, body VARCHAR, amount INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO docs VALUES ('keyonly', 'CAFÉ', 'fox', 5), ('second', NULL, 'bird', 9), ('empty', NULL, NULL, 0)", CancellationToken.None);
        var table = (SqlTable)db.Current.Tables["docs"];
        var fields = wildcard ? new[] { "*" } : new[] { "TITLE", "body" };
        var index = new SqlFtsDefinition("id", fields, Version, true, true).Build(table, CancellationToken.None);
        await Assert.That(Keys(index, "cafe AND fox")).IsEqualTo("keyonly");
        await Assert.That(Keys(index, "bird")).IsEqualTo("second");
        await Assert.That(Keys(index, "keyonly")).IsEqualTo(string.Empty);
        await Assert.That(Keys(index, "NOT cafe AND NOT bird")).IsEqualTo("empty");
    }

    /// <summary>Rejects missing, unknown, non-text and repeated field selections.</summary>
    /// <param name="key">Document key column.</param>
    /// <param name="fields">Selected field names.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("missing", new[] { "title" })]
    [Arguments("id", new string[] { })]
    [Arguments("id", new[] { "missing" })]
    [Arguments("id", new[] { "amount" })]
    [Arguments("id", new[] { "title", "TITLE" })]
    public async Task InvalidFieldsAreRejected(string key, string[] fields)
    {
        var table = new SqlTable("id VARCHAR, title VARCHAR, amount INTEGER");
        var definition = new SqlFtsDefinition(key, fields, Version, true, true);
        await Assert.That(() => definition.Build(table, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects wildcard selection when no non-key text fields exist.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyWildcardIsRejected()
    {
        var table = new SqlTable("id VARCHAR, amount INTEGER");
        var definition = new SqlFtsDefinition("id", ["*"], Version, true, true);
        await Assert.That(() => definition.Build(table, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects null and duplicate document keys while building.</summary>
    /// <param name="values">SQL rows with invalid keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(NULL, 'fox')")]
    [Arguments("(1, 'fox'), (1, 'bird')")]
    public async Task InvalidKeysAreRejected(string values)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE docs (id INTEGER, title VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO docs VALUES {values}", CancellationToken.None);
        var table = (SqlTable)db.Current.Tables["docs"];
        var definition = new SqlFtsDefinition("id", ["title"], Version, true, true);
        await Assert.That(() => definition.Build(table, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Observes cancellation before construction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationIsObserved()
    {
        var table = new SqlTable("id INTEGER, title VARCHAR");
        var definition = new SqlFtsDefinition("id", ["title"], Version, true, true);
        await Assert.That(() => definition.Build(table, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Returns matching keys in source order.</summary>
    /// <param name="index">Built index.</param>
    /// <param name="query">Search expression.</param>
    /// <returns>Comma-separated keys.</returns>
    private static string Keys(FullTextExpressionIndex index, string query)
    {
        var keys = new List<object>();
        foreach (var hit in index.Search(FullTextQueryParser.Parse(query, CancellationToken.None), 0, 0, CancellationToken.None))
        {
            keys.Add(hit.Key);
        }

        return string.Join(',', keys);
    }
}
