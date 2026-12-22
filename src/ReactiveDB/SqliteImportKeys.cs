// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Collects supported SQLite key constraints for import.</summary>
internal sealed partial class SqliteImportKeys
{
    /// <summary>Allocated only for tables with checks.</summary>
    private List<string[]>? _checks;

    /// <summary>Gets CHECK expression tokens without their outer parentheses.</summary>
    internal ReadOnlySpan<string[]> Checks => CollectionsMarshal.AsSpan(_checks);

    /// <summary>Gets supported unique column groups.</summary>
    internal List<string[]> Unique { get; } = [];

    /// <summary>Gets supported foreign key references.</summary>
    internal List<SqlReference> References { get; } = [];

    /// <summary>Collects an inline unique column when its conflict policy is portable.</summary>
    /// <param name="name">Decoded column name.</param>
    /// <param name="tokens">Column definition tokens.</param>
    /// <param name="index">Position after UNIQUE.</param>
    internal void InlineUnique(string name, string[] tokens, ref int index)
    {
        if (Conflict(tokens, ref index))
        {
            Unique.Add([name]);
        }
    }

    /// <summary>Reads one table constraint without executing source SQL.</summary>
    /// <param name="definition">Tokenized table constraint.</param>
    /// <exception cref="InvalidDataException">A recognized constraint is malformed.</exception>
    internal void Table(string[] definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var index = 0;
        if (KeyTake(definition, ref index, "CONSTRAINT"))
        {
            _ = KeyIdentifier(definition, ref index);
        }

        if (KeyTake(definition, ref index, "UNIQUE"))
        {
            var columns = KeyColumns(definition, ref index, true, out var supported);
            supported &= Conflict(definition, ref index);
            if (index != definition.Length)
            {
                throw new InvalidDataException("Invalid SQLite unique constraint.");
            }

            if (supported)
            {
                Unique.Add(columns);
            }
        }
        else if (KeyTake(definition, ref index, "CHECK"))
        {
            var expression = ReadCheck(definition, ref index);
            if (index == definition.Length)
            {
                (_checks ??= []).Add(expression);
            }
        }
        else if (KeyTake(definition, ref index, "FOREIGN"))
        {
            KeyRequire(definition, ref index, "KEY");
            var columns = KeyColumns(definition, ref index, false, out _);
            Reference(columns, definition, ref index);
            if (index != definition.Length)
            {
                throw new InvalidDataException("Invalid SQLite foreign key constraint.");
            }
        }
    }

    /// <summary>Reads an inline CHECK expression.</summary>
    /// <param name="tokens">Column declaration tokens.</param>
    /// <param name="index">Position after CHECK.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void InlineCheck(string[] tokens, ref int index) => (_checks ??= []).Add(ReadCheck(tokens, ref index));

    /// <summary>Reads balanced CHECK tokens without the enclosing parentheses.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Position after CHECK, advanced past its expression.</param>
    /// <returns>The inner expression tokens.</returns>
    /// <exception cref="InvalidDataException">The expression is empty or unbalanced.</exception>
    private static string[] ReadCheck(string[] tokens, ref int index)
    {
        KeyRequire(tokens, ref index, "(");
        var start = index;
        var depth = 1;
        while (index < tokens.Length)
        {
            var token = tokens[index];
            index++;
            if (token == "(")
            {
                depth++;
            }
            else if (token == ")")
            {
                depth--;
            }

            if (depth != 0)
            {
                continue;
            }

            if (index - 1 == start)
            {
                throw new InvalidDataException("Empty SQLite CHECK expression.");
            }

            return tokens[start..(index - 1)];
        }

        throw new InvalidDataException("Unterminated SQLite CHECK expression.");
    }

    /// <summary>Reads a nonempty simple column list and optional index ordering modifiers.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <param name="modifiers">Whether index ordering syntax is allowed.</param>
    /// <param name="supported">Whether every collation uses binary equality.</param>
    /// <returns>Decoded column names.</returns>
    /// <exception cref="InvalidDataException">The list is malformed or repeats a column.</exception>
    private static string[] KeyColumns(string[] tokens, ref int index, bool modifiers, out bool supported)
    {
        KeyRequire(tokens, ref index, "(");
        supported = true;
        var names = new List<string>();
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        do
        {
            var name = KeyIdentifier(tokens, ref index);
            if (!unique.Add(name))
            {
                throw new InvalidDataException("Repeated SQLite key column.");
            }

            names.Add(name);
            if (modifiers)
            {
                supported &= KeyModifiers(tokens, ref index);
            }
        }
        while (KeyTake(tokens, ref index, ","));

        KeyRequire(tokens, ref index, ")");
        return names.ToArray();
    }

    /// <summary>Consumes optional collation and direction.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether collation is binary.</returns>
    /// <exception cref="InvalidDataException">A collation name is missing.</exception>
    private static bool KeyModifiers(string[] tokens, ref int index)
    {
        var supported = true;
        if (KeyTake(tokens, ref index, "COLLATE"))
        {
            supported = KeyIdentifier(tokens, ref index).Equals("BINARY", StringComparison.OrdinalIgnoreCase);
        }

        if (!KeyTake(tokens, ref index, "ASC"))
        {
            _ = KeyTake(tokens, ref index, "DESC");
        }

        return supported;
    }

    /// <summary>Consumes an optional conflict policy, accepting only the destination default.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether the policy is ABORT or absent.</returns>
    /// <exception cref="InvalidDataException">A conflict clause is malformed.</exception>
    private static bool Conflict(string[] tokens, ref int index)
    {
        if (!KeyTake(tokens, ref index, "ON"))
        {
            return true;
        }

        KeyRequire(tokens, ref index, "CONFLICT");
        var policy = KeyIdentifier(tokens, ref index).ToUpperInvariant();
        return policy switch
        {
            "ABORT" => true,
            "ROLLBACK" or "FAIL" or "IGNORE" or "REPLACE" => false,
            _ => throw new InvalidDataException("Invalid SQLite conflict policy."),
        };
    }

    /// <summary>Reads one decoded identifier.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Decoded identifier.</returns>
    /// <exception cref="InvalidDataException">An identifier is missing or malformed.</exception>
    private static string KeyIdentifier(string[] tokens, ref int index)
    {
        if (index >= tokens.Length)
        {
            throw new InvalidDataException("Incomplete SQLite key constraint.");
        }

        var name = SqliteDdlTokens.Identifier(tokens[index]);
        index++;
        return name;
    }

    /// <summary>Consumes a required token.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <param name="expected">Required token.</param>
    /// <exception cref="InvalidDataException">The required token is absent.</exception>
    private static void KeyRequire(string[] tokens, ref int index, string expected)
    {
        if (!KeyTake(tokens, ref index, expected))
        {
            throw new InvalidDataException("Malformed SQLite key constraint.");
        }
    }

    /// <summary>Consumes an optional keyword or delimiter.</summary>
    /// <param name="tokens">Constraint tokens.</param>
    /// <param name="index">Current position.</param>
    /// <param name="expected">Candidate token.</param>
    /// <returns>Whether consumed.</returns>
    private static bool KeyTake(string[] tokens, ref int index, string expected)
    {
        if (index >= tokens.Length || !tokens[index].Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        index++;
        return true;
    }
}
