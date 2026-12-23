// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks retained declarations for bracket slices and indices.</summary>
public sealed class BracketSliceSchemaTests
{
    /// <summary>Variable integer collection type.</summary>
    private const string IntegerList = "INTEGER[]";

    /// <summary>Fixed integer array type.</summary>
    private const string FixedArray = "INTEGER[3]";

    /// <summary>Scalar integer type.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Variable decimal collection type.</summary>
    private const string DecimalList = "DECIMAL(10,2)[]";

    /// <summary>Scalar decimal type.</summary>
    private const string DecimalType = "DECIMAL(10,2)";

    /// <summary>Text declaration.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Inclusive bracket slice.</summary>
    private const string Slice = "v[1:2]";

    /// <summary>One-based bracket index.</summary>
    private const string Index = "v[1]";

    /// <summary>Column name used by CTAS and description.</summary>
    private const string Value = "value";

    /// <summary>Empty and all-null inputs retain the element or slice result type.</summary>
    /// <param name="declaration">Source column declaration.</param>
    /// <param name="expression">Bracket expression.</param>
    /// <param name="expected">Expected materialized declaration.</param>
    /// <param name="nullRow">Whether the source contains a null row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerList, Slice, IntegerList, false)]
    [Arguments(IntegerList, Slice, IntegerList, true)]
    [Arguments(IntegerList, Index, Integer, false)]
    [Arguments(IntegerList, Index, Integer, true)]
    [Arguments(DecimalList, Slice, DecimalList, false)]
    [Arguments(DecimalList, Slice, DecimalList, true)]
    [Arguments(DecimalList, Index, DecimalType, false)]
    [Arguments(DecimalList, Index, DecimalType, true)]
    [Arguments(Text, Slice, Text, false)]
    [Arguments(Text, Slice, Text, true)]
    [Arguments(Text, Index, Text, false)]
    [Arguments(Text, Index, Text, true)]
    [Arguments(Text, "list_slice(v,1,2)", Text, true)]
    [Arguments(Text, "array_slice(v,1,2)", Text, false)]
    [Arguments(Text, "list_extract(v,1)", Text, true)]
    [Arguments(Text, "array_extract(v,1)", Text, false)]
    [Arguments(FixedArray, Slice, IntegerList, false)]
    [Arguments(FixedArray, Slice, IntegerList, true)]
    [Arguments(FixedArray, Index, Integer, false)]
    [Arguments(FixedArray, Index, Integer, true)]
    public async Task EmptyAndNullCtasPreservesType(string declaration, string expression, string expected, bool nullRow)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE source (v {declaration})", token);
        if (nullRow)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", token);
        }

        _ = await db.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {expression} AS value FROM source", token);
        var schema = await db.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(expected);
        var rows = await db.Current.QuerySql("SELECT value FROM result", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(nullRow ? 1 : 0);
        if (nullRow)
        {
            await Assert.That(rows[0][Value]).IsNull();
        }
    }

    /// <summary>Materialized slices preserve values and fixed-array slices have variable width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PopulatedValuesRemainCorrect()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (numbers INTEGER[], amounts DECIMAL(10,2)[], label VARCHAR, fixed INTEGER[3])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES ([1,2,3], [1.25,2.50,3.75], 'a😀b', [4,5,6])", token);
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE result AS SELECT numbers[2:3] AS nums, amounts[2] AS amount, label[2:3] AS text_slice, "
            + "label[2] AS text_index, fixed[2:3] AS fixed_slice FROM source",
            token);
        var row = await db.Current.QuerySql("SELECT * FROM result", token).SingleAsync();
        var numbers = (IList)row["nums"]!;
        var fixedSlice = (IList)row["fixed_slice"]!;
        const int pair = 2;
        const int third = 3;
        const int fifth = 5;
        const int sixth = 6;
        const decimal amount = 2.50M;
        await Assert.That(numbers.Count).IsEqualTo(pair);
        await Assert.That(numbers[0]).IsEqualTo(pair);
        await Assert.That(numbers[1]).IsEqualTo(third);
        await Assert.That(row["amount"]).IsEqualTo(amount);
        await Assert.That(row["text_slice"]).IsEqualTo("😀b");
        await Assert.That(row["text_index"]).IsEqualTo("😀");
        await Assert.That(fixedSlice.Count).IsEqualTo(pair);
        await Assert.That(fixedSlice[0]).IsEqualTo(fifth);
        await Assert.That(fixedSlice[1]).IsEqualTo(sixth);
        var fields = await db.Current.QuerySql("DESCRIBE result", token).ToArrayAsync();
        const int fixedPosition = 4;
        await Assert.That(fields[fixedPosition]["column_type"]).IsEqualTo(IntegerList);
    }
}
