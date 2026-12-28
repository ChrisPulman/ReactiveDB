// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises generated expression graph binding without executing database writes.</summary>
public sealed class SqlGenerationBindingTests
{
    /// <summary>Expected input.</summary>
    private const string Input = "a INTEGER";

    /// <summary>Expected first position.</summary>
    private const int FirstPosition = 2;

    /// <summary>Expected computed.</summary>
    private const int Computed = 7;

    /// <summary>Expected combined.</summary>
    private const long Combined = 9L;

    /// <summary>Forward references infer types only after their dependencies are bound.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdersForwardDependenciesAsync()
    {
        var columns = Columns(Input, "c GENERATED ALWAYS AS (b + 1)", "b GENERATED ALWAYS AS (a * 2)", "d BIGINT GENERATED ALWAYS AS (b + a)");
        var bound = SqlGeneration.Bind(columns);
        const int inputValue = 3;
        await Assert.That(bound.Length).IsEqualTo(inputValue);
        await Assert.That(bound[0].Position).IsEqualTo(FirstPosition);
        await Assert.That(bound[1].Position).IsEqualTo(1);
        var row = new SqlRecord(1, [inputValue, null, null, null]);
        foreach (var item in bound)
        {
            row.Values[item.Position] = columns[item.Position].ConvertValue(item.Evaluate(row));
        }

        await Assert.That(row.Values[1]).IsEqualTo(Computed);
        await Assert.That(row.Values[3]).IsEqualTo(Combined);
        await Assert.That(columns[1].TypeName).IsEqualTo("INTEGER");
    }

    /// <summary>Empty graphs and literal functions do not manufacture dependencies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindsIndependentExpressionsAsync()
    {
        await Assert.That(SqlGeneration.Bind(Columns(Input)).Length).IsEqualTo(0);
        var bound = SqlGeneration.Bind(Columns("a VARCHAR", "b VARCHAR GENERATED ALWAYS AS (upper('select over random()'))"));
        await Assert.That(bound[0].Evaluate(new(1, [null, null]))).IsEqualTo("SELECT OVER RANDOM()");
    }

    /// <summary>Invalid graph and forbidden scalar constructs fail before rows are published.</summary>
    /// <param name="expression">Invalid generated scalar.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b + 1")]
    [Arguments("random()")]
    [Arguments("sum(a)")]
    [Arguments("(SELECT 1)")]
    [Arguments("row_number() OVER ()")]
    [Arguments("current_date")]
    [Arguments("now()")]
    [Arguments("@")]
    public async Task RejectsInvalidExpressionAsync(string expression) =>
        await Assert.That(() => SqlGeneration.Bind(Columns(Input, $"b INTEGER GENERATED ALWAYS AS ({expression})"))).Throws<FormatException>();

    /// <summary>Longer dependency cycles fail and unknown fields retain their binding diagnostic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCycleAndUnknownFieldAsync()
    {
        await Assert.That(static () => SqlGeneration.Bind(Columns("a INTEGER GENERATED ALWAYS AS (b)", "b INTEGER GENERATED ALWAYS AS (a)"))).Throws<FormatException>();
        await Assert.That(static () => SqlGeneration.Bind(Columns("a INTEGER GENERATED ALWAYS AS (missing)"))).Throws<ArgumentException>();
        await Assert.That(static () => SqlGeneration.Bind(Columns(Input, "b GENERATED ALWAYS AS (row(a, 1))"))).Throws<FormatException>();
    }

    /// <summary>Ensures unsupported modes and invalid declarations fail before publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesVirtualDeclarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE g (a INT, b INT GENERATED ALWAYS AS (a) STORED)", token)).Throws<FormatException>()
            .WithMessage("STORED generated columns are not supported.");
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE g (a INT, b INT GENERATED ALWAYS AS (a) DEFAULT 1)", token)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE g (a INT GENERATED ALWAYS AS (b), b INT GENERATED ALWAYS AS (a))", token)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("CREATE TABLE g (a INTEGER, b INTEGER GENERATED ALWAYS AS (a * 2), generated_label VARCHAR DEFAULT 'GENERATED')", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO g (a) VALUES (3)", token);
        _ = await db.ExecuteSqlAsync("UPDATE g SET a = 4", token);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, "SELECT b FROM g")).IsEqualTo("8");
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE g SET b = 5", token)).Throws<FormatException>();
    }

    /// <summary>Combines inferred references and checked conversion without publishing failed input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertsBeforePublishing()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE g (a INTEGER, b GENERATED ALWAYS AS (a), c TINYINT GENERATED ALWAYS AS (b + 1))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO g VALUES (NULL), (1)", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE g SET a = 127", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, "SELECT c FROM g WHERE c IS NOT NULL ORDER BY c")).IsEqualTo("2");
    }

    /// <summary>Creates declarations using the same parser as persistent layouts.</summary>
    /// <param name="declarations">Column declarations.</param>
    /// <returns>Parsed columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlColumn[] Columns(params string[] declarations) => Array.ConvertAll(declarations, static text => SqlColumn.TableField(text, [], []));
}
