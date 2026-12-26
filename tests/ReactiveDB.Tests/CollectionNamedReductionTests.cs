// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata binding for direct and named list reductions.</summary>
public sealed class CollectionNamedReductionTests
{
    /// <summary>Declared integer list source.</summary>
    private const string IntegerList = "INTEGER[]";

    /// <summary>Named list aggregation function.</summary>
    private const string Named = "LIST_AGGREGATE";

    /// <summary>Checks known declarations and conservative fallback without reading a row.</summary>
    /// <param name="operation">Direct reduction function.</param>
    /// <param name="input">Source list declaration.</param>
    /// <param name="expected">Expected result declaration, if known.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIST_BOOL_AND", "VARCHAR[]", null)]
    [Arguments("LIST_BOOL_OR", "BOOLEAN[]", "BOOLEAN")]
    [Arguments("LIST_PRODUCT", "VARCHAR[]", null)]
    [Arguments("LIST_PRODUCT", IntegerList, "DOUBLE")]
    [Arguments("LIST_SUM", IntegerList, "HUGEINT")]
    [Arguments("LIST_AVG", IntegerList, "DOUBLE")]
    [Arguments("LIST_FIRST", IntegerList, "INTEGER")]
    [Arguments("LIST_ARBITRARY", IntegerList, "INTEGER")]
    [Arguments("LIST_LAST", IntegerList, "INTEGER")]
    [Arguments("LIST_ANY_VALUE", IntegerList, "INTEGER")]
    [Arguments("LIST_MODE", IntegerList, "INTEGER")]
    [Arguments("LIST_LIST", "INTEGER[2]", IntegerList)]
    public async Task DirectDeclarations(string operation, string input, string? expected)
    {
        var source = Source(input);
        var read = SqlListAggregate.Bind(operation, [source]);
        await Assert.That(read).IsNotNull();
        await Assert.That(SqlTypeInspection.Declaration(read!)).IsEqualTo(expected);
    }

    /// <summary>Resolves literal aggregate names and bounded extrema without evaluating operands.</summary>
    /// <param name="operation">Literal aggregate name.</param>
    /// <param name="limited">Whether an extrema limit is present.</param>
    /// <param name="expected">Expected declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("min", true, IntegerList)]
    [Arguments("max", true, IntegerList)]
    [Arguments("min", false, "INTEGER")]
    [Arguments("first", false, "INTEGER")]
    [Arguments("arbitrary", false, "INTEGER")]
    [Arguments("any_value", false, "INTEGER")]
    [Arguments("mode", false, "INTEGER")]
    [Arguments("list", false, IntegerList)]
    [Arguments("array_agg", false, IntegerList)]
    [Arguments("sum", false, "HUGEINT")]
    [Arguments("avg", false, "DOUBLE")]
    public async Task NamedDeclarations(string operation, bool limited, string? expected)
    {
        const int limit = 2;
        var args = new List<Func<int, object?>> { Source(IntegerList), new SqlLiteralReader<int>(operation).Read };
        if (limited)
        {
            args.Add(new SqlLiteralReader<int>(limit).Read);
        }

        var read = SqlListAggregate.Bind(Named, args);
        await Assert.That(read).IsNotNull();
        await Assert.That(SqlTypeInspection.Declaration(read!)).IsEqualTo(expected);
    }

    /// <summary>Declares a variant for a dynamic operation name and leaves an unknown element type undeclared.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicNameDeclaresVariant()
    {
        Func<int, object?> dynamicName = static _ => throw new InvalidOperationException();
        Func<int, object?> unknownList = static _ => throw new InvalidOperationException();
        var dynamic = SqlListAggregate.Bind(Named, [Source(IntegerList), dynamicName]);
        var unknown = SqlListAggregate.Bind(Named, [unknownList, new SqlLiteralReader<int>("min").Read]);
        await Assert.That(dynamic).IsNotNull();
        await Assert.That(unknown).IsNotNull();
        await Assert.That(SqlTypeInspection.Declaration(dynamic!)).IsEqualTo("VARIANT");
        await Assert.That(SqlTypeInspection.Declaration(unknown!)).IsNull();
    }

    /// <summary>Creates a declared list reader that fails if binding evaluates it.</summary>
    /// <param name="declaration">SQL list type.</param>
    /// <returns>A declared source reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Func<int, object?> Source(string declaration) =>
        SqlDeclaredReader<int>.Bind(static _ => throw new InvalidOperationException("Binding evaluated a row."), declaration);
}
