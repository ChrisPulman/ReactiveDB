// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed and unsupported generated expressions and their resource limits.</summary>
public sealed class SqliteGeneratedParserErrorTests
{
    /// <summary>Expression nesting chosen beyond the supported limit.</summary>
    private const int ExcessiveDepth = 128;

    /// <summary>Length beyond the permitted expression text limit.</summary>
    private const int ExcessiveLength = 16_385;

    /// <summary>Malformed syntax and unsupported constructs fail at binding.</summary>
    /// <param name="sql">Invalid or unsupported expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'unterminated")]
    [Arguments("\"unterminated")]
    [Arguments("1 /* unterminated")]
    [Arguments("")]
    [Arguments("(")]
    [Arguments("1 +")]
    [Arguments("1 2")]
    [Arguments("(1 + 2")]
    [Arguments("1)")]
    [Arguments("1;")]
    [Arguments("1 = 1")]
    [Arguments("'a' | | 'b'")]
    [Arguments("'a' |/*comment*/| 'b'")]
    [Arguments("CASE WHEN 1 THEN 2 END")]
    [Arguments("source.value")]
    public async Task UnsupportedOrMalformedExpressionIsRejected(string sql) =>
        await Assert.That(() => SqliteGeneratedExpression.Bind(sql, static _ => static _ => null)).Throws<NotSupportedException>();

    /// <summary>Excessive nested parentheses, unary operators and binary nodes are rejected before evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveExpressionDepthIsRejected()
    {
        var parenthesized = $"{new string('(', ExcessiveDepth)}1{new string(')', ExcessiveDepth)}";
        var unary = $"{new string('+', ExcessiveDepth)}1";
        var binary = string.Join("+", Enumerable.Repeat("1", ExcessiveDepth));
        await Assert.That(() => SqliteGeneratedExpression.Bind(parenthesized, Resolve)).Throws<NotSupportedException>();
        await Assert.That(() => SqliteGeneratedExpression.Bind(unary, Resolve)).Throws<NotSupportedException>();
        await Assert.That(() => SqliteGeneratedExpression.Bind(binary, Resolve)).Throws<NotSupportedException>();
    }

    /// <summary>Expression text beyond the supported length is rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveTextLengthIsRejected()
    {
        var sql = $"1{new string(' ', ExcessiveLength)}";
        await Assert.That(() => SqliteGeneratedExpression.Bind(sql, Resolve)).Throws<NotSupportedException>();
    }

    /// <summary>Unknown column errors from the supplied resolver propagate to the caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResolverFailurePropagates() =>
        await Assert.That(static () => SqliteGeneratedExpression.Bind("missing_column", Resolve)).Throws<KeyNotFoundException>();

    /// <summary>Rejects every named column for error-path tests.</summary>
    /// <param name="name">Column identifier.</param>
    /// <returns>Never returns a column accessor.</returns>
    /// <exception cref="KeyNotFoundException">Every identifier is unknown.</exception>
    private static Func<SqliteLogicalRow, object?> Resolve(string name) => throw new KeyNotFoundException(name);
}
