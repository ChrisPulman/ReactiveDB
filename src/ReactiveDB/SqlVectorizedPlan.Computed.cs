// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compiles arithmetic only when every intermediate has the same DOUBLE semantics as the row engine.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Bounds recursion and rented storage for expression trees.</summary>
    private const int MaximumSteps = 64;

    /// <summary>Operations in dependency order, absent for direct scans.</summary>
    private List<Calculation>? _steps;

    /// <summary>Final calculation index plus one by projection position, zero for stored fields.</summary>
    private int[]? _outputs;

    /// <summary>Gets a value indicating whether computed output buffers are needed.</summary>
    internal bool Computed => _outputs is not null;

    /// <summary>Creates independent storage for each enumeration.</summary>
    /// <returns>Temporary storage or null for direct projections.</returns>
    private SqlComputedBatch? CreateBatch() => _steps is null ? null : new(_steps, _outputs ?? [], _mode);

    /// <summary>Checks a projection and records its final operation.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="reader">Bound projection reader.</param>
    /// <param name="index">Output position.</param>
    /// <param name="count">Projection width.</param>
    /// <returns>Whether the output can be produced by this scan.</returns>
    private bool BindOutput<T>(Func<T, object?> reader, int index, int count)
    {
        if (IsColumn(_layout, reader))
        {
            return true;
        }

        if (reader.Target is not SqlBinaryReader<T> expression)
        {
            return false;
        }

        _steps ??= [];
        _outputs ??= new int[count];
        var result = BindCalculation(expression, 0);
        _outputs[index] = result + 1;
        return result >= 0;
    }

    /// <summary>Requires floating point promotion at this node before accepting the operation.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="expression">Bound arithmetic expression.</param>
    /// <param name="depth">Current tree depth.</param>
    /// <returns>Step index or minus one to retain scalar execution.</returns>
    private int BindCalculation<T>(SqlBinaryReader<T> expression, int depth)
    {
        if (depth >= MaximumSteps || expression.Operation is not ("+" or "-" or "*" or "/"))
        {
            return -1;
        }

        var left = BindInput(expression.Left, depth);
        if (left < 0)
        {
            return -1;
        }

        var right = BindInput(expression.Right, depth);
        return right < 0 || !Promotes(left, right, expression.Operation)
            ? -1
            : AddStep(new(expression.Operation, left, right, true, 0));
    }

    /// <summary>Checks promotion without changing checked integer subexpressions.</summary>
    /// <param name="left">First instruction.</param>
    /// <param name="right">Second instruction.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Whether SQL computes the result in double precision.</returns>
    private bool Promotes(int left, int right, string operation) => operation == "/" || _steps![left].Floating || _steps[right].Floating;

    /// <summary>Resolves a child expression, a numeric literal or a verified stored selector.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="reader">Operand selector.</param>
    /// <param name="depth">Parent expression depth.</param>
    /// <returns>Step index or minus one for unsupported sources.</returns>
    private int BindInput<T>(Func<T, object?> reader, int depth)
    {
        if (reader.Target is SqlBinaryReader<T> nested)
        {
            return BindCalculation(nested, depth + 1);
        }

        if (reader.Target is SqlLiteralReader<T> { Value: int or long or double or decimal or ExactDecimal } literal)
        {
            return AddStep(new(null, -1, -1, literal.Value is double, SqlWideMath.ToDouble(literal.Value)));
        }

        var slot = Slot(reader, false);
        return slot < 0 ? -1 : AddStep(new(null, slot, -1, _columns[slot].Kind == SqlVectorizedKind.Double, 0));
    }

    /// <summary>Appends a bounded instruction.</summary>
    /// <param name="step">Input or arithmetic operation.</param>
    /// <returns>Result slot or minus one if the plan is too large.</returns>
    private int AddStep(in Calculation step)
    {
        if (_steps!.Count >= MaximumSteps)
        {
            return -1;
        }

        _steps.Add(step);
        return _steps.Count - 1;
    }

    /// <summary>Describes an operand or one binary instruction.</summary>
    /// <param name="Operation">Operator or null for an input.</param>
    /// <param name="Left">Left operand or source slot, negative for literals.</param>
    /// <param name="Right">Right operand.</param>
    /// <param name="Floating">Whether this value promotes arithmetic to DOUBLE.</param>
    /// <param name="Literal">Numeric constant converted once at bind time.</param>
    internal readonly record struct Calculation(string? Operation, int Left, int Right, bool Floating, double Literal);
}
