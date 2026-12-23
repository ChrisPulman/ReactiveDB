// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Locates the current user's XDG base directories.</summary>
/// <param name="DataHome">The user data directory.</param>
/// <param name="ConfigHome">The user configuration directory.</param>
internal sealed record LinuxLocations(string DataHome, string ConfigHome)
{
    /// <summary>Applies the XDG defaults, ignoring relative overrides as the specification requires.</summary>
    /// <param name="getVariable">Reads an environment variable.</param>
    /// <param name="home">The user's home directory.</param>
    /// <returns>The locations.</returns>
    /// <exception cref="InvalidOperationException">Neither an override nor a home directory is available.</exception>
    internal static LinuxLocations Resolve(Func<string, string?> getVariable, string home)
    {
        return new(
            Select("XDG_DATA_HOME", Path.Combine(home, ".local", "share")),
            Select("XDG_CONFIG_HOME", Path.Combine(home, ".config")));

        string Select(string name, string fallback)
        {
            var path = getVariable(name) is { } value && Path.IsPathFullyQualified(value) ? value : fallback;
            return Path.IsPathFullyQualified(path)
                ? path
                : throw new InvalidOperationException("The user has no home directory.");
        }
    }
}
