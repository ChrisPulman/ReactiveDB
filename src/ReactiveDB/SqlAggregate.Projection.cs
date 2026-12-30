// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains bound aggregate arguments and static result declarations.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Stores a bound expression.</summary>
    /// <param name="Operation">Function name.</param>
    /// <param name="Read">Value accessor.</param>
    /// <param name="Distinct">Whether duplicate inputs are ignored.</param>
    /// <param name="Filter">Optional row predicate applied before evaluating the argument.</param>
    /// <param name="Separator">String concatenation delimiter.</param>
    /// <param name="Terms">Ordering for an order-sensitive reduction.</param>
    /// <param name="Second">Independent expression for paired statistics.</param>
    /// <param name="Quantile">Bound fractions and sampling policy for quantile reductions.</param>
    /// <param name="ArgLimit">Maximum associated values, or zero for scalar result.</param>
    private readonly record struct Projection(
        string Operation,
        Func<T, object?> Read,
        bool Distinct,
        Func<T, bool?>? Filter,
        string? Separator = null,
        SqlOrderedValues<T>.Term[]? Terms = null,
        Func<T, object?>? Second = null,
        SqlQuantile? Quantile = null,
        int ArgLimit = 0)
    {
        /// <summary>Gets a value indicating whether accepted inputs occupy retained slots.</summary>
        internal bool BuffersInputs => Distinct || BuffersValues || StoresFrequencies || BuffersPairs;

        /// <summary>Gets a value indicating whether an ordered operation needs more than one endpoint.</summary>
        internal bool CollectsOrder => Operation is not (FirstOperation or LastOperation or "ANY_VALUE");

        /// <summary>Gets the original aggregate predicate text for optional vector lowering.</summary>
        internal string? FilterSql { get; init; }

        /// <summary>Gets an application reduction and its argument readers.</summary>
        internal ApplicationCall? Application { get; init; }

        /// <summary>Gets a value indicating whether this projection accumulates a second moment.</summary>
        internal bool IsDispersion { get; } = SqlDispersion.Supports(Operation);

        /// <summary>Gets the collated order of extrema, or null for the default value order.</summary>
        internal Comparison<object?>? Order { get; } = SqlCollatedReader<T>.Of(Second ?? Read) is { IsDefined: true } policy ? policy.Compare(SqlComparison.Compare) : null;

        /// <summary>Gets the collation of a result that is one or more of the input values.</summary>
        internal SqlTextPolicy Returned
        {
            get
            {
                var policy = ReturnsInput ? SqlCollatedReader<T>.Of(Read) : default;
                return Operation == ListOperation || ArgLimit > 0 ? policy.List() : policy;
            }
        }

        /// <summary>Gets a value indicating whether disjoint numeric ranges can be combined.</summary>
        internal bool Invertible => !Distinct && Operation is CountOperation or "SUM" or "AVG";

        /// <summary>Gets a value indicating whether ranking or ordered weighting retains pairs.</summary>
        private bool BuffersPairs => ArgLimit > 0 || (Terms is not null && SqlPairedStats.IsWeighted(Operation));

        /// <summary>Gets a value indicating whether the value storage grows independently of deduplication.</summary>
        private bool BuffersValues => Operation switch
        {
            ListOperation or TextOperation or MedianOperation or "MAD" or "LTTB" => true,
            SqlDigest.Name => false,
            _ => Quantile is not null || (Terms is not null && OrderedNumber(Operation)),
        };

        /// <summary>Gets a value indicating whether this reduction records value frequencies.</summary>
        private bool StoresFrequencies => Operation is ModeOperation or SqlEntropy.Name || SqlHistogram.Supports(Operation);

        /// <summary>Gets a value indicating whether the result is made of input values.</summary>
        private bool ReturnsInput => Operation == ListOperation || ValueOperations.Contains(Operation) || SqlArgExtrema.Supports(Operation);

        /// <summary>Rejects a collation that the reduction has no meaning for.</summary>
        /// <returns>Reduction whose argument has a supported collation.</returns>
        internal Projection Checked() =>
            Quantile is not null || Operation is MedianOperation or "MAD" or SqlDigest.Name or SqlEntropy.Name or SqlApproxDistinct.Name or SqlTopK.Name || SqlHistogram.Supports(Operation)
                ? this with { Read = SqlCollatedCall.Reject(Operation, Read) }
                : this;

        /// <summary>Checks the aggregate filter before evaluating arguments.</summary>
        /// <param name="row">Current input.</param>
        /// <returns>Whether this row contributes.</returns>
        internal bool Accepts(T row) => Filter is null || Filter(row) == true;

        /// <summary>Derives result types fixed by the operation or preserved from the argument so empty and all-null groups keep their declared type.</summary>
        /// <returns>Result declaration, or null when the argument type or operation result type is unknown.</returns>
        internal string? Declaration() => Application is { } call
            ? SqlApplicationScalar.Declaration(call.Function.ReturnType)
            : Declaration(SqlCastReader<T>.TypeOf(Read.Target));

        /// <summary>Derives the result type for projections from arguments that are typed only as projections.</summary>
        /// <returns>Result declaration, or null when it depends on row values.</returns>
        internal string? StaticDeclaration()
        {
            var input = SqlStaticType.Of(Read);
            return Declaration(input) ?? SqlReductionType.Measured(Operation, input, Quantile);
        }

        /// <summary>Derives a result type from the argument type.</summary>
        /// <param name="input">Argument declaration.</param>
        /// <returns>Result declaration, or null when it is unknown.</returns>
        private string? Declaration(string? input)
        {
            if (Operation is TextOperation or "SEM")
            {
                return Operation == TextOperation ? "VARCHAR" : "DOUBLE";
            }

            if (SqlArgExtrema.Supports(Operation))
            {
                return input is not null && ArgLimit > 0 ? $"{input}[]" : input;
            }

            if (ValueOperations.Contains(Operation))
            {
                return input;
            }

            if (Operation == ListOperation)
            {
                return input is null ? null : $"{input}[]";
            }

            return SqlReductionType.Resolve(Operation, input);
        }
    }
}
