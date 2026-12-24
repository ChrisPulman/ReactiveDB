// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks full-text field selection binding.</summary>
public sealed class SqlFtsSelectionTests
{
    /// <summary>Preserves declaration order and reuses complete definitions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Selection()
    {
        var layout = new SqlLayout("id INTEGER, title TEXT, body TEXT, extra TEXT");
        var definition = new SqlFtsDefinition("id", ["body", "title", "extra"], 1, true, true);
        var subset = definition.SelectFields(layout, " TITLE , BODY ");
        await Assert.That(string.Join(',', subset.Fields)).IsEqualTo("body,title");
        await Assert.That(definition.SelectFields(layout, "extra,title,body")).IsSameReferenceAs(definition);
        var wildcard = definition with { Fields = ["*"] };
        await Assert.That(wildcard.SelectFields(layout, "BODY,title,extra")).IsSameReferenceAs(wildcard);
        await Assert.That(string.Join(',', wildcard.SelectFields(layout, "extra,title").Fields)).IsEqualTo("title,extra");
    }

    /// <summary>Rejects malformed fields and columns outside the index.</summary>
    /// <param name="fields">Invalid selection.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("title,")]
    [Arguments(",title")]
    [Arguments("title,TITLE")]
    [Arguments("*")]
    [Arguments("id")]
    [Arguments("missing")]
    [Arguments("extra")]
    public async Task Invalid(string fields)
    {
        var layout = new SqlLayout("id INTEGER, title TEXT, extra TEXT");
        var definition = new SqlFtsDefinition("id", ["title"], 1, true, true);
        await Assert.That(() => definition.SelectFields(layout, fields)).Throws<FormatException>();
    }

    /// <summary>Excludes text keys and numeric columns from wildcard field selections.</summary>
    /// <param name="fields">Excluded selection.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("id")]
    [Arguments("count")]
    public async Task WildcardExclusions(string fields)
    {
        var layout = new SqlLayout("id TEXT, title TEXT, count INTEGER");
        var definition = new SqlFtsDefinition("id", ["*"], 1, true, true);
        await Assert.That(() => definition.SelectFields(layout, fields)).Throws<FormatException>();
    }
}
