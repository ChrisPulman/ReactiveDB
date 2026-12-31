// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A statically registered SQL reduction over independent disposable states.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class ApplicationAggregateFunction
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationAggregateFunction"/> class.</summary>
    /// <param name="name">SQL identifier.</param>
    /// <param name="signature">Argument and result types from int, long, double, decimal, string and bool. Results may be null.</param>
    /// <param name="policy">Strict skips rows containing null. CalledOnNull passes them through. Volatility describes result stability.</param>
    /// <param name="factory">Creates one state.</param>
    /// <param name="accumulate">Updates one state.</param>
    /// <param name="merge">Combines adjacent partitions.</param>
    /// <param name="finish">Produces a detached value.</param>
    private ApplicationAggregateFunction(
        string name,
        (Type[] ArgumentTypes, Type ReturnType) signature,
        (ScalarNullHandling NullHandling, ScalarVolatility Volatility) policy,
        Func<IDisposable> factory,
        Action<IDisposable, ReadOnlySpan<object?>, CancellationToken> accumulate,
        Action<IDisposable, IDisposable, CancellationToken> merge,
        Func<IDisposable, CancellationToken, object?> finish)
    {
        Name = name;
        ArgumentTypes = Array.AsReadOnly((Type[])signature.ArgumentTypes.Clone());
        ReturnType = signature.ReturnType;
        NullHandling = policy.NullHandling;
        Volatility = policy.Volatility;
        Factory = factory;
        Accumulate = accumulate;
        Merge = merge;
        Finish = finish;
    }

    /// <summary>Gets the case-insensitive SQL function name.</summary>
    public string Name { get; }

    /// <summary>Gets the exact non-null CLR types in argument order.</summary>
    public IReadOnlyList<Type> ArgumentTypes { get; }

    /// <summary>Gets the non-null CLR result type, including for empty inputs.</summary>
    public Type ReturnType { get; }

    /// <summary>Gets whether rows containing null are skipped or passed to accumulation.</summary>
    public ScalarNullHandling NullHandling { get; }

    /// <summary>Gets the declared stability of the reduction.</summary>
    public ScalarVolatility Volatility { get; }

    /// <summary>Gets the owning extension for error reports, or null for a function bundle.</summary>
    internal string? Owner { get; private init; }

    /// <summary>Gets the independent state allocator.</summary>
    internal Func<IDisposable> Factory { get; }

    /// <summary>Gets the row callback.</summary>
    internal Action<IDisposable, ReadOnlySpan<object?>, CancellationToken> Accumulate { get; }

    /// <summary>Gets the partition callback.</summary>
    internal Action<IDisposable, IDisposable, CancellationToken> Merge { get; }

    /// <summary>Gets the result callback.</summary>
    internal Func<IDisposable, CancellationToken, object?> Finish { get; }

    /// <summary>Registers direct callbacks for a nonspillable aggregate. DISTINCT, argument ordering and OVER are unsupported.</summary>
    /// <typeparam name="TState">Mutable reference type owned and disposed once by the engine.</typeparam>
    /// <param name="name">ASCII identifier beginning with app_.</param>
    /// <param name="signature">Argument and result types from int, long, double, decimal, string and bool. Results may be null.</param>
    /// <param name="factory">Returns a fresh empty state for each group or partition.</param>
    /// <param name="accumulate">Consumes a borrowed argument span in scan order. Honor cancellation during long operations.</param>
    /// <param name="merge">Appends the second state into the first. Must be associative and equivalent to accumulation in order.
    /// Do not retain or dispose either state. The engine disposes the second after merging.</param>
    /// <param name="finish">Returns a detached value, including on an empty state when no rows qualify.</param>
    /// <param name="policy">Strict skips rows containing null. CalledOnNull passes them through. Volatility describes result stability.</param>
    /// <returns>An immutable registration for an application aggregate extension.</returns>
    /// <exception cref="ArgumentException">A name, type or policy is unsupported.</exception>
    /// <exception cref="ArgumentNullException">A required value is null.</exception>
    public static ApplicationAggregateFunction Create<TState>(
        string name,
        (Type[] ArgumentTypes, Type ReturnType) signature,
        Func<TState> factory,
        Action<TState, ReadOnlySpan<object?>, CancellationToken> accumulate,
        Action<TState, TState, CancellationToken> merge,
        Func<TState, CancellationToken, object?> finish,
        (ScalarNullHandling NullHandling, ScalarVolatility Volatility) policy)
        where TState : class, IDisposable
    {
        ApplicationScalarFunction.ValidateSignature(name, signature.ArgumentTypes, signature.ReturnType);
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(accumulate);
        ArgumentNullException.ThrowIfNull(merge);
        ArgumentNullException.ThrowIfNull(finish);
        if (!Enum.IsDefined(policy.NullHandling) || !Enum.IsDefined(policy.Volatility))
        {
            throw new ArgumentException("Invalid aggregate function policy.");
        }

        return new(
            name,
            signature,
            policy,
            factory,
            (state, values, token) => accumulate((TState)state, values, token),
            (left, right, token) => merge((TState)left, (TState)right, token),
            (state, token) => finish((TState)state, token));
    }

    /// <summary>Copies the registration with the identity of its extension.</summary>
    /// <param name="owner">Extension identity.</param>
    /// <returns>Owned registration.</returns>
    internal ApplicationAggregateFunction WithOwner(string owner) =>
        new(Name, ((Type[])[.. ArgumentTypes], ReturnType), (NullHandling, Volatility), Factory, Accumulate, Merge, Finish) { Owner = owner };
}
