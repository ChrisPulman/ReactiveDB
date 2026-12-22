// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list relation rewriting at SQL token boundaries.</summary>
public sealed class SqlListRelationSyntaxTests
{
    /// <summary>Preserves quoted text while rewriting a real relation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedText()
    {
        const string sql = "SELECT 'it''s FROM UNNEST([1])', \"JOIN UNNEST([2])\" FROM UNNEST([3]) AS u(v)";
        const string expected = "SELECT 'it''s FROM UNNEST([1])', \"JOIN UNNEST([2])\" FROM (SELECT UNNEST([3]) AS unnest) AS u(v)";
        await Assert.That(SqlUnnestSyntax.Tables(sql)).IsEqualTo(expected);
    }

    /// <summary>Leaves comma-separated scalar calls unchanged outside a source list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarExpressions()
    {
        const string sql = "SELECT 1, UNNEST([1,2]), GENERATE_SUBSCRIPTS([3,4], 1) FROM items WHERE id IN (1, 2)";
        await Assert.That(SqlUnnestSyntax.Tables(sql)).IsEqualTo(sql);
    }

    /// <summary>Skips relation-shaped tokens inside a call already rewritten and continues afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedOverlappingTokens()
    {
        const string sql = "SELECT * FROM UNNEST((SELECT x FROM UNNEST([1]) AS nested(x))) AS a, GENERATE_SUBSCRIPTS([2], 1) AS b";
        const string expected = "SELECT * FROM (SELECT UNNEST((SELECT x FROM UNNEST([1]) AS nested(x))) AS unnest) AS a, (SELECT GENERATE_SUBSCRIPTS([2], 1) AS generate_subscripts) AS b";
        await Assert.That(SqlUnnestSyntax.Tables(sql)).IsEqualTo(expected);
    }

    /// <summary>Preserves mixed whitespace and case around lateral source calls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateralWhitespace()
    {
        const string sql = "SELECT * FROM items JOIN\n LaTeRaL\tUnNeSt ([1,2]) AS u(v) ON true,\tLATERAL\n generate_subscripts ([4], 1) AS s(i)";
        const string expected = "SELECT * FROM items JOIN\n LaTeRaL\t(SELECT UnNeSt ([1,2]) AS unnest) AS u(v) ON true,"
            + "\tLATERAL\n (SELECT generate_subscripts ([4], 1) AS generate_subscripts) AS s(i)";
        await Assert.That(SqlUnnestSyntax.Tables(sql)).IsEqualTo(expected);
    }
}
