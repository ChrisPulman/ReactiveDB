// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.UI.Platform;

/// <summary>Writes the freedesktop.org desktop entry for this application.</summary>
internal static class DesktopEntry
{
    /// <summary>The desktop file identifier.</summary>
    internal const string Id = "reactivedb-ui.desktop";

    /// <summary>The media type declared for databases.</summary>
    internal const string MediaType = "application/x-reactivedb";

    /// <summary>Characters the Exec key reserves outside quotes.</summary>
    private static readonly SearchValues<char> Reserved = SearchValues.Create(" \t\r\n\"'\\><~|&;$*?#()`");

    /// <summary>Creates the desktop entry.</summary>
    /// <param name="executable">The absolute path to start.</param>
    /// <returns>The file content.</returns>
    internal static string Create(string executable) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=ReactiveDB
        GenericName=Database workbench
        Comment=Create, query and explore ReactiveDB databases and other data sources
        Exec={EscapeValue(QuoteArgument(executable))} %F
        TryExec={EscapeValue(executable)}
        Icon=reactivedb-ui
        Terminal=false
        StartupWMClass=ReactiveDB.UI
        Categories=Development;Database;
        MimeType={MediaType};

        """;

    /// <summary>Determines whether an Exec key can name the executable.</summary>
    /// <param name="executable">The absolute path to start.</param>
    /// <returns>Whether the path is allowed; the specification forbids an equals sign in it.</returns>
    internal static bool CanStart(string executable) => !executable.Contains('=');

    /// <summary>Quotes one Exec argument when needed and escapes field codes.</summary>
    /// <param name="value">The literal argument.</param>
    /// <returns>The argument before general string escaping.</returns>
    private static string QuoteArgument(string value)
    {
        value = value.Replace("%", "%%", StringComparison.Ordinal);

        // Some launchers do not understand quotes, so ordinary paths stay unquoted.
        if (!value.AsSpan().ContainsAny(Reserved))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + "\"\"".Length).Append('"');
        foreach (var character in value)
        {
            if (character is '"' or '`' or '$' or '\\')
            {
                _ = builder.Append('\\');
            }

            _ = builder.Append(character);
        }

        return builder.Append('"').ToString();
    }

    /// <summary>Applies the escapes used by every string value in a desktop entry.</summary>
    /// <param name="value">The literal value.</param>
    /// <returns>The escaped value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string EscapeValue(string value) => value
        .Replace("\\", @"\\", StringComparison.Ordinal)
        .Replace("\n", @"\n", StringComparison.Ordinal)
        .Replace("\r", @"\r", StringComparison.Ordinal)
        .Replace("\t", @"\t", StringComparison.Ordinal);
}
