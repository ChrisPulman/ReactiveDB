// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A statically rooted SQL scalar function with explicit execution policies.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed partial class ApplicationScalarFunction
{
    /// <summary>Initializes a new instance of the <see cref="ApplicationScalarFunction"/> class.</summary>
    /// <param name="name">Validated SQL name.</param>
    /// <param name="binding">Typed direct delegate adapter.</param>
    private ApplicationScalarFunction(string name, BoundScalarFunction binding)
    {
        Name = name;
        Binding = binding;
    }

    /// <summary>Gets the case-insensitive SQL function name.</summary>
    public string Name { get; }

    /// <summary>Gets the immutable declared argument types.</summary>
    public IReadOnlyList<Type> ArgumentTypes => Binding.ArgumentTypes;

    /// <summary>Gets the declared result type.</summary>
    public Type ReturnType => Binding.ReturnType;

    /// <summary>Gets the declared volatility policy.</summary>
    public ScalarVolatility Volatility => Binding.Volatility;

    /// <summary>Gets the null invocation policy.</summary>
    public ScalarNullHandling NullHandling => Binding.NullHandling;

    /// <summary>Gets the immutable execution binding.</summary>
    internal BoundScalarFunction Binding { get; }

    /// <summary>Creates a unary function without reflection or runtime code generation.</summary>
    /// <typeparam name="TArgument">Exact non-null SQL argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">ASCII identifier starting with app_; other namespaces are reserved.</param>
    /// <param name="implementation">Trusted synchronous application callback; null arguments skip invocation.</param>
    /// <returns>An immutable registration reusable across independent database scopes.</returns>
    /// <exception cref="ArgumentException">The name or a CLR type is unsupported.</exception>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create<TArgument, TResult>(string name, Func<TArgument, TResult> implementation) =>
        Create(name, implementation, ScalarVolatility.Volatile);

    /// <summary>Creates a strictly null-propagating unary function with explicit volatility.</summary>
    /// <typeparam name="TArgument">Exact non-null SQL argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">ASCII identifier starting with app_.</param>
    /// <param name="implementation">Trusted synchronous application callback.</param>
    /// <param name="volatility">Declared volatility policy.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentException">The name, type or policy is invalid.</exception>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    public static ApplicationScalarFunction Create<TArgument, TResult>(string name, Func<TArgument, TResult> implementation, ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        return Create(name, [typeof(TArgument)], typeof(TResult), (values, _) => implementation((TArgument)values[0]!), ScalarNullHandling.Strict, volatility);
    }

    /// <summary>Creates a strict, volatile function using a span callback.</summary>
    /// <param name="name">ASCII identifier starting with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types.</param>
    /// <param name="returnType">Exact primitive result type.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <returns>An immutable registration.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create(string name, Type[] argumentTypes, Type returnType, ApplicationScalarCallback implementation) =>
        Create(name, argumentTypes, returnType, implementation, ScalarNullHandling.Strict, ScalarVolatility.Volatile);

    /// <summary>Creates a volatile function with an explicit null policy.</summary>
    /// <param name="name">ASCII identifier starting with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types.</param>
    /// <param name="returnType">Exact primitive result type.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <param name="nullHandling">Null invocation policy.</param>
    /// <returns>An immutable registration.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create(
        string name,
        Type[] argumentTypes,
        Type returnType,
        ApplicationScalarCallback implementation,
        ScalarNullHandling nullHandling) =>
        Create(name, argumentTypes, returnType, implementation, nullHandling, ScalarVolatility.Volatile);

    /// <summary>Creates a strict function with explicit volatility.</summary>
    /// <param name="name">ASCII identifier starting with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types.</param>
    /// <param name="returnType">Exact primitive result type.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <param name="volatility">Declared volatility policy.</param>
    /// <returns>An immutable registration.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create(
        string name,
        Type[] argumentTypes,
        Type returnType,
        ApplicationScalarCallback implementation,
        ScalarVolatility volatility) =>
        Create(name, argumentTypes, returnType, implementation, ScalarNullHandling.Strict, volatility);

    /// <summary>Creates a scalar function using a synchronous span callback.</summary>
    /// <param name="name">ASCII identifier starting with app_.</param>
    /// <param name="argumentTypes">Exact primitive argument types in call order.</param>
    /// <param name="returnType">Exact primitive result type.</param>
    /// <param name="implementation">Trusted synchronous application callback.</param>
    /// <param name="nullHandling">Null invocation policy.</param>
    /// <param name="volatility">Declared volatility policy.</param>
    /// <returns>An immutable registration reusable across database scopes.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The name, type or policy is invalid.</exception>
    public static ApplicationScalarFunction Create(
        string name,
        Type[] argumentTypes,
        Type returnType,
        ApplicationScalarCallback implementation,
        ScalarNullHandling nullHandling,
        ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        ValidateSignature(name, argumentTypes, returnType);
        return new(name, BoundScalarFunction.FromCallback(argumentTypes, returnType, implementation, nullHandling, volatility));
    }

    /// <summary>Checks the name and portable types shared by application functions.</summary>
    /// <param name="name">SQL name.</param>
    /// <param name="argumentTypes">Declared argument types.</param>
    /// <param name="returnType">Declared result type.</param>
    /// <exception cref="ArgumentException">The signature is invalid.</exception>
    internal static void ValidateSignature(string name, Type[] argumentTypes, Type returnType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(argumentTypes);
        if (!name.StartsWith("app_", StringComparison.OrdinalIgnoreCase) || name.Length == 4
            || !ValidName(name))
        {
            throw new ArgumentException("Application scalar names require app_ followed by ASCII letters, digits or underscores.", nameof(name));
        }

        foreach (var type in argumentTypes)
        {
            ValidateType(type);
        }

        ValidateType(returnType);
    }

    /// <summary>Restricts the public contract to portable SQL primitive values.</summary>
    /// <param name="type">Declared scalar type.</param>
    /// <exception cref="ArgumentException">The type is unsupported.</exception>
    private static void ValidateType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type != typeof(int) && type != typeof(long) && type != typeof(double) && type != typeof(decimal)
            && type != typeof(bool) && type != typeof(string))
        {
            throw new ArgumentException("Application scalars support int, long, double, decimal, bool and string.", nameof(type));
        }
    }

    /// <summary>Checks the portable SQL identifier alphabet.</summary>
    /// <param name="name">SQL function name.</param>
    /// <returns>Whether every character is supported.</returns>
    private static bool ValidName(string name)
    {
        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }
        }

        return true;
    }
}
