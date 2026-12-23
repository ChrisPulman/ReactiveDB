// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves internal package paths for worksheet table relationships.</summary>
internal static class ExcelTablePath
{
    /// <summary>Resolves a relationship target relative to its worksheet or the package root.</summary>
    /// <param name="worksheet">Canonical worksheet part name.</param>
    /// <param name="target">Internal relationship target.</param>
    /// <returns>Canonical package part name without a leading slash.</returns>
    /// <exception cref="InvalidDataException">A path is malformed or escapes the package root.</exception>
    internal static string Resolve(string worksheet, string target)
    {
        ValidateWorksheet(worksheet);
        ValidateCharacters(target);
        var absolute = target[0] == '/';
        var parts = new List<string>();
        if (!absolute)
        {
            var separator = worksheet.LastIndexOf('/');
            if (separator >= 0)
            {
                parts.AddRange(worksheet[..separator].Split('/'));
            }
        }

        var segments = (absolute ? target[1..] : target).Split('/');
        foreach (var segment in segments)
        {
            AddSegment(parts, segment);
        }

        if (segments[^1] is "." or "..")
        {
            throw new InvalidDataException("Invalid table relationship target.");
        }

        return string.Join('/', parts);
    }

    /// <summary>Gets the relationships part name for a worksheet part.</summary>
    /// <param name="worksheet">Canonical worksheet part name.</param>
    /// <returns>Canonical relationships part name.</returns>
    /// <exception cref="InvalidDataException">The worksheet part name is malformed.</exception>
    internal static string Relationships(string worksheet)
    {
        ValidateWorksheet(worksheet);
        var separator = worksheet.LastIndexOf('/');
        var directory = separator < 0 ? string.Empty : worksheet[..(separator + 1)];
        var name = worksheet[(separator + 1)..];
        return $"{directory}_rels/{name}.rels";
    }

    /// <summary>Validates a canonical worksheet part name.</summary>
    /// <param name="worksheet">Worksheet part name.</param>
    /// <exception cref="InvalidDataException">The worksheet part name is malformed.</exception>
    private static void ValidateWorksheet(string worksheet)
    {
        ValidateCharacters(worksheet);
        foreach (var segment in worksheet.Split('/'))
        {
            if (segment is "" or "." or "..")
            {
                throw new InvalidDataException("Invalid worksheet part name.");
            }
        }
    }

    /// <summary>Rejects URI syntax and characters unsupported in package part paths.</summary>
    /// <param name="path">Path to validate.</param>
    /// <exception cref="InvalidDataException">The path is empty or contains an unsupported character.</exception>
    private static void ValidateCharacters(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidDataException("Invalid package part path.");
        }

        foreach (var character in path)
        {
            if (char.IsControl(character) || character is '\\' or '%' or ':' or '?' or '#')
            {
                throw new InvalidDataException("Invalid package part path.");
            }
        }
    }

    /// <summary>Applies one target segment while preventing package-root traversal.</summary>
    /// <param name="parts">Current normalized path segments.</param>
    /// <param name="segment">Target path segment.</param>
    /// <exception cref="InvalidDataException">A segment is empty or escapes the package root.</exception>
    private static void AddSegment(List<string> parts, string segment)
    {
        if (segment.Length == 0)
        {
            throw new InvalidDataException("Invalid table relationship target.");
        }

        if (segment == ".")
        {
            return;
        }

        if (segment == "..")
        {
            if (parts.Count == 0)
            {
                throw new InvalidDataException("Table relationship target escapes the package.");
            }

            parts.RemoveAt(parts.Count - 1);
            return;
        }

        parts.Add(segment);
    }
}
