// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable scalar binding with direct, AOT-compatible delegate execution.</summary>
internal sealed class BoundScalarFunction
{
    /// <summary>Bound implementation.</summary>
    private readonly ApplicationScalarCallback _implementation;

    /// <summary>Initializes a new instance of the <see cref="BoundScalarFunction"/> class.</summary>
    /// <param name="argumentTypes">Exact non-null CLR argument types.</param>
    /// <param name="returnType">Exact non-null CLR return type.</param>
    /// <param name="implementation">Direct delegate, invoked once per non-skipped call.</param>
    /// <param name="nullHandling">Null invocation policy.</param>
    /// <param name="volatility">Metadata for future dispatch planning.</param>
    /// <exception cref="ArgumentNullException">A required argument or type is null.</exception>
    /// <exception cref="ArgumentException">A declared type or policy is invalid.</exception>
    internal BoundScalarFunction(Type[] argumentTypes, Type returnType, Func<object?[], CancellationToken, object?> implementation, ScalarNullHandling nullHandling, ScalarVolatility volatility)
        : this(argumentTypes, returnType, Wrap(implementation), nullHandling, volatility)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="BoundScalarFunction"/> class.</summary>
    /// <param name="argumentTypes">Exact non-null CLR argument types.</param>
    /// <param name="returnType">Exact non-null CLR return type.</param>
    /// <param name="implementation">Direct callback.</param>
    /// <param name="nullHandling">Null invocation policy.</param>
    /// <param name="volatility">Metadata for future dispatch planning.</param>
    /// <exception cref="ArgumentNullException">A required argument or type is null.</exception>
    /// <exception cref="ArgumentException">A declared type or policy is invalid.</exception>
    private BoundScalarFunction(Type[] argumentTypes, Type returnType, ApplicationScalarCallback implementation, ScalarNullHandling nullHandling, ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(argumentTypes);
        ArgumentNullException.ThrowIfNull(implementation);
        ValidateType(returnType);
        if (!Enum.IsDefined(nullHandling) || !Enum.IsDefined(volatility))
        {
            throw new ArgumentException("Invalid scalar function policy.");
        }

        var types = (Type[])argumentTypes.Clone();
        foreach (var type in types)
        {
            ValidateType(type);
        }

        ArgumentTypes = Array.AsReadOnly(types);
        ReturnType = returnType;
        NullHandling = nullHandling;
        Volatility = volatility;
        _implementation = implementation;
    }

    /// <summary>Gets immutable declared argument types.</summary>
    internal IReadOnlyList<Type> ArgumentTypes { get; }

    /// <summary>Gets the declared return type.</summary>
    internal Type ReturnType { get; }

    /// <summary>Gets the null policy.</summary>
    internal ScalarNullHandling NullHandling { get; }

    /// <summary>Gets volatility metadata; this binding never caches results.</summary>
    internal ScalarVolatility Volatility { get; }

    /// <summary>Gets the owning extension for error reports, or null for a function bundle.</summary>
    internal string? Owner { get; private init; }

    /// <summary>Creates a binding for a callback receiving a read-only argument span.</summary>
    /// <param name="argumentTypes">Exact non-null CLR argument types.</param>
    /// <param name="returnType">Exact non-null CLR return type.</param>
    /// <param name="implementation">Direct callback.</param>
    /// <param name="nullHandling">Null invocation policy.</param>
    /// <param name="volatility">Metadata for future dispatch planning.</param>
    /// <returns>Validated scalar binding.</returns>
    internal static BoundScalarFunction FromCallback(Type[] argumentTypes, Type returnType, ApplicationScalarCallback implementation, ScalarNullHandling nullHandling, ScalarVolatility volatility) =>
        new(argumentTypes, returnType, implementation, nullHandling, volatility);

    /// <summary>Validates, invokes once, and validates the result without exposing callback errors.</summary>
    /// <param name="arguments">Materialized arguments, copied before invocation.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Validated scalar result or null.</returns>
    /// <exception cref="ArgumentNullException">Arguments are null.</exception>
    /// <exception cref="ArgumentException">Arity or an argument type is invalid.</exception>
    /// <exception cref="OperationCanceledException">Execution was canceled.</exception>
    /// <exception cref="InvalidOperationException">Execution failed or returned an invalid type.</exception>
    internal object? Invoke(object?[] arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return InvokeSpan(arguments, cancellationToken);
    }

    /// <summary>Validates and invokes a callback without copying its read-only arguments.</summary>
    /// <param name="arguments">Argument values.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Validated scalar result or null.</returns>
    /// <exception cref="ArgumentException">Arity or an argument type is invalid.</exception>
    /// <exception cref="OperationCanceledException">Execution was canceled.</exception>
    /// <exception cref="InvalidOperationException">Execution failed or returned an invalid type.</exception>
    internal object? InvokeSpan(ReadOnlySpan<object?> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (arguments.Length != ArgumentTypes.Count)
        {
            throw new ArgumentException("Invalid scalar function arity.", nameof(arguments));
        }

        var hasNull = false;
        for (var index = 0; index < arguments.Length; index++)
        {
            if (arguments[index] is not { } value)
            {
                hasNull = true;
            }
            else if (value.GetType() != ArgumentTypes[index])
            {
                throw new ArgumentException("Invalid scalar argument type.", nameof(arguments));
            }
        }

        if (hasNull && NullHandling == ScalarNullHandling.Strict)
        {
            return null;
        }

        object? result;
        try
        {
            result = _implementation(arguments, cancellationToken);
        }
        catch (Exception error)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw Owner is { } owner ? ExtensionException.Sanitize(error, owner, ExtensionPhase.Execution) : new InvalidOperationException("Scalar function execution failed.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (result is not null && result.GetType() != ReturnType)
        {
            throw new InvalidOperationException("Invalid scalar return type.");
        }

        return result;
    }

    /// <summary>Copies the binding with the identity of its extension.</summary>
    /// <param name="owner">Extension identity.</param>
    /// <returns>Owned binding.</returns>
    internal BoundScalarFunction WithOwner(string owner) => new((Type[])[.. ArgumentTypes], ReturnType, _implementation, NullHandling, Volatility) { Owner = owner };

    /// <summary>Adapts a legacy array callback with a fresh mutable copy.</summary>
    /// <param name="implementation">Legacy callback.</param>
    /// <returns>A span callback retaining the legacy isolation behavior.</returns>
    private static ApplicationScalarCallback Wrap(Func<object?[], CancellationToken, object?> implementation)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        return (arguments, token) => implementation(arguments.ToArray(), token);
    }

    /// <summary>Rejects declarations that cannot represent exact boxed scalar values.</summary>
    /// <param name="type">Declared type.</param>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    /// <exception cref="ArgumentException">The declaration cannot represent a boxed scalar.</exception>
    private static void ValidateType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type == typeof(void) || type.IsByRef || type.IsPointer || type.IsByRefLike || type.ContainsGenericParameters || Nullable.GetUnderlyingType(type) is not null)
        {
            throw new ArgumentException("Invalid scalar type declaration.", nameof(type));
        }
    }
}
