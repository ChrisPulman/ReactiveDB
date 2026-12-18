// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Search syntax contracts.</summary>
public sealed class FullTextQueryParserTests
{
    /// <summary>Parser nesting bound.</summary>
    private const int NestingLimit = 64;

    /// <summary>Checks expression precedence and phrase preservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Precedence()
    {
        var node = FullTextQueryParser.Parse("red OR blue AND NOT \"green fox\"", CancellationToken.None);
        await Assert.That(node.Kind).IsEqualTo("OR");
        await Assert.That(node.Left!.Text).IsEqualTo("red");
        await Assert.That(node.Right!.Kind).IsEqualTo("AND");
        await Assert.That(node.Right.Right!.Left!.Text).IsEqualTo("green fox");
        await Assert.That(node.Right.Right.Left.Kind).IsEqualTo("Phrase");
        await Assert.That(FullTextQueryParser.Parse("(a OR b) c", CancellationToken.None).Kind).IsEqualTo("AND");
        await Assert.That(FullTextQueryParser.Parse("\"OR\"", CancellationToken.None).Kind).IsEqualTo("Phrase");
    }

    /// <summary>Rejects incomplete expressions.</summary>
    /// <param name="query">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("a AND")]
    [Arguments("OR a")]
    [Arguments("(a")]
    [Arguments("a)")]
    [Arguments("()")]
    [Arguments("\"")]
    [Arguments("\"\"")]
    [Arguments("a OR OR b")]
    public async Task Malformed(string query) =>
        await Assert.That(() => FullTextQueryParser.Parse(query, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Bounds nesting and honors cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Guards()
    {
        await Assert.That(static () => FullTextQueryParser.Parse(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => FullTextQueryParser.Parse($"{new string('(', NestingLimit)}a{new string(')', NestingLimit)}", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => FullTextQueryParser.Parse("a", new(true))).Throws<OperationCanceledException>();
        await Assert.That(FullTextQueryParser.Parse("alpha beta", CancellationToken.None).Right!.Text).IsEqualTo("beta");
    }

    /// <summary>Bounds output height even when parser recursion stays shallow.</summary>
    /// <param name="separator">Explicit or implicit boolean separator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" OR ")]
    [Arguments(" ")]
    public async Task FlatChainsAreBounded(string separator)
    {
        const int LargeTermCount = 100_000;
        var excessive = string.Join(separator, Enumerable.Repeat("x", LargeTermCount));
        await Assert.That(() => FullTextQueryParser.Parse(excessive, CancellationToken.None)).Throws<FormatException>();
        var boundary = string.Join(separator, Enumerable.Repeat("x", NestingLimit));
        await Assert.That(FullTextQueryParser.Parse(boundary, CancellationToken.None).Height).IsEqualTo(NestingLimit);
    }
}
