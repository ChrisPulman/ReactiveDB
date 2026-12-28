// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compiles arithmetic with the same numeric promotion semantics as the row engine.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Bounds recursion and rented storage for expression trees.</summary>
    private const int MaximumSteps = 64;

    /// <summary>Operations in dependency order, absent for direct scans.</summary>
    private List<Calculation>? _steps;

    /// <summary>Number of fixed-point scratch slots required by this plan.</summary>
    private int _fixedSlots;

    /// <summary>Enables instruction reuse only while binding aggregate inputs.</summary>
    private bool _reuseCalculations;

    /// <summary>Final calculation index plus one by projection position, zero for stored fields.</summary>
    private int[]? _outputs;

    /// <summary>Gets a value indicating whether computed output buffers are needed.</summary>
    internal bool Computed => _outputs is not null;

    /// <summary>Preserves literal precision until an operator selects floating point arithmetic.</summary>
    /// <param name="value">Validated numeric literal.</param>
    /// <returns>Constant instruction.</returns>
    private static Calculation Constant(object value) => value switch
    {
        int number => new(null, -1, -1, SqlVectorizedKind.Int32, 0, number),
        long number => new(null, -1, -1, SqlVectorizedKind.Int64, 0, number),
        double number => new(null, -1, -1, SqlVectorizedKind.Double, number),
        decimal number => new(null, -1, -1, null, SqlRealNumber.FromDecimal(number), Fixed: SqlFixedCalculation.Literal(number)),
        _ => new(null, -1, -1, null, SqlWideMath.ToDouble(value)),
    };

    /// <summary>Checks Boolean inputs before resolving integer or floating point promotion.</summary>
    /// <param name="left">Left calculation kind.</param>
    /// <param name="right">Right calculation kind.</param>
    /// <param name="operation">Binary operator.</param>
    /// <returns>The promoted type, or null for a scalar fallback.</returns>
    private static SqlVectorizedKind? Promote(SqlVectorizedKind? left, SqlVectorizedKind? right, string operation) =>
        left == SqlVectorizedKind.Boolean || right == SqlVectorizedKind.Boolean ? null : PromoteNumeric(left, right, operation);

    /// <summary>Applies numeric promotion after excluding Boolean lanes.</summary>
    /// <param name="left">Left calculation kind.</param>
    /// <param name="right">Right calculation kind.</param>
    /// <param name="operation">Binary operator.</param>
    /// <returns>The promoted type, or null for a scalar fallback.</returns>
    private static SqlVectorizedKind? PromoteNumeric(SqlVectorizedKind? left, SqlVectorizedKind? right, string operation)
    {
        if (operation == "/" || left == SqlVectorizedKind.Double || right == SqlVectorizedKind.Double)
        {
            return SqlVectorizedKind.Double;
        }

        if (left is null || right is null)
        {
            return null;
        }

        if (left == right && IsQuotient(operation))
        {
            return left;
        }

        return Wide(left.Value) || Wide(right.Value) ? SqlVectorizedKind.Int64 : SqlVectorizedKind.Int32;

        static bool Wide(SqlVectorizedKind kind) => kind is SqlVectorizedKind.Int64 or SqlVectorizedKind.UInt32;
    }

    /// <summary>Checks operations that retain matching integer widths.</summary>
    /// <param name="operation">Arithmetic token.</param>
    /// <returns>Whether both inputs can retain their declared type.</returns>
    private static bool IsQuotient(string operation) => operation is "//" or "%";

    /// <summary>Creates independent storage for each enumeration.</summary>
    /// <returns>Temporary storage or null for direct projections.</returns>
    private SqlComputedBatch? CreateBatch() => _steps is null ? null : new(_steps, _outputs ?? [], _mode, _fixedSlots);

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

        var declared = reader.Target as SqlDeclaredReader<T>;
        if ((declared?.Arithmetic ?? reader.Target as SqlBinaryReader<T>) is not { } expression)
        {
            return false;
        }

        _steps ??= [];
        _outputs ??= new int[count];
        var result = BindCalculation(expression, 0, declared is not null);
        _outputs[index] = result + 1;
        return result >= 0;
    }

    /// <summary>Determines the numeric result kind before accepting the operation.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="expression">Bound arithmetic expression.</param>
    /// <param name="depth">Current tree depth.</param>
    /// <param name="declared">Whether the fixed-point binder retained the original binary operation.</param>
    /// <returns>Step index or minus one to retain scalar execution.</returns>
    private int BindCalculation<T>(SqlBinaryReader<T> expression, int depth, bool declared = false)
    {
        if (depth >= MaximumSteps || (expression.Operation is not ("+" or "-" or "*" or "/") && !IsQuotient(expression.Operation)))
        {
            return -1;
        }

        var left = BindInput(expression.Left, depth);
        if (left < 0)
        {
            return -1;
        }

        var right = BindInput(expression.Right, depth);
        if (right < 0)
        {
            return -1;
        }

        var kind = Promote(_steps![left].Kind, _steps[right].Kind, expression.Operation);
        return kind is null
            ? BindFixed(expression.Operation, left, right, declared, expression.Limits)
            : AddStep(new(expression.Operation, left, right, kind, 0, StrictArithmetic: expression.Limits.StrictArithmetic, IeeeFloatingPointOps: expression.Limits.IeeeFloatingPointOps));
    }

    /// <summary>Binds declared arithmetic only when the result can be represented exactly.</summary>
    /// <param name="operation">Operator token.</param>
    /// <param name="left">Left instruction.</param>
    /// <param name="right">Right instruction.</param>
    /// <param name="declared">Whether the binder verified the fixed-point operands.</param>
    /// <param name="limits">Arithmetic settings captured during binding.</param>
    /// <returns>Instruction index or minus one to use the row evaluator.</returns>
    private int BindFixed(string operation, int left, int right, bool declared, SqlStatementLimits limits)
    {
        if (!declared)
        {
            return -1;
        }

        if (operation == "//")
        {
            return AddStep(new(operation, left, right, SqlVectorizedKind.Double, 0, StrictArithmetic: limits.StrictArithmetic, IeeeFloatingPointOps: limits.IeeeFloatingPointOps));
        }

        var shape = SqlFixedCalculation.Bind(_steps![left], _steps[right], operation, _fixedSlots);
        if (shape is null)
        {
            return -1;
        }

        _fixedSlots++;
        return AddStep(new(operation, left, right, null, 0, Fixed: shape, StrictArithmetic: limits.StrictArithmetic, IeeeFloatingPointOps: limits.IeeeFloatingPointOps));
    }

    /// <summary>Resolves a child expression, a numeric literal or a verified stored selector.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="reader">Operand selector.</param>
    /// <param name="depth">Parent expression depth.</param>
    /// <returns>Step index or minus one for unsupported sources.</returns>
    private int BindInput<T>(Func<T, object?> reader, int depth)
    {
        if (reader.Target is SqlDeclaredReader<T> { Arithmetic: { } arithmetic })
        {
            return BindCalculation(arithmetic, depth + 1, true);
        }

        if (reader.Target is SqlBinaryReader<T> nested)
        {
            return BindCalculation(nested, depth + 1);
        }

        if (reader.Target is SqlLiteralReader<T> { Value: int or long or double or decimal or ExactDecimal } literal)
        {
            return AddStep(Constant(literal.Value));
        }

        var slot = Slot(reader, false);
        return slot < 0 ? -1 : AddStep(new(null, slot, -1, _columns[slot].Kind, 0));
    }

    /// <summary>Appends a bounded instruction.</summary>
    /// <param name="step">Input or arithmetic operation.</param>
    /// <returns>Result slot or minus one if the plan is too large.</returns>
    private int AddStep(in Calculation step)
    {
        var existing = _reuseCalculations ? FindStep(step) : -1;
        if (existing >= 0)
        {
            return existing;
        }

        if (_steps!.Count >= MaximumSteps)
        {
            return -1;
        }

        _steps.Add(step);
        return _steps.Count - 1;
    }

    /// <summary>Finds an identical instruction without rounding integer or floating literals.</summary>
    /// <param name="step">Candidate instruction.</param>
    /// <returns>The existing instruction index, or minus one.</returns>
    private int FindStep(in Calculation step)
    {
        for (var index = 0; index < _steps!.Count; index++)
        {
            var candidate = _steps[index];
            if (candidate.Operation == step.Operation && candidate.Left == step.Left && candidate.Right == step.Right
                && candidate.Kind == step.Kind && candidate.Integer == step.Integer && candidate.Fixed == step.Fixed
                && BitConverter.DoubleToInt64Bits(candidate.Literal) == BitConverter.DoubleToInt64Bits(step.Literal))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Describes an operand or one binary instruction.</summary>
    /// <param name="Operation">Operator or null for an input.</param>
    /// <param name="Left">Left operand or source slot, negative for literals.</param>
    /// <param name="Right">Right operand.</param>
    /// <param name="Kind">Normalized numeric kind, or null for a fixed-point value.</param>
    /// <param name="Literal">Numeric constant converted once at bind time.</param>
    /// <param name="Integer">Exact integer literal value.</param>
    /// <param name="Fixed">Optional exact decimal literal or computed layout.</param>
    /// <param name="StrictArithmetic">Whether zero exact divisors fail.</param>
    /// <param name="IeeeFloatingPointOps">Whether floating division uses IEEE zero behavior.</param>
    internal readonly record struct Calculation(
        string? Operation,
        int Left,
        int Right,
        SqlVectorizedKind? Kind,
        double Literal,
        long Integer = 0,
        SqlFixedCalculation? Fixed = null,
        bool StrictArithmetic = false,
        bool IeeeFloatingPointOps = true)
    {
        /// <summary>Gets the comparison domain of the leading key word.</summary>
        internal SqlVectorizedKind KeyKind => Kind ?? SqlVectorizedKind.Int64;
    }
}
