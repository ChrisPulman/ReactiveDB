// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A statically rooted, strictly null-propagating unary SQL scalar function.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class ApplicationScalarFunction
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
    public static ApplicationScalarFunction Create<TArgument, TResult>(string name, Func<TArgument, TResult> implementation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(implementation);
        if (!name.StartsWith("app_", StringComparison.OrdinalIgnoreCase) || name.Length == 4
            || !ValidName(name))
        {
            throw new ArgumentException("Application scalar names require app_ followed by ASCII letters, digits or underscores.", nameof(name));
        }

        ValidateType(typeof(TArgument));
        ValidateType(typeof(TResult));
        return new(name, new([typeof(TArgument)], typeof(TResult), (values, _) => implementation((TArgument)values[0]!), ScalarNullHandling.Strict, ScalarVolatility.Volatile));
    }

    /// <summary>Restricts the public contract to portable SQL primitive values.</summary>
    /// <param name="type">Declared scalar type.</param>
    /// <exception cref="ArgumentException">The type is unsupported.</exception>
    private static void ValidateType(Type type)
    {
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
