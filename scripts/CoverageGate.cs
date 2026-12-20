// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml;

namespace ReactiveDB.Verification;

/// <summary>Checks exact class instrumentation in coverage reports.</summary>
internal static class CoverageGate
{
    /// <summary>Requires complete instrumentation for the library.</summary>
    /// <param name="path">Report path.</param>
    /// <param name="projectName">Library name.</param>
    /// <returns>Exact counts.</returns>
    /// <exception cref="InvalidDataException">Incomplete instrumentation.</exception>
    internal static string Verify(string path, string projectName = "ReactiveDB")
    {
        var document = new XmlDocument { XmlResolver = null };
        document.Load(path);
        return Verify(document, projectName);
    }

    /// <summary>Checks one library in an already loaded report.</summary>
    /// <param name="document">Coverage document.</param>
    /// <param name="projectName">Required library name.</param>
    /// <returns>Exact coverage counts.</returns>
    /// <exception cref="InvalidDataException">Instrumentation is incomplete.</exception>
    internal static string Verify(XmlDocument document, string projectName)
    {
        var projects = new List<XmlElement>();
        foreach (XmlElement project in document.SelectNodes("/coverage/packages/package")!)
        {
            if (project.GetAttribute("name") == projectName)
            {
                projects.Add(project);
            }
        }

        Require(projects.Count == 1, $"Expected one {projectName} project.");
        var lines = projects[0]!.SelectNodes("classes/class/lines/line")!;
        Require(lines.Count > 0, "Missing line instrumentation.");
        long branches = 0;
        foreach (XmlElement line in lines)
        {
            try
            {
                Require(long.TryParse(line.GetAttribute("hits"), out var hits) && hits > 0, "Uncovered line.");
                if (string.Equals(line.GetAttribute("branch"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    branches = checked(branches + Branches(line));
                }
                else
                {
                    Require(string.Equals(line.GetAttribute("branch"), "false", StringComparison.OrdinalIgnoreCase), "Missing branch metadata.");
                }
            }
            catch (InvalidDataException error)
            {
                var file = ((XmlElement?)line.ParentNode?.ParentNode)?.GetAttribute("filename");
                var number = line.GetAttribute("number");
                throw new InvalidDataException($"{Location(file, "<unknown file>")}:{Location(number, "<unknown line>")}: {error.Message}", error);
            }
        }

        Require(branches > 0, "Missing branch instrumentation.");
        return $"{projectName} verified {lines.Count} covered lines and {branches} covered branches.";
    }

    /// <summary>Supplies a diagnostic fallback for missing report metadata.</summary>
    /// <param name="value">Reported location.</param>
    /// <param name="fallback">Explicit unknown label.</param>
    /// <returns>The location or fallback.</returns>
    private static string Location(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    /// <summary>Requires complete counts and individual condition details.</summary>
    /// <param name="line">Instrumented branch line.</param>
    /// <returns>Total branch count.</returns>
    private static long Branches(XmlElement line)
    {
        var total = Counts(line.GetAttribute("condition-coverage"));
        var conditions = line.SelectNodes("conditions/condition")!;
        Require(conditions.Count > 0, "Missing branch conditions.");
        foreach (XmlElement condition in conditions)
        {
            Require(Full(condition.GetAttribute("coverage")), "Incomplete branch condition.");
        }

        return total;
    }

    /// <summary>Parses an exact covered and total count pair.</summary>
    /// <param name="detail">Percentage and counts.</param>
    /// <returns>Covered branch count.</returns>
    private static long Counts(string detail)
    {
        const string separator = " (";
        var opening = detail.IndexOf(separator, StringComparison.Ordinal);
        Require(opening >= 0 && detail.EndsWith(')'), "Missing branch counts.");
        Require(Full(detail[..opening]), "Incomplete branch percentage.");
        var counts = detail[(opening + separator.Length)..^1].Split('/');
        const int pair = 2;
        Require(counts.Length == pair, "Invalid branch counts.");
        Require(long.TryParse(counts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var covered), "Invalid covered count.");
        Require(long.TryParse(counts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var total) && total > 0, "Invalid branch denominator.");
        Require(covered == total, "Incomplete branch counts.");
        return total;
    }

    /// <summary>Checks a percentage without rounding.</summary>
    /// <param name="value">Reported percentage.</param>
    /// <returns>Whether the value equals one hundred percent.</returns>
    private static bool Full(string value)
    {
        const string prefix = "100.";
        return value == "100%" || (value.Length > prefix.Length + 1
            && value.StartsWith(prefix, StringComparison.Ordinal)
            && value.EndsWith('%')
            && !value.AsSpan(prefix.Length, value.Length - prefix.Length - 1).ContainsAnyExcept('0'));
    }

    /// <summary>Rejects invalid instrumentation.</summary>
    /// <param name="valid">Whether the requirement holds.</param>
    /// <param name="message">Failure message.</param>
    /// <exception cref="InvalidDataException">Incomplete instrumentation.</exception>
    private static void Require(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidDataException(message);
        }
    }
}
