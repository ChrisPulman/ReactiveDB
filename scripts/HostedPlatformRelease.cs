// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Checks release metadata against the qualified hosted-image release lines.</summary>
internal static class HostedPlatformRelease
{
    /// <summary>Verifies the distribution and release from Linux /etc/os-release.</summary>
    /// <param name="lines">The operating system release metadata.</param>
    /// <returns>The observed distribution and release.</returns>
    /// <exception cref="InvalidOperationException">The metadata does not identify the qualified Ubuntu release.</exception>
    internal static string VerifyUbuntu(IEnumerable<string> lines)
    {
        const string expectedVersion = "26.04";
        string? id = null;
        string? version = null;

        foreach (var line in lines)
        {
            if (line.StartsWith("ID=", StringComparison.Ordinal))
            {
                id = ReadValue(line["ID=".Length..], id, "ID");
            }
            else if (line.StartsWith("VERSION_ID=", StringComparison.Ordinal))
            {
                version = ReadValue(line["VERSION_ID=".Length..], version, "VERSION_ID");
            }
        }

        if (id != "ubuntu" || version != expectedVersion)
        {
            throw new InvalidOperationException($"Expected Ubuntu {expectedVersion} in /etc/os-release; found ID='{id ?? "<missing>"}', VERSION_ID='{version ?? "<missing>"}'.");
        }

        return $"{id} {version}";
    }

    /// <summary>Verifies the macOS product major, independently of the Darwin kernel version.</summary>
    /// <param name="productVersion">The product version reported by sw_vers.</param>
    /// <returns>The observed product version.</returns>
    /// <exception cref="InvalidOperationException">The product version does not match the qualified macOS major.</exception>
    internal static string VerifyMacOS(string productVersion)
    {
        const int expectedMajor = 26;
        if (!Version.TryParse(productVersion, out var version) || version.Major != expectedMajor)
        {
            throw new InvalidOperationException($"Expected macOS product major {expectedMajor} from sw_vers; found '{productVersion}'.");
        }

        return productVersion;
    }

    /// <summary>Reads an optionally quoted release field, rejecting duplicate declarations.</summary>
    /// <param name="value">The value after the equals sign.</param>
    /// <param name="previous">The previous value, or null if absent.</param>
    /// <param name="key">The release field name.</param>
    /// <returns>The value without its enclosing quotes.</returns>
    /// <exception cref="InvalidOperationException">The field occurs more than once.</exception>
    private static string ReadValue(string value, string? previous, string key)
    {
        if (previous is not null)
        {
            throw new InvalidOperationException($"Duplicate {key} in /etc/os-release.");
        }

        return value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0]
            ? value[1..^1]
            : value;
    }
}
