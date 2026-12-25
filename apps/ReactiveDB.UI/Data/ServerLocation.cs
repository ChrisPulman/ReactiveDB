// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.UI.Data;

/// <summary>Reads the server from the location of a source, which holds a host, a port and usually a database.</summary>
internal static partial class ServerLocation
{
    /// <summary>Name of the group with host and port.</summary>
    private const string Server = "server";

    /// <summary>Removes the database. A host can be a folder that contains a socket, and an address can contain colons.</summary>
    /// <param name="location">Location of a source.</param>
    /// <returns>Host and port, or the complete text when it has no port.</returns>
    internal static string Of(string location) => Pattern().Match(location) is { Success: true } match ? match.Groups[Server].Value : location;

    /// <summary>Finds the first number behind a colon that ends the text or is followed by the database.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\A(?<server>.*?:[0-9]+)(?:/|\z)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
