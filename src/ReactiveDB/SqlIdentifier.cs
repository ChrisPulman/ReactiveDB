// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes SQL identifier delimiters without exposing internal binding names.</summary>
internal static class SqlIdentifier
{
    /// <summary>Quotes a decoded identifier for generated SQL without changing its spelling.</summary>
    /// <param name="name">Decoded identifier.</param>
    /// <returns>Double-quoted SQL identifier.</returns>
    internal static string Quote(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    /// <summary>Unescapes a double-quoted identifier or preserves an ordinary token.</summary>
    /// <param name="name">Identifier spelling.</param>
    /// <returns>The identifier without delimiters.</returns>
    /// <exception cref="ArgumentNullException">The spelling is null.</exception>
    /// <exception cref="FormatException">The identifier contains a reserved null character.</exception>
    internal static string Decode(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name is not ['"', .., '"'])
        {
            return name;
        }

        if (name.Contains('\0'))
        {
            throw new FormatException("Identifiers cannot contain a null character.");
        }

        return name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
    }
}
