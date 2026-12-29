// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB.Verification;

/// <summary>
/// Maps release versions to product versions of Windows Installer, which compares only three numbers.
/// Major and minor stay. Each patch gets a block of 320 numbers: alpha.1 to alpha.99 are 1 to 99, beta 101 to 199, rc 201 to 299, and the release itself is 300.
/// </summary>
internal static partial class UiInstallerVersion
{
    /// <summary>The numbers of one patch version.</summary>
    internal const int Block = 320;

    /// <summary>The largest patch version whose block Windows Installer accepts.</summary>
    internal const int LargestPatch = (ushort.MaxValue - Stable) / Block;

    /// <summary>The largest counter of a prerelease.</summary>
    internal const int LargestCounter = 99;

    /// <summary>The place of a release in its block.</summary>
    private const int Stable = 300;

    /// <summary>The place of the first beta in a block.</summary>
    private const int Beta = 100;

    /// <summary>The place of the first release candidate in a block.</summary>
    private const int Candidate = 200;

    /// <summary>Gets the product version for a release version.</summary>
    /// <param name="version">A version of the release workflow, such as 1.2.3 or 1.2.3-rc.4.</param>
    /// <returns>Three numbers in the order of the release versions.</returns>
    /// <exception cref="ArgumentException">The version has another form or a number that Windows Installer cannot order.</exception>
    internal static string Map(string version)
    {
        var match = Pattern().Match(version);
        if (!match.Success)
        {
            throw new ArgumentException($"The Windows installer cannot order version '{version}'. Use 1.2.3, or 1.2.3-alpha.4 with alpha, beta or rc.", nameof(version));
        }

        var major = Read(match.Groups["major"], byte.MaxValue, version);
        var minor = Read(match.Groups["minor"], byte.MaxValue, version);
        var patch = Read(match.Groups["patch"], LargestPatch, version);
        var place = match.Groups["kind"].Value switch
        {
            "alpha" => 0,
            "beta" => Beta,
            "rc" => Candidate,
            _ => Stable,
        };
        if (match.Groups["counter"] is { Success: true } counter)
        {
            place += Read(counter, LargestCounter, version);
        }

        return string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}.{(patch * Block) + place}");
    }

    /// <summary>Reads one number.</summary>
    /// <param name="value">The digits.</param>
    /// <param name="largest">The limit.</param>
    /// <param name="version">The whole version for the message.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">The number is too large.</exception>
    private static int Read(Group value, int largest, string version) =>
        int.TryParse(value.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number <= largest
            ? number
            : throw new ArgumentException($"The Windows installer cannot order version '{version}': '{value.Value}' is larger than {largest}. Raise the next higher number instead.", nameof(version));

    /// <summary>Matches the versions of <c>ReleaseVersion.cs</c>.</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex(@"\A(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)(-(?<kind>alpha|beta|rc)\.(?<counter>[1-9][0-9]*))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
