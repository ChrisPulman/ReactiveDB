// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds dependent progressions whose argument types are available only at scan time.</summary>
internal sealed partial class SqlSeries
{
    /// <summary>Leaves the element type open until the enclosing row has been assigned.</summary>
    /// <param name="source">Dependent progression.</param>
    /// <param name="name">Function name.</param>
    /// <param name="alias">Output aliases.</param>
    /// <param name="projection">Projection to apply.</param>
    /// <param name="queries">Outer binding context.</param>
    /// <param name="ordinality">Whether to emit source positions.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Projected lazy source.</returns>
    private static SqlResult BindInferred(InferredSeries source, string name, string alias, Match projection, SqlSubqueries? queries, bool ordinality, CancellationToken token)
    {
        if (ordinality)
        {
            return SqlOrdinality.Bind(source, name, alias, projection, queries, null, token);
        }

        var columns = new Dictionary<string, Func<object, object?>> { [alias.Length == 0 ? name : alias] = static value => value };
        return SqlExtensions.Bind(source, projection, columns, token, queries: queries);
    }

    /// <summary>Accepts only losslessly representable integral arguments.</summary>
    /// <param name="value">Evaluated argument.</param>
    /// <returns>Signed bound or a placeholder for an empty progression.</returns>
    /// <exception cref="FormatException">The argument is not a supported integer.</exception>
    private static long IntegerBound(object? value) => value switch
    {
        null => 0,
        sbyte or byte or short or ushort or int or uint or long => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        ulong number when number <= long.MaxValue => (long)number,
        _ => throw new FormatException(InvalidBounds),
    };

    /// <summary>Opens one independent progression for each preceding input.</summary>
    /// <param name="readers">Start, stop and stride expressions.</param>
    /// <param name="inclusive">Whether to include a reachable stop.</param>
    /// <param name="token">Query cancellation.</param>
    private sealed class InferredSeries(Func<int, object?>[] readers, bool inclusive, CancellationToken token) : IAsyncEnumerable<object>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<object> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            token.ThrowIfCancellationRequested();
            cancellationToken.ThrowIfCancellationRequested();
            const int strideIndex = 2;
            var first = readers[0](0);
            var last = readers[1](0);
            var stride = readers[strideIndex](0);
            return first is null || last is null || stride is null or Interval
                ? SqlTemporalSeries.Open(first, last, stride, inclusive, token, out _).GetAsyncEnumerator(cancellationToken)
                : Integers(IntegerBound(first), IntegerBound(last), IntegerBound(stride), cancellationToken);
        }

        /// <summary>Emits boxed integer values without a second asynchronous iterator.</summary>
        /// <param name="first">First term.</param>
        /// <param name="last">Terminal bound.</param>
        /// <param name="stride">Signed increment.</param>
        /// <param name="cancellationToken">Cancellation of the current scan.</param>
        /// <returns>Integer terms in progression order.</returns>
        /// <exception cref="FormatException">A zero step cannot progress.</exception>
        private async IAsyncEnumerator<object> Integers(long first, long last, long stride, CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            if (stride == 0)
            {
                throw new FormatException("Series step cannot be zero.");
            }

            var limit = (Int128)last + (inclusive ? Math.Sign(stride) : 0);
            var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
            for (var value = (Int128)first; stride > 0 ? value < limit : value > limit; value += stride)
            {
                token.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                await departure.Visit(cancellationToken);
                yield return (long)value;
            }
        }
    }
}
