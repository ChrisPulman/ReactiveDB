// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the configurable connective between adjacent search expressions.</summary>
public sealed class FullTextConnectiveTests
{
    /// <summary>The default and explicit conjunctive mode preserve implicit AND.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultUsesAnd()
    {
        var expected = new FullTextQueryNode("AND", string.Empty, new("Literal", "a", null, null), new("Literal", "b", null, null));
        await Assert.That(FullTextQueryParser.Parse("a b", CancellationToken.None)).IsEqualTo(expected);
    }

    /// <summary>Implicit OR has OR precedence while explicit operators retain their precedence.</summary>
    /// <param name="query">Search expression.</param>
    /// <param name="expected">Expected syntax tree.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a b", "(a OR b)")]
    [Arguments("a b AND c", "(a OR (b AND c))")]
    [Arguments("a AND b c", "((a AND b) OR c)")]
    [Arguments("a OR b AND c", "(a OR (b AND c))")]
    [Arguments("a (b OR c)", "(a OR (b OR c))")]
    [Arguments("a NOT \"green fox\"", "(a OR NOT[phrase:green fox])")]
    [Arguments("\"AND\" b", "(phrase:AND OR b)")]
    public async Task DisjunctiveAdjacency(string query, string expected)
    {
        var node = FullTextQueryParser.Parse(query, CancellationToken.None, false);
        await Assert.That(Describe(node)).IsEqualTo(expected);
    }

    /// <summary>Renders the tree for precedence assertions.</summary>
    /// <param name="node">Syntax node.</param>
    /// <returns>Tree description.</returns>
    private static string Describe(FullTextQueryNode node) => node.Kind switch
    {
        "Literal" => node.Text,
        "Phrase" => $"phrase:{node.Text}",
        "NOT" => $"NOT[{Describe(node.Left!)}]",
        _ => $"({Describe(node.Left!)} {node.Kind} {Describe(node.Right!)})",
    };
}
