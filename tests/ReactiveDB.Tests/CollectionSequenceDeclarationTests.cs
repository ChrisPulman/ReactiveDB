// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sequence metadata without executing operand readers.</summary>
public sealed class CollectionSequenceDeclarationTests
{
    /// <summary>Checks numeric sequences and unknown or incompatible operands.</summary>
    /// <param name="type">Operand declaration, or null for a dynamic reader.</param>
    /// <param name="expected">Expected sequence declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "BIGINT[]")]
    [Arguments("SMALLINT", "BIGINT[]")]
    [Arguments("INTEGER", "BIGINT[]")]
    [Arguments("BIGINT", "BIGINT[]")]
    [Arguments("HUGEINT", "BIGINT[]")]
    [Arguments("UTINYINT", "BIGINT[]")]
    [Arguments("USMALLINT", "BIGINT[]")]
    [Arguments("UINTEGER", "BIGINT[]")]
    [Arguments("UBIGINT", "BIGINT[]")]
    [Arguments("UHUGEINT", "BIGINT[]")]
    [Arguments("FLOAT", "BIGINT[]")]
    [Arguments("DOUBLE", "BIGINT[]")]
    [Arguments("VARCHAR", null)]
    [Arguments(null, null)]
    public async Task NumericAndDynamic(string? type, string? expected)
    {
        foreach (var name in new[] { "RANGE", "GENERATE_SERIES" })
        {
            var read = SqlListSlices.Bind(name, [Operand(type)]);
            await Assert.That(SqlTypeInspection.Declaration(read)).IsEqualTo(expected);
        }
    }

    /// <summary>Checks endpoint promotion, zoned aliases, and temporal fallbacks.</summary>
    /// <param name="first">Start declaration.</param>
    /// <param name="last">Stop declaration.</param>
    /// <param name="step">Step declaration.</param>
    /// <param name="expected">Expected sequence declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE", "DATE", "INTERVAL", "TIMESTAMP[]")]
    [Arguments("DATE", "TIMESTAMP", "INTERVAL", "TIMESTAMP[]")]
    [Arguments("TIMESTAMP", "DATE", "INTERVAL", "TIMESTAMP[]")]
    [Arguments("TIMESTAMP", "TIMESTAMP", "INTERVAL", "TIMESTAMP[]")]
    [Arguments("TIMESTAMPTZ", "TIMESTAMPTZ", "INTERVAL", "TIMESTAMP WITH TIME ZONE[]")]
    [Arguments("TIMESTAMPTZ", "TIMESTAMP WITH TIME ZONE", "INTERVAL", "TIMESTAMP WITH TIME ZONE[]")]
    [Arguments("TIMESTAMP WITH TIME ZONE", "TIMESTAMPTZ", "INTERVAL", "TIMESTAMP WITH TIME ZONE[]")]
    [Arguments("TIMESTAMP WITH TIME ZONE", "TIMESTAMP WITH TIME ZONE", "INTERVAL", "TIMESTAMP WITH TIME ZONE[]")]
    [Arguments("DATE", "TIMESTAMPTZ", "INTERVAL", null)]
    [Arguments("TIMESTAMPTZ", "TIMESTAMP", "INTERVAL", null)]
    [Arguments("TIMESTAMP_NS", "TIMESTAMP_NS", "INTERVAL", null)]
    [Arguments(null, "DATE", "INTERVAL", null)]
    [Arguments("DATE", null, "INTERVAL", null)]
    [Arguments("DATE", "DATE", "INTEGER", null)]
    [Arguments("INTEGER", "INTEGER", "INTEGER", "BIGINT[]")]
    public async Task TemporalEndpoints(string? first, string? last, string step, string? expected)
    {
        var read = SqlListSlices.Bind("RANGE", [Operand(first), Operand(last), Operand(step)]);
        await Assert.That(SqlTypeInspection.Declaration(read)).IsEqualTo(expected);
    }

    /// <summary>Checks slice metadata for fixed, variable and dynamic sources.</summary>
    /// <param name="source">Source declaration.</param>
    /// <param name="expected">Expected slice declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER[4]", "INTEGER[]")]
    [Arguments("VARCHAR[]", "VARCHAR[]")]
    [Arguments("VARCHAR", "VARCHAR")]
    [Arguments("INTEGER", null)]
    [Arguments(null, null)]
    public async Task SliceSources(string? source, string? expected)
    {
        var read = SqlListSlices.Bind("LIST_SLICE", [Operand(source), Operand("INTEGER"), Operand("INTEGER")]);
        await Assert.That(SqlTypeInspection.Declaration(read)).IsEqualTo(expected);
    }

    /// <summary>Creates an operand that fails if metadata binding evaluates it.</summary>
    /// <param name="declaration">Optional static declaration.</param>
    /// <returns>An unevaluated operand reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Func<int, object?> Operand(string? declaration) =>
        SqlDeclaredReader<int>.Bind(static _ => throw new InvalidOperationException("Operand must not be evaluated."), declaration);
}
