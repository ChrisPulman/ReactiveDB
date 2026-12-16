// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB;

/// <summary>Binary conversions with strict UTF-8 validation.</summary>
internal static class SqlBlob
{
    /// <summary>Rejects malformed UTF-8 and unpaired UTF-16 surrogates.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Single-argument binary functions.</summary>
    private static readonly FrozenDictionary<string, Func<object, object>> Functions = new Dictionary<string, Func<object, object>>(StringComparer.Ordinal)
    {
        ["ENCODE"] = static value => new Blob(Utf8.GetBytes(Text(value))),
        ["DECODE"] = static value => Utf8.GetString(Bytes(value)),
        ["OCTET_LENGTH"] = static value => (long)Bytes(value).Length,
        ["BASE64"] = static value => Convert.ToBase64String(Bytes(value)),
        ["TO_BASE64"] = static value => Convert.ToBase64String(Bytes(value)),
        ["FROM_BASE64"] = static value => new Blob(Convert.FromBase64String(Text(value))),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Binds a binary conversion once per expression.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">SQL function.</param>
    /// <param name="args">Operands.</param>
    /// <returns>Bound conversion or null for other functions.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (!Functions.TryGetValue(name, out var operation))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Binary conversion requires one argument.");
        }

        return row => args[0](row) is { } value ? operation(value) : null;
    }

    /// <summary>Validates a binary operand.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Bytes.</returns>
    /// <exception cref="FormatException">Wrong input kind.</exception>
    internal static ReadOnlySpan<byte> Bytes(object value) => value switch
    {
        Blob binary => binary.Bytes,
        byte[] bytes => bytes,
        _ => throw new FormatException("Expected a binary value."),
    };

    /// <summary>Validates a text operand.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Wrong input kind.</exception>
    private static string Text(object value) => value as string ?? throw new FormatException("Expected a text value.");
}
