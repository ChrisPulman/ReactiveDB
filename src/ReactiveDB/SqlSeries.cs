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
    /// <inheritdoc/>
    public async IAsyncEnumerator<long> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var current = (Int128)start; Within(current); current += step)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return (long)current;
        }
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

        if (!IsSeries(name))
        {
            throw SqlInterchangeRejection.TableFunction(name);
        }

        var arguments = groups[right ? "rightArgs" : "args"].Value;
        var alias = groups[right ? "rightColumn" : "column"].Value;
        var ordinality = groups[right ? "rightOrdinality" : "ordinality"].Success;
        SqlOrdinality.Validate(alias, ordinality);
        if (SqlTemporalSeries.Applies(arguments))
        {
            return SqlTemporalSeries.Bind(arguments, name, alias, projection, queries, ordinality, cancellationToken);
        }

        var column = alias.Length == 0 ? name : alias;
        var values = Create(arguments, name, column);
        if (ordinality)
        {
            return SqlOrdinality.Bind(values, name, alias, projection, queries, "BIGINT", cancellationToken);
        }

        var columns = new Dictionary<string, Func<long, object?>> { [column] = SqlDeclaredReader<long>.Bind(static value => value, "BIGINT") };
        return SqlExtensions.Bind(values, projection, columns, cancellationToken, queries: queries);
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

    /// <summary>Creates an integral progression from constant bounds.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <param name="name">Function name.</param>
    /// <param name="column">Name of the generated column.</param>
    /// <returns>The unprojected progression.</returns>
    private static SqlSeries Create(string arguments, string name, string column)
    {
        var bounds = Bounds(arguments);
        var exclusive = (Int128)bounds.Stop;
        if (name == "generate_series" && !bounds.IsNull)
        {
            exclusive += Math.Sign(bounds.Step);
        }

        return new(bounds.Start, bounds.Step, exclusive, column);
    }

    /// <summary>Parses signed 64-bit bounds and a nonzero step.</summary>
    /// <param name="arguments">Comma-separated integers.</param>
    /// <returns>Start, stop and increment.</returns>
    /// <exception cref="FormatException">Malformed integer or invalid step.</exception>
    private static (long Start, long Stop, long Step, bool IsNull) Bounds(string arguments)
    {
        const int maximum = 3;
        const int stepIndex = 2;
        Span<long> bounds = stackalloc long[maximum];
        var count = 0;
        var isNull = false;
        foreach (var part in arguments.AsSpan().Split(','))
        {
            var value = arguments.AsSpan(part).Trim();
            var nullArgument = value.Equals("NULL", StringComparison.OrdinalIgnoreCase);
            isNull |= nullArgument;
            if (count == maximum || (!nullArgument && !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out bounds[count])))
            {
                throw new FormatException("Expected one to three signed integers.");
            }

            count++;
        }

        if (isNull)
        {
            return (0, 0, 1, true);
        }

        if (count == 1)
        {
            return (0, bounds[0], 1, false);
        }

        var step = count == maximum ? bounds[stepIndex] : 1;
        return step != 0 ? (bounds[0], bounds[1], step, false) : throw new FormatException("Series step cannot be zero.");
    }

    /// <summary>Recognizes the integral series source names.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Whether the name represents a series.</returns>
    private static bool IsSeries(string name) => name is "range" or "generate_series";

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
}
