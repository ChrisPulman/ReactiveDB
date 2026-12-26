// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Build and runtime identification for the current library.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Version relation columns.</summary>
    private static readonly SqlMetadata VersionMetadata = new("library_version source_id platform");

    /// <summary>Separates an informational version from a valid source revision.</summary>
    /// <param name="attribute">Informational version, when available.</param>
    /// <returns>Version and optional source revision.</returns>
    internal static (string? Version, string? Revision) ParseVersion(AssemblyInformationalVersionAttribute? attribute)
    {
        var information = attribute?.InformationalVersion;
        var separator = information?.IndexOf('+') ?? -1;
        return separator >= 0
            ? (information![..separator], SourceRevision(information[(separator + 1)..]))
            : (information, null);
    }

    /// <summary>Reads the same assembly identity for scalar and table queries.</summary>
    /// <returns>Version and optional source revision.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static (string? Version, string? Revision) BuildVersion() =>
        ParseVersion(typeof(SqlInformation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>());

    /// <summary>Returns the library version, source revision when available, and runtime identifier.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>A single version record.</returns>
    private static IEnumerable<object?[]> VersionRows(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (version, revision) = BuildVersion();
        yield return [version, revision, RuntimeInformation.RuntimeIdentifier];
    }

    /// <summary>Accepts only a hexadecimal source revision, excluding arbitrary build metadata.</summary>
    /// <param name="revision">Informational version suffix.</param>
    /// <returns>Revision or null when unavailable.</returns>
    private static string? SourceRevision(string revision)
    {
        const int minimumLength = 7;
        const int maximumLength = 64;
        if (revision.Length < minimumLength || revision.Length > maximumLength)
        {
            return null;
        }

        foreach (var character in revision)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return null;
            }
        }

        return revision;
    }
}
