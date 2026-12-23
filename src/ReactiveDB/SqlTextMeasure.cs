// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves unboxed text measurements using scalar SQL semantics.</summary>
internal static partial class SqlTextMeasure
{
    /// <summary>Number of bits in one byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Resolves a supported text measurement.</summary>
    /// <param name="name">Uppercase SQL function name.</param>
    /// <returns>Measurement delegate, or null for an unsupported function.</returns>
    internal static Func<string, string, long>? Resolve(string name) => name switch
    {
        "LENGTH" or "CHAR_LENGTH" or "CHARACTER_LENGTH" or "LEN" => static (text, _) => SqlText.Length(text),
        "STRLEN" => static (text, _) => SqlByteLength.Text(text),
        "BIT_LENGTH" => static (text, _) => SqlByteLength.Text(text) * BitsPerByte,
        _ => IsPosition(name) ? static (text, part) => SqlText.Position(text, part) : null,
    };

    /// <summary>Recognizes the measurements requiring a second text operand.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <returns>Whether to bind a search argument.</returns>
    internal static bool IsPosition(string name) => name is "INSTR" or "STRPOS";
}
