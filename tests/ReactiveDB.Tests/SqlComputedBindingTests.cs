// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the execution budget and validation boundaries of projected arithmetic.</summary>
public sealed class SqlComputedBindingTests
{
    /// <summary>Rejects inconsistent lengths and unbound operations before writing output.</summary>
    /// <param name="right">Right input length.</param>
    /// <param name="output">Output length.</param>
    /// <param name="operation">Kernel operation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 1, "+")]
    [Arguments(1, 0, "+")]
    [Arguments(1, 1, "unsupported")]
    public async Task InvalidKernel(int right, int output, string operation) =>
        await Assert.That(() => SqlComputedKernel.Evaluate([1D], new double[right], new double[output], operation, VectorExecution.Scalar)).Throws<ArgumentException>();

    /// <summary>Bounds both the nested tree and its compiled instruction count.</summary>
    /// <param name="depth">Number of nested additions.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(33)]
    [Arguments(65)]
    public async Task ExcessiveExpressionFallsBack(int depth)
    {
        var layout = new SqlLayout("d DOUBLE");
        var read = layout.Selectors["d"];
        var one = new SqlLiteralReader<SqlRecord>(1).Read;
        for (var index = 0; index < depth; index++)
        {
            read = new SqlBinaryReader<SqlRecord>(read, one, "+").Read;
        }

        var columns = new Dictionary<string, Func<SqlRecord, object?>>(StringComparer.OrdinalIgnoreCase) { ["x"] = read };
        await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNull();
    }

    /// <summary>Checks numeric and foreign constants without evaluating arbitrary readers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LiteralTypes()
    {
        var layout = new SqlLayout("d DOUBLE");
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(StringComparer.OrdinalIgnoreCase);
        object[] literals = [1, 1L, 1D, 1M, ExactDecimal.Parse("1.00000000000000000000000000000000")];
        foreach (var literal in literals)
        {
            columns["x"] = new SqlBinaryReader<SqlRecord>(layout.Selectors["d"], new SqlLiteralReader<SqlRecord>(literal).Read, "+").Read;
            await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNotNull();
        }

        columns["x"] = new SqlBinaryReader<SqlRecord>(layout.Selectors["d"], new SqlLiteralReader<SqlRecord>("1").Read, "+").Read;
        await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNull();
    }

    /// <summary>Exact arithmetic stays on the row engine when either child is a decimal literal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IntegerAndDecimalOperandsRequireExactArithmetic()
    {
        var layout = new SqlLayout("a INTEGER");
        var integer = layout.Selectors["a"];
        var fraction = new SqlLiteralReader<SqlRecord>(1M).Read;
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(StringComparer.OrdinalIgnoreCase);
        columns["x"] = new SqlBinaryReader<SqlRecord>(fraction, integer, "-").Read;
        await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNull();
        columns["x"] = new SqlBinaryReader<SqlRecord>(integer, fraction, "*").Read;
        await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNull();
        columns["x"] = new SqlBinaryReader<SqlRecord>(integer, fraction, "/").Read;
        await Assert.That(SqlVectorizedPlan.Select(layout, ["x"], columns, string.Empty)).IsNotNull();
    }
}
