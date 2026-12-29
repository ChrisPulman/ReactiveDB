// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds integral range and generate_series sources without allocating an intermediate row per value.</summary>
/// <param name="start">First value.</param>
/// <param name="step">Nonzero increment.</param>
/// <param name="bound">Exclusive bound in extended precision.</param>
/// <param name="column">Name of the generated column.</param>
internal sealed partial class SqlSeries(long start, long step, Int128 bound, string column) : IAsyncEnumerable<long>
{
    /// <summary>Diagnostic for invalid integral series arguments.</summary>
    private const string InvalidBounds = "Expected one to three signed integers.";

    /// <summary>Inclusive series function.</summary>
    private const string GenerateSeriesName = "generate_series";

    /// <inheritdoc/>
    public async IAsyncEnumerator<long> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        for (var current = (Int128)start; Within(current); current += step)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await departure.Visit(cancellationToken);
            yield return (long)current;
        }
    }

    /// <summary>Checks whether a progression needs scalar expression binding.</summary>
    /// <param name="arguments">Source argument list.</param>
    /// <returns>Whether a bound expression is needed.</returns>
    internal static bool UsesScalarArguments(string arguments)
    {
        foreach (var part in arguments.AsSpan().Split(','))
        {
            if (!TryBound(arguments.AsSpan(part).Trim(), out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates a projected series or an unfiltered join input.</summary>
    /// <param name="statement">Bound FROM and JOIN syntax.</param>
    /// <param name="right">Use the right source.</param>
    /// <param name="projection">Projection to apply to the generated values.</param>
    /// <param name="cancellationToken">Scan cancellation.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <returns>Lazy sequence and output names.</returns>
    /// <exception cref="FormatException">Invalid argument list or unsupported function.</exception>
    /// <exception cref="NotSupportedException">A known external file, format or connector source is not available from SQL.</exception>
    internal static SqlResult Bind(Match statement, bool right, Match projection, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        var groups = statement.Groups;
        var name = groups[right ? "right" : "table"].Value.ToLowerInvariant();
        if (name == "sql_tokenize")
        {
            return SqlTokenize.Bind(statement, right, projection, queries, cancellationToken);
        }

        if (name == "repeat")
        {
            return BindRepeat(statement, right, projection, queries, cancellationToken);
        }

        if (!IsSeries(name))
        {
            throw SqlInterchangeRejection.TableFunction(name);
        }

        var arguments = groups[right ? "rightArgs" : "args"].Value;
        var alias = groups[right ? "rightColumn" : "column"].Value;
        var ordinality = groups[right ? "rightOrdinality" : "ordinality"].Success;
        SqlOrdinality.Validate(alias, ordinality);
        return SqlTemporalSeries.Applies(arguments)
            ? SqlTemporalSeries.Bind(arguments, name, alias, projection, queries, ordinality, cancellationToken)
            : BindProgression(arguments, name, alias, projection, queries, ordinality, cancellationToken);
    }

    /// <summary>Looks up an integer by testing the bounds and stride without enumerating the series.</summary>
    /// <param name="probe">Key from the current outer row.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>At most one matching integer.</returns>
    /// <exception cref="InvalidOperationException">Incompatible key type.</exception>
    internal async IAsyncEnumerable<long> Seek(Func<object?> probe, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (probe() is not { } value || (bound - start) * Math.Sign(step) <= 0)
        {
            yield break;
        }

        if (!SqlComparison.IsNumber(value))
        {
            throw new InvalidOperationException("A series key must be numeric.");
        }

        var number = SqlWideMath.ToDecimal(value);
        if (number is < long.MinValue or > long.MaxValue || decimal.Truncate(number) != number)
        {
            yield break;
        }

        var candidate = (long)number;
        var distance = (Int128)candidate - start;
        var direction = Math.Sign(step);
        if (distance * direction >= 0 && (bound - candidate) * direction > 0 && distance % step == 0)
        {
            yield return candidate;
        }
    }

    /// <summary>Computes exact aggregates from the two endpoints, including for descending progressions.</summary>
    /// <param name="operation">Validated aggregate name.</param>
    /// <param name="quantile">Optional exact quantile positions.</param>
    /// <returns>Scalar in the same representation as a streamed reduction.</returns>
    internal object? Reduce(string operation, SqlQuantile? quantile)
    {
        var width = (bound - start) * Math.Sign(step);
        var stride = Int128.Abs(step);
        var count = Int128.Max(0, (width + stride - 1) / stride);
        if (operation == SqlEntropy.Name)
        {
            return SqlEntropy.Uniform((double)count);
        }

        if (operation is "COUNT" or SqlApproxDistinct.Name)
        {
            return checked((long)count);
        }

        if (count > 0 && SqlDispersion.Supports(operation))
        {
            return SqlDispersion.Series(operation, (double)count, step);
        }

        if (count == 0)
        {
            return null;
        }

        if (SqlMoments.Supports(operation))
        {
            return SqlMoments.Series(operation, (double)count);
        }

        if (quantile is not null)
        {
            return quantile.Series(start, step, (decimal)count);
        }

        return operation == "PRODUCT" ? SqlProduct.Series(start, step, count) : ReduceEndpoints(operation, count);
    }

    /// <summary>Chooses a dependent scan when expressions require a preceding input.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <param name="name">Function name.</param>
    /// <param name="alias">Column aliases.</param>
    /// <param name="projection">Result projection.</param>
    /// <param name="queries">Correlated input context.</param>
    /// <param name="ordinality">Whether positions should be emitted.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Projected progression.</returns>
    private static SqlResult BindProgression(string arguments, string name, string alias, Match projection, SqlSubqueries? queries, bool ordinality, CancellationToken cancellationToken)
    {
        const int explicitStride = 3;
        var column = alias.Length == 0 ? name : alias;
        var readers = queries?.Outer is { } outer && UsesScalarArguments(arguments) ? BindReaders(arguments, outer) : null;
        if (readers is { Length: explicitStride })
        {
            var inferred = new InferredSeries(readers, name == GenerateSeriesName, cancellationToken);
            return BindInferred(inferred, name, alias, projection, queries, ordinality, cancellationToken);
        }

        IAsyncEnumerable<long> values = readers is null ? Create(Bounds(arguments), name, column) : new DependentSeries(readers, name, column);
        if (ordinality)
        {
            return SqlOrdinality.Bind(values, name, alias, projection, queries, "BIGINT", cancellationToken);
        }

        var columns = new Dictionary<string, Func<long, object?>> { [column] = SqlDeclaredReader<long>.Bind(static value => value, "BIGINT") };
        return SqlExtensions.Bind(values, projection, columns, cancellationToken, queries: queries);
    }

    /// <summary>Creates an integral progression from normalized bounds.</summary>
    /// <param name="bounds">Source bounds.</param>
    /// <param name="name">Function name.</param>
    /// <param name="column">Name of the generated column.</param>
    /// <returns>The unprojected progression.</returns>
    private static SqlSeries Create((long Start, long Stop, long Step, bool IsNull) bounds, string name, string column)
    {
        var exclusive = (Int128)bounds.Stop;
        if (name == GenerateSeriesName && !bounds.IsNull)
        {
            exclusive += Math.Sign(bounds.Step);
        }

        return new(bounds.Start, bounds.Step, exclusive, column);
    }

    /// <summary>Binds correlated scalar arguments once per query.</summary>
    /// <param name="arguments">Scalar argument list.</param>
    /// <param name="outer">Preceding inputs.</param>
    /// <returns>Readers for the current outer row.</returns>
    /// <exception cref="FormatException">Malformed argument count.</exception>
    private static Func<int, object?>[] BindReaders(string arguments, SqlCorrelation outer)
    {
        var terms = SqlGrammar.Split(arguments);
        const int maximum = 3;
        if (terms.Length > maximum)
        {
            throw new FormatException(InvalidBounds);
        }

        return Array.ConvertAll(terms, text => new SqlExpression<int>(text, [], predicate: true) { Outer = outer }.Bind());
    }

    /// <summary>Validates SQL integral values before opening a dependent progression.</summary>
    /// <param name="readers">Bound argument readers.</param>
    /// <returns>Bounds for the current inputs.</returns>
    /// <exception cref="FormatException">An argument is not a signed integer.</exception>
    private static (long Start, long Stop, long Step, bool IsNull) ScalarBounds(Func<int, object?>[] readers)
    {
        const int maximum = 3;
        Span<long> values = stackalloc long[maximum];
        var isNull = false;
        for (var index = 0; index < readers.Length; index++)
        {
            var value = readers[index](0);
            isNull |= value is null;
            values[index] = IntegerBound(value);
        }

        return NormalizeBounds(values[..readers.Length], isNull);
    }

    /// <summary>Parses signed 64-bit bounds and a nonzero step.</summary>
    /// <param name="arguments">Comma-separated integers.</param>
    /// <returns>Start, stop and increment.</returns>
    /// <exception cref="FormatException">Malformed integer or invalid step.</exception>
    private static (long Start, long Stop, long Step, bool IsNull) Bounds(string arguments)
    {
        const int maximum = 3;
        Span<long> bounds = stackalloc long[maximum];
        var count = 0;
        var isNull = false;
        foreach (var part in arguments.AsSpan().Split(','))
        {
            var value = arguments.AsSpan(part).Trim();
            var nullArgument = value.Equals("NULL", StringComparison.OrdinalIgnoreCase);
            isNull |= nullArgument;
            if (count == maximum || !TryBound(value, out bounds[count]))
            {
                throw new FormatException(InvalidBounds);
            }

            count++;
        }

        return NormalizeBounds(bounds[..count], isNull);
    }

    /// <summary>Reads a signed integer or a NULL literal.</summary>
    /// <param name="value">One argument.</param>
    /// <param name="bound">Parsed integer.</param>
    /// <returns>Whether the input is a supported literal.</returns>
    private static bool TryBound(ReadOnlySpan<char> value, out long bound) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out bound) || value.Equals("NULL", StringComparison.OrdinalIgnoreCase);

    /// <summary>Supplies default bounds and validates the requested step.</summary>
    /// <param name="bounds">One to three explicit values.</param>
    /// <param name="isNull">Whether any argument was NULL.</param>
    /// <returns>Normalized bounds.</returns>
    /// <exception cref="FormatException">An explicit step is zero.</exception>
    private static (long Start, long Stop, long Step, bool IsNull) NormalizeBounds(ReadOnlySpan<long> bounds, bool isNull)
    {
        const int stepIndex = 2;
        if (isNull)
        {
            return (0, 0, 1, true);
        }

        if (bounds.Length == 1)
        {
            return (0, bounds[0], 1, false);
        }

        var step = bounds.Length > stepIndex ? bounds[stepIndex] : 1;
        return step != 0 ? (bounds[0], bounds[1], step, false) : throw new FormatException("Series step cannot be zero.");
    }

    /// <summary>Recognizes the integral series source names.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Whether the name represents a series.</returns>
    private static bool IsSeries(string name) => name is "range" or GenerateSeriesName;

    /// <summary>Checks an extended-precision position against the exclusive endpoint.</summary>
    /// <param name="current">Current position.</param>
    /// <returns>Whether the position belongs to the series.</returns>
    private bool Within(Int128 current) => step > 0 ? current < bound : current > bound;

    /// <summary>Evaluates a nonempty progression from its first and last terms.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <param name="count">Number of terms.</param>
    /// <returns>Aggregate result.</returns>
    private object ReduceEndpoints(string operation, Int128 count)
    {
        const int divisor = 2;

        // Every element has frequency one, so the first value wins ties.
        if (operation == "MODE")
        {
            return start;
        }

        if (operation == "MAD")
        {
            const int quarters = 4;
            var distance = count % divisor == 0 ? (double)count / quarters : (double)((count + 1) / quarters);
            return distance * (double)Int128.Abs(step);
        }

        var last = (long)(start + ((count - 1) * step));
        var endpoints = (Int128)start + last;
        return operation == "MEDIAN" ? (double)endpoints / divisor : operation switch
        {
            "FIRST" or "ANY_VALUE" => (object)start,
            "LAST" => (object)last,
            "MIN" => (object)Math.Min(start, last),
            "MAX" => (object)Math.Max(start, last),
            "AVG" => (decimal)endpoints / divisor,
            _ => (decimal)(endpoints * count / divisor),
        };
    }

    /// <summary>Opens a progression using the current correlated row.</summary>
    /// <param name="readers">Bound argument expressions.</param>
    /// <param name="name">Function name.</param>
    /// <param name="column">Generated column.</param>
    private sealed class DependentSeries(Func<int, object?>[] readers, string name, string column) : IAsyncEnumerable<long>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<long> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Create(ScalarBounds(readers), name, column).GetAsyncEnumerator(cancellationToken);
        }
    }
}
