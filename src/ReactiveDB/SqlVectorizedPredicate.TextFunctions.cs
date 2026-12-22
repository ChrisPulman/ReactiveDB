// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Filters ordinal text calls with a prebound operation.</summary>
internal sealed partial class SqlVectorizedPredicate
{
    /// <summary>Column and operation for a text function leaf.</summary>
    private readonly SqlTextSelection? _function;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPredicate"/> class.</summary>
    /// <param name="function">Bound text function.</param>
    private SqlVectorizedPredicate(SqlTextSelection function) => _function = function;

    /// <summary>Recognizes text function operands without evaluating any rows.</summary>
    private sealed partial class Parser
    {
        /// <summary>Resolves direct text arguments after the opening parenthesis.</summary>
        /// <param name="function">Function token.</param>
        /// <param name="negated">Whether to complement non-null results.</param>
        /// <param name="constant">Left threshold in a reversed comparison.</param>
        /// <param name="swapped">Comparison with the measurement on the left.</param>
        /// <returns>Selection leaf or an unsupported placeholder.</returns>
        private SqlVectorizedPredicate TextFunction(string function, bool negated, string? constant = null, VectorComparison swapped = default)
        {
            var name = function.ToUpperInvariant();
            var match = SqlText.Ordinal(name);
            var slot = TextArgument(Next());
            var other = -1;
            var literal = string.Empty;
            if (match is not null || SqlTextMeasure.IsPosition(name))
            {
                _failed |= !Take(",");
                var needle = Next();
                if (needle.StartsWith('\''))
                {
                    literal = SqlStringLiteral.Read(needle);
                }
                else
                {
                    other = TextArgument(needle);
                }
            }

            _failed |= !Take(")");
            if (match is null)
            {
                match = TextComparison(name, constant, swapped, ref negated);
            }
            else
            {
                _failed |= constant is not null;
            }

            return match is null ? new(slot, false) : new(new SqlTextSelection(slot, other, literal, match, negated));
        }

        /// <summary>Requires a directly accessible ordinal text column.</summary>
        /// <param name="name">Column token.</param>
        /// <returns>Column slot or a rejected placeholder.</returns>
        private int TextArgument(string name)
        {
            var slot = IsColumnCandidate(name) ? resolve(name) : -1;
            _failed |= slot < 0 || textColumn?.Invoke(slot) != true;
            return slot;
        }

        /// <summary>Reads a measurement comparison or a closed interval.</summary>
        /// <param name="name">Uppercase function name.</param>
        /// <param name="constant">Optional threshold that preceded the call.</param>
        /// <param name="swapped">Reversed operator.</param>
        /// <param name="negated">Complement including any postfix NOT.</param>
        /// <returns>Bound selection operation.</returns>
        private Func<string, string, bool>? TextComparison(string name, string? constant, VectorComparison swapped, ref bool negated)
        {
            var measure = SqlTextMeasure.Resolve(name);
            if (measure is null)
            {
                _failed = true;
                return null;
            }

            if (constant is not null)
            {
                _failed |= !Integer(constant, out var bound);
                return SqlTextMeasure.Compare(measure, swapped, bound);
            }

            var postfix = Take("NOT");
            if (Take("BETWEEN"))
            {
                negated ^= postfix;
                _failed |= !Integer(Next(), out var lower);
                _failed |= !Take("AND");
                _failed |= !Integer(Next(), out var upper);
                return SqlTextMeasure.Between(measure, lower, upper);
            }

            var comparison = Comparison(Next(), false);
            _failed |= postfix || comparison is null;
            _failed |= !Integer(Next(), out var threshold);
            return SqlTextMeasure.Compare(measure, comparison.GetValueOrDefault(), threshold);
        }
    }
}
