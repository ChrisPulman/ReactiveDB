// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Recursive map result inference.</summary>
public sealed class MapInferenceTests
{
    /// <summary>Nested converted value.</summary>
    private const int NestedValue = 3;

    /// <summary>Struct converted value.</summary>
    private const int StructValue = 2;

    /// <summary>Expected string-keyed map.</summary>
    private const string StringMap = "MAP(VARCHAR, INTEGER)";

    /// <summary>Expected integral map.</summary>
    private const string IntegerMap = "MAP(INTEGER, INTEGER)";

    /// <summary>Sample keys.</summary>
    private static readonly object?[] Keys = ["a"];

    /// <summary>Sample values.</summary>
    private static readonly object?[] Values = [1];

    /// <summary>Infers ordered map children without treating entries as rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Children()
    {
        await Assert.That(SqlTypeInfo.Describe("MAP(TEXT, INT)[]").Name).IsEqualTo("MAP(VARCHAR, INTEGER)[]");
        SqlInferredType type = default;
        type.Observe(SqlMap.Create(Keys, Values), 0);
        await Assert.That(type.Declaration()).IsEqualTo(StringMap);
        SqlInferredType empty = default;
        empty.Observe(SqlMap.Create(Array.Empty<object?>(), Array.Empty<object?>()), 0);
        await Assert.That(empty.Declaration()).IsEqualTo(IntegerMap);
    }

    /// <summary>Preserves declarations through SQL type introspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SqlTypes() => GroupingAssertions.CheckAsync(
        "SELECT TYPEOF(MAP(['a'],[1])), TYPEOF(MAP()), TYPEOF(MAP([1],[NULL])), TYPEOF(MAP_FROM_ENTRIES([STRUCT_PACK(k := 'a', v := 1)]))",
        [[StringMap, IntegerMap, IntegerMap, StringMap]]);

    /// <summary>Rejects maps beyond the composite nesting budget.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestingLimit()
    {
        object? value = 1;
        for (var depth = 0; depth <= SqlListType.MaximumDepth; depth++)
        {
            value = SqlMap.Create(Keys, new object?[] { value });
        }

        await Assert.That(SqlTypeInfo.Describe("MAP(TEXT, INT)[]").Name).IsEqualTo("MAP(VARCHAR, INTEGER)[]");
        SqlInferredType type = default;
        await Assert.That(() => type.Observe(value, 0)).Throws<FormatException>();
    }

    /// <summary>Converts nested map targets and supports tolerant failures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Casts() => GroupingAssertions.CheckAsync(
        "SELECT MAP_EXTRACT_VALUE(CAST(MAP(['1'], [MAP(['2'], ['3'])]) AS MAP(INTEGER, MAP(INTEGER, INTEGER))), 1)[2], "
        + "MAP_EXTRACT_VALUE(CAST(MAP([1], [STRUCT_PACK(a := '2')]) AS MAP(INTEGER, STRUCT(a INTEGER))), 1)['a'], TRY_CAST(42 AS MAP(INTEGER, INTEGER))",
        [[NestedValue, StructValue, null]]);

    /// <summary>Rejects invalid strict map conversions.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CAST(MAP(['1', '01'], [1, 2]) AS MAP(INTEGER, INTEGER))")]
    [Arguments("CAST(42 AS MAP(INTEGER, INTEGER))")]
    public async Task InvalidCast(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
