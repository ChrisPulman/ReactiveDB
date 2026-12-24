// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Extracts immediate foreign keys that the destination engine can enforce.</summary>
internal sealed partial class SqliteImportKeys
{
    /// <summary>Consumes foreign key options up to the next column constraint.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="index">Next token.</param>
    /// <returns>Whether the options permit immediate enforcement.</returns>
    /// <exception cref="InvalidDataException">An option is incomplete.</exception>
    internal static bool ReferenceOptions(string[] tokens, ref int index)
    {
        var supported = true;
        while (index < tokens.Length)
        {
            if (KeyTake(tokens, ref index, "ON"))
            {
                supported &= ReferenceAction(tokens, ref index);
            }
            else if (KeyTake(tokens, ref index, "MATCH"))
            {
                _ = KeyIdentifier(tokens, ref index);
                supported = false;
            }
            else if (KeyTake(tokens, ref index, "DEFERRABLE"))
            {
                supported = false;
                _ = ReferenceInitially(tokens, ref index);
            }
            else if (index + 1 < tokens.Length && tokens[index].Equals("NOT", StringComparison.OrdinalIgnoreCase)
                && tokens[index + 1].Equals("DEFERRABLE", StringComparison.OrdinalIgnoreCase))
            {
                const int clauseWidth = 2;
                index += clauseWidth;
                supported &= ReferenceInitially(tokens, ref index);
            }
            else
            {
                break;
            }
        }

        return supported;
    }

    /// <summary>Consumes a reference clause and preserves only supported immediate actions.</summary>
    /// <param name="local">Referencing columns.</param>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="index">REFERENCES position, advanced to the next constraint.</param>
    /// <exception cref="InvalidDataException">The reference clause is malformed.</exception>
    internal void Reference(string[] local, string[] tokens, ref int index)
    {
        KeyRequire(tokens, ref index, "REFERENCES");
        var parent = KeyIdentifier(tokens, ref index);
        var target = index < tokens.Length && tokens[index] == "(" ? KeyColumns(tokens, ref index, false, out _) : [];
        var supported = ReferenceOptions(tokens, ref index);

        if (local.Length == 0 || (target.Length != 0 && target.Length != local.Length))
        {
            throw new InvalidDataException("SQLite foreign key column counts do not match.");
        }

        if (supported)
        {
            References.Add(new(local, parent, target));
        }
    }

    /// <summary>Consumes an action and reports whether its semantics can be retained.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="index">Next token.</param>
    /// <returns>Whether the action is immediate rejection.</returns>
    /// <exception cref="InvalidDataException">The event or action is malformed.</exception>
    private static bool ReferenceAction(string[] tokens, ref int index)
    {
        if (!KeyTake(tokens, ref index, "DELETE") && !KeyTake(tokens, ref index, "UPDATE"))
        {
            throw new InvalidDataException("Expected SQLite foreign key action event.");
        }

        if (KeyTake(tokens, ref index, "NO"))
        {
            KeyRequire(tokens, ref index, "ACTION");
            return true;
        }

        if (KeyTake(tokens, ref index, "RESTRICT"))
        {
            return true;
        }

        if (KeyTake(tokens, ref index, "CASCADE"))
        {
            return false;
        }

        KeyRequire(tokens, ref index, "SET");
        if (!KeyTake(tokens, ref index, "NULL") && !KeyTake(tokens, ref index, "DEFAULT"))
        {
            throw new InvalidDataException("Expected SQLite foreign key SET action.");
        }

        return false;
    }

    /// <summary>Consumes an optional initial enforcement mode.</summary>
    /// <param name="tokens">Declaration tokens.</param>
    /// <param name="index">Next token.</param>
    /// <returns>Whether the mode is absent or immediate.</returns>
    /// <exception cref="InvalidDataException">The enforcement mode is missing.</exception>
    private static bool ReferenceInitially(string[] tokens, ref int index)
    {
        if (!KeyTake(tokens, ref index, "INITIALLY") || KeyTake(tokens, ref index, "IMMEDIATE"))
        {
            return true;
        }

        KeyRequire(tokens, ref index, "DEFERRED");
        return false;
    }
}
