// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>Parses and compares strict semantic versions without numeric overflow.</summary>
internal static class ReleaseVersion
{
    /// <summary>Number of mandatory numeric components.</summary>
    private const int CoreCount = 3;

    /// <summary>Tests whether a valid candidate sorts after an installed version.</summary>
    /// <param name="candidate">Available version.</param>
    /// <param name="current">Installed version.</param>
    /// <returns>Whether both versions are valid and the candidate is newer.</returns>
    internal static bool IsNewer(string candidate, string current)
    {
        var left = Parse(candidate);
        var right = Parse(current);
        if (left is null || right is null)
        {
            return false;
        }

        for (var index = 0; index < CoreCount; index++)
        {
            var comparison = CompareNumber(left[index], right[index]);
            if (comparison != 0)
            {
                return comparison > 0;
            }
        }

        return ComparePrerelease(left, right) > 0;
    }

    /// <summary>Compares prerelease identifiers after equal core versions.</summary>
    /// <param name="left">Candidate identifiers.</param>
    /// <param name="right">Installed identifiers.</param>
    /// <returns>Semantic comparison result.</returns>
    private static int ComparePrerelease(string[] left, string[] right)
    {
        if (left.Length == CoreCount || right.Length == CoreCount)
        {
            return right.Length.CompareTo(left.Length);
        }

        for (var index = CoreCount; index < Math.Min(left.Length, right.Length); index++)
        {
            var comparison = CompareIdentifier(left[index], right[index]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    /// <summary>Compares one prerelease identifier.</summary>
    /// <param name="left">Candidate identifier.</param>
    /// <param name="right">Installed identifier.</param>
    /// <returns>Semantic comparison result.</returns>
    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = IsNumeric(left);
        var rightNumeric = IsNumeric(right);
        if (leftNumeric && rightNumeric)
        {
            return CompareNumber(left, right);
        }

        if (leftNumeric != rightNumeric)
        {
            return leftNumeric ? -1 : 1;
        }

        return string.CompareOrdinal(left, right);
    }

    /// <summary>Parses the core and prerelease identifiers, discarding valid build metadata.</summary>
    /// <param name="value">Version text.</param>
    /// <returns>Identifiers, or null for malformed versions.</returns>
    private static string[]? Parse(string value)
    {
        var build = value.Split('+');
        if (build.Length > 2 || (build.Length == 2 && !ValidIdentifiers(build[1], false)))
        {
            return null;
        }

        var split = build[0].IndexOf('-');
        var coreText = split < 0 ? build[0] : build[0][..split];
        var core = coreText.Split('.');
        if (!ValidCore(core))
        {
            return null;
        }

        if (split < 0)
        {
            return core;
        }

        var prerelease = build[0][(split + 1)..];
        return ValidIdentifiers(prerelease, true) ? [.. core, .. prerelease.Split('.')] : null;
    }

    /// <summary>Validates mandatory numeric components.</summary>
    /// <param name="core">Core components.</param>
    /// <returns>Whether the components form a valid core version.</returns>
    private static bool ValidCore(string[] core)
    {
        if (core.Length != CoreCount)
        {
            return false;
        }

        foreach (var item in core)
        {
            if (!IsNumeric(item) || HasLeadingZero(item))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates build or prerelease identifiers.</summary>
    /// <param name="value">Dot-separated identifiers.</param>
    /// <param name="prerelease">Whether numeric leading zeroes are prohibited.</param>
    /// <returns>Whether each identifier is valid.</returns>
    private static bool ValidIdentifiers(string value, bool prerelease)
    {
        foreach (var item in value.Split('.'))
        {
            if (item.Length == 0 || !ValidCharacters(item))
            {
                return false;
            }

            if (prerelease && IsNumeric(item) && HasLeadingZero(item))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks the ASCII alphabet permitted in semantic identifiers.</summary>
    /// <param name="value">Identifier text.</param>
    /// <returns>Whether all characters are permitted.</returns>
    private static bool ValidCharacters(string value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '-')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks a nonempty ASCII decimal identifier.</summary>
    /// <param name="value">Identifier text.</param>
    /// <returns>Whether the identifier is numeric.</returns>
    private static bool IsNumeric(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks prohibited numeric padding.</summary>
    /// <param name="value">Nonempty identifier text.</param>
    /// <returns>Whether a multi-character identifier begins with zero.</returns>
    private static bool HasLeadingZero(string value) => value.Length > 1 && value[0] == '0';

    /// <summary>Compares unpadded nonnegative integers without parsing them.</summary>
    /// <param name="left">Candidate number.</param>
    /// <param name="right">Installed number.</param>
    /// <returns>Numeric comparison result.</returns>
    private static int CompareNumber(string left, string right) => left.Length != right.Length ? left.Length.CompareTo(right.Length) : string.CompareOrdinal(left, right);
}
