// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Streams repeated scalar values without allocating a backing collection.</summary>
internal sealed partial class SqlSeries
{
    /// <summary>Binds both arguments once and evaluates them when the source opens.</summary>
    /// <param name="statement">Source clauses.</param>
    /// <param name="right">Whether this is the right join operand.</param>
    /// <param name="projection">Relational projection.</param>
    /// <param name="queries">Enclosing bindings.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Projected repetition source.</returns>
    /// <exception cref="FormatException">The argument list is invalid.</exception>
    private static SqlResult BindRepeat(Match statement, bool right, Match projection, SqlSubqueries? queries, CancellationToken token)
    {
        var groups = statement.Groups;
        var terms = SqlGrammar.Split(groups[right ? "rightArgs" : "args"].Value);
        const int arity = 2;
        if (terms.Length != arity)
        {
            throw new FormatException("REPEAT requires a value and a repetition count.");
        }

        var alias = groups[right ? "rightColumn" : "column"].Value;
        var numbered = groups[right ? "rightOrdinality" : "ordinality"].Success;
        SqlOrdinality.Validate(alias, numbered);
        var scope = new Dictionary<string, Func<int, object?>>();
        queries?.Map(scope);
        var value = BindTerm(terms[0]);
        var source = new RepeatedValues(value, BindTerm(terms[1]));
        var declaration = SqlTypeInspection.Declaration(value);
        const string name = "repeat";
        if (numbered)
        {
            return SqlOrdinality.Bind(source, name, alias, projection, queries, declaration, token);
        }

        var columns = new Dictionary<string, Func<object?, object?>> { [alias.Length == 0 ? name : alias] = SqlDeclaredReader<object?>.Bind(static item => item, declaration) };
        return SqlExtensions.Bind(source, projection, columns, token, queries: queries);

        Func<int, object?> BindTerm(string text) => new SqlExpression<int>(text, scope, predicate: true) { Outer = queries?.Outer }.Bind();
    }

    /// <summary>Evaluates a single value per scan and observes cancellation for every copy.</summary>
    /// <param name="read">Value expression.</param>
    /// <param name="count">Count expression.</param>
    private sealed class RepeatedValues(Func<int, object?> read, Func<int, object?> count) : IAsyncEnumerable<object?>
    {
        /// <inheritdoc/>
        public async IAsyncEnumerator<object?> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var length = IntegerBound(count(0));
            if (length < 0)
            {
                throw new FormatException("REPEAT requires a nonnegative BIGINT count.");
            }

            if (length == 0)
            {
                yield break;
            }

            var value = read(0);
            var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
            for (long index = 0; index < length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await departure.Visit(cancellationToken);
                yield return value;
            }
        }
    }
}
