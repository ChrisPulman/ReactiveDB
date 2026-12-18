// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses semantic versions and compares their precedence, ignoring build metadata.</summary>
internal sealed class ExtensionSemanticVersion : IComparable<ExtensionSemanticVersion>
{
    /// <summary>Linear-time semantic version syntax validator.</summary>
    private static readonly Regex VersionSyntax = new(
        @"\A(?<release>(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))"
        + @"(?:-(?<pre>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Numeric release components.</summary>
    private readonly BigInteger[] _release;

    /// <summary>Prerelease identifiers.</summary>
    private readonly string[] _prerelease;

    /// <summary>Initializes a new instance of the <see cref="ExtensionSemanticVersion"/> class.</summary>
    /// <param name="release">Release components.</param>
    /// <param name="prerelease">Prerelease identifiers.</param>
    /// <param name="text">Original version text.</param>
    private ExtensionSemanticVersion(BigInteger[] release, string[] prerelease, string text)
    {
        Text = text;
        _release = release;
        _prerelease = prerelease;
    }

    /// <summary>Gets the original validated text, including build metadata.</summary>
    internal string Text { get; }

    /// <summary>Compares semantic version precedence.</summary>
    /// <param name="other">Other version.</param>
    /// <returns>Relative precedence.</returns>
    public int CompareTo(ExtensionSemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        for (var i = 0; i < _release.Length; i++)
        {
            var comparison = _release[i].CompareTo(other._release[i]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        if (_prerelease.Length == 0 || other._prerelease.Length == 0)
        {
            return (_prerelease.Length == 0).CompareTo(other._prerelease.Length == 0);
        }

        for (var i = 0; i < Math.Min(_prerelease.Length, other._prerelease.Length); i++)
        {
            var left = _prerelease[i];
            var right = other._prerelease[i];
            var comparison = CompareIdentifier(left, right);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return _prerelease.Length.CompareTo(other._prerelease.Length);
    }

    /// <summary>Parses a strict semantic version.</summary>
    /// <param name="value">Version text.</param>
    /// <returns>Validated version.</returns>
    /// <exception cref="ArgumentException">The version is invalid.</exception>
    internal static ExtensionSemanticVersion Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var match = VersionSyntax.Match(value);
        if (!match.Success)
        {
            throw new ArgumentException("Expected a semantic version.", nameof(value));
        }

        var prerelease = match.Groups["pre"].Success ? match.Groups["pre"].Value.Split('.') : [];
        if (Array.Exists(prerelease, static p => p.Length > 1 && p[0] == '0' && IsNumeric(p)))
        {
            throw new ArgumentException("Numeric prerelease identifiers cannot have leading zeros.", nameof(value));
        }

        var parts = match.Groups["release"].Value.Split('.');
        var release = new BigInteger[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            release[i] = BigInteger.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
        }

        return new(release, prerelease, value);
    }

    /// <summary>Checks numeric identifiers.</summary>
    /// <param name="value">Identifier.</param>
    /// <returns>Whether all characters are digits.</returns>
    private static bool IsNumeric(string value)
    {
        foreach (var c in value)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares prerelease identifiers.</summary>
    /// <param name="left">Left identifier.</param>
    /// <param name="right">Right identifier.</param>
    /// <returns>Relative precedence.</returns>
    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = IsNumeric(left);
        var rightNumeric = IsNumeric(right);
        if (leftNumeric && rightNumeric)
        {
            return BigInteger.Parse(left, System.Globalization.CultureInfo.InvariantCulture).CompareTo(BigInteger.Parse(right, System.Globalization.CultureInfo.InvariantCulture));
        }

        return leftNumeric != rightNumeric ? rightNumeric.CompareTo(leftNumeric) : string.CompareOrdinal(left, right);
    }
}
