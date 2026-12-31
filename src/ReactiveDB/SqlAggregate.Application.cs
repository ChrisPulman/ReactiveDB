// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes application reductions in the ordinary row scan.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Binds a normalized application call from the expression parser.</summary>
    /// <param name="expression">Complete function call.</param>
    /// <param name="columns">Input scope.</param>
    /// <param name="predicate">Optional local filter.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <returns>Application reduction.</returns>
    /// <exception cref="FormatException">Unsupported syntax or arity.</exception>
    private static Projection BindApplication(string expression, Dictionary<string, Func<T, object?>> columns, Func<T, bool?>? predicate, SqlCorrelation? outer)
    {
        var opening = expression.IndexOf('(');
        var name = expression[..opening];
        var function = SqlStatementBindings.Capture(columns)!.Aggregates[name];
        var argument = expression[(opening + 1)..^1];
        if (argument.StartsWith("DISTINCT ", StringComparison.OrdinalIgnoreCase) || SqlGrammar.SplitOrdering(ref argument) is not null)
        {
            throw new FormatException($"Application aggregate {name} does not support DISTINCT or argument ORDER BY.");
        }

        if (argument.StartsWith("ALL ", StringComparison.OrdinalIgnoreCase))
        {
            argument = argument["ALL ".Length..].TrimStart();
        }

        var parts = argument.Length == 0 ? [] : SqlGrammar.Split(argument);
        if (parts.Length != function.ArgumentTypes.Count)
        {
            throw new FormatException($"Application aggregate {name} expects {function.ArgumentTypes.Count} arguments.");
        }

        var readers = Array.ConvertAll(parts, part => new SqlExpression<T>(part, columns) { Outer = outer }.Bind());
        return new(name, Binder.AllRows, false, predicate) { Application = new(function, readers) };
    }

    /// <summary>Creates a scan-local owner only when application code can run.</summary>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>State owner for application reductions.</returns>
    /// <exception cref="InvalidOperationException">Application state cannot spill.</exception>
    private ApplicationScope? OpenApplications(CancellationToken token)
    {
        if (!_items.Exists(static item => item.Application is not null))
        {
            return null;
        }

        if (SqlStatementLimits.Resources is not null)
        {
            throw new InvalidOperationException("Application aggregates cannot spill under query_memory_bytes.");
        }

        return new(token);
    }

    /// <summary>Dispatches application and built-in reductions.</summary>
    private partial struct Binder
    {
        /// <summary>Resolves an aggregate call.</summary>
        /// <param name="expression">Trimmed projection.</param>
        /// <param name="columns">Source bindings.</param>
        /// <param name="filter">Optional predicate local to this reduction.</param>
        /// <returns>Validated expression.</returns>
        /// <exception cref="FormatException">Unsupported projection.</exception>
        internal Projection Bind(string expression, Dictionary<string, Func<T, object?>> columns, string? filter)
        {
            Func<T, bool?>? predicate = null;
            if (filter is not null)
            {
                RequiresScan = true;
                predicate = new SqlPredicate<T>(new SqlExpression<T>(filter, columns, true) { Outer = Outer }, SqlComparison.Values, false).Bind();
            }

            if (expression.Contains(") WITHIN GROUP (ORDER BY ", StringComparison.Ordinal) && SqlGrammar.OrderedCall.Match(expression) is { Success: true } ordered)
            {
                return BindOrderedSet(ordered, columns, predicate).Checked();
            }

            if (expression.StartsWith("APP_", StringComparison.OrdinalIgnoreCase))
            {
                RequiresScan = true;
                return BindApplication(expression, columns, predicate, Outer);
            }

            return BindBuiltIn(expression, columns, predicate).Checked();
        }

        /// <summary>Binds an ordinary built-in aggregate.</summary>
        /// <param name="expression">Aggregate expression.</param>
        /// <param name="columns">Input columns.</param>
        /// <param name="predicate">Optional filter.</param>
        /// <returns>Reduction descriptor.</returns>
        /// <exception cref="FormatException">Unsupported projection.</exception>
        private Projection BindBuiltIn(string expression, Dictionary<string, Func<T, object?>> columns, Func<T, bool?>? predicate)
        {
            var match = SqlGrammar.AggregateCall.Match(expression);
            if (!match.Success)
            {
                throw new FormatException("Expected an aggregate argument.");
            }

            var operation = CanonicalReduction(match.Groups["function"].Value.ToUpperInvariant());
            var argument = match.Groups["argument"].Value;
            ValidateQuantifier(match, argument);

            var order = SqlGrammar.SplitOrdering(ref argument);
            var distinct = match.Groups["distinct"].Success;
            if (IsExtrema(operation, argument))
            {
                RequiresScan = true;
                return BindArgExtrema(operation, argument, columns, distinct, predicate, order, Outer);
            }

            if (operation == "LTTB")
            {
                RequiresScan = true;
                return BindLttb(argument, columns, distinct, predicate, order);
            }

            if (Paired(operation, argument))
            {
                RequiresScan = true;
                return BindPair(operation, argument, columns, distinct, predicate, order, Outer);
            }

            if (Collection(operation))
            {
                RequiresScan = true;
                return BindCollection(operation, argument, columns, distinct, predicate, order);
            }

            if (operation == SqlBitStringAggregate.Name)
            {
                RequiresScan = true;
                var parts = SqlGrammar.Split(argument);
                var bounds = SqlBitStringAggregate.Bind<T>(parts);
                return new(operation, Argument(parts[0], columns), distinct, predicate, bounds);
            }

            var quantile = SqlQuantile.Bind(operation, ref argument);
            var separator = Delimiter(operation, ref argument);
            var item = BindValue(operation, argument, columns, distinct, predicate) with { Separator = separator, Quantile = quantile };
            return BindOrdering(item, argument, order, columns);
        }
    }

    /// <summary>Holds one application accumulator in the existing reference slot.</summary>
    private partial struct State
    {
        /// <summary>Evaluates arguments once for a qualifying row.</summary>
        /// <param name="call">Bound application function.</param>
        /// <param name="row">Source row.</param>
        /// <param name="scope">Scan owner.</param>
        internal void Update(ApplicationCall call, T row, ApplicationScope scope)
        {
            var state = (ApplicationAggregateState)(Selected ??= scope.Create(call.Function));
            for (var index = 0; index < call.Readers.Length; index++)
            {
                state.Arguments[index] = call.Readers[index](row);
            }

            state.Add(state.Arguments);
        }
    }

    /// <summary>Tracks every group until completion, including failed scans.</summary>
    /// <param name="token">Statement cancellation.</param>
    private sealed class ApplicationScope(CancellationToken token) : IDisposable
    {
        /// <summary>All allocated wrappers for this scan.</summary>
        private readonly List<ApplicationAggregateState> _states = [];

        /// <inheritdoc/>
        public void Dispose()
        {
            Exception? failure = null;
            foreach (var state in _states)
            {
                try
                {
                    state.Dispose();
                }
                catch (Exception error)
                {
                    failure ??= error;
                }
            }

            if (failure is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            }
        }

        /// <summary>Registers ownership before invoking application code.</summary>
        /// <param name="function">Aggregate descriptor.</param>
        /// <returns>One independent group.</returns>
        internal ApplicationAggregateState Create(ApplicationAggregateFunction function)
        {
            var state = new ApplicationAggregateState(function, token);
            _states.Add(state);
            return state;
        }
    }

    /// <summary>Bound callback and ordered input expressions.</summary>
    /// <param name="Function">Registered aggregate.</param>
    /// <param name="Readers">Argument readers.</param>
    private sealed record ApplicationCall(ApplicationAggregateFunction Function, Func<T, object?>[] Readers);
}
