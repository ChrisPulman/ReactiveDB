// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Schema property for enumeration symbols.</summary>
    private const string SymbolsProperty = "symbols";

    /// <summary>Reads an enum symbol by its encoded ordinal.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Validated enum schema.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The selected symbol.</returns>
    /// <exception cref="InvalidDataException">The ordinal is outside the symbol list.</exception>
    private static string EnumSymbol(Stream source, JsonElement schema, CancellationToken token)
    {
        var ordinal = Integer(source, token);
        var symbols = schema.GetProperty(SymbolsProperty);
        if (ordinal < 0 || ordinal >= symbols.GetArrayLength())
        {
            throw new InvalidDataException("Invalid Avro enum ordinal.");
        }

        return symbols[ordinal].GetString()!;
    }

    /// <summary>Validates a nonempty list of unique Avro enum symbols.</summary>
    /// <param name="schema">Enum schema.</param>
    /// <exception cref="InvalidDataException">Symbols are missing, empty, duplicated or invalid names.</exception>
    private static void ValidateEnum(JsonElement schema)
    {
        if (!schema.TryGetProperty(SymbolsProperty, out var symbols)
            || symbols.ValueKind != JsonValueKind.Array || symbols.GetArrayLength() == 0)
        {
            throw new InvalidDataException("Avro enum requires a nonempty symbols array.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in symbols.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Avro enum symbols must be strings.");
            }

            var symbol = element.GetString()!;
            ValidateSymbol(symbol);
            if (!names.Add(symbol))
            {
                throw new InvalidDataException("Duplicate Avro enum symbol.");
            }
        }
    }

    /// <summary>Validates an enum symbol name.</summary>
    /// <param name="symbol">Symbol text.</param>
    /// <exception cref="InvalidDataException">The symbol is invalid.</exception>
    private static void ValidateSymbol(string symbol)
    {
        if (symbol.Length == 0 || !IsEnumLetter(symbol[0]))
        {
            throw new InvalidDataException("Invalid Avro enum symbol name.");
        }

        foreach (var character in symbol.AsSpan(1))
        {
            if (!IsEnumLetter(character) && character is not (>= '0' and <= '9'))
            {
                throw new InvalidDataException("Invalid Avro enum symbol name.");
            }
        }
    }

    /// <summary>Checks the ASCII letters and underscore allowed in a symbol name.</summary>
    /// <param name="value">Character to check.</param>
    /// <returns>Whether the character is an ASCII letter or underscore.</returns>
    private static bool IsEnumLetter(char value) => char.IsAsciiLetter(value) || value == '_';

    /// <summary>Writes the ordinal of a declared enum symbol.</summary>
    /// <param name="output">Encoded output stream.</param>
    /// <param name="schema">Validated enum schema.</param>
    /// <param name="value">Symbol to encode.</param>
    /// <exception cref="InvalidDataException">The symbol is absent from the schema.</exception>
    private static void WriteEnum(Stream output, JsonElement schema, string value)
    {
        var ordinal = 0;
        foreach (var symbol in schema.GetProperty(SymbolsProperty).EnumerateArray())
        {
            if (string.Equals(symbol.GetString(), value, StringComparison.Ordinal))
            {
                WriteLong(output, ordinal);
                return;
            }

            ordinal++;
        }

        throw new InvalidDataException("Unknown Avro enum symbol.");
    }
}
