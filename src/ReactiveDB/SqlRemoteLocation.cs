// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Uses a remote URL path for format inference without including credentials.</summary>
internal static class SqlRemoteLocation
{
    /// <summary>Gets a path for extension inference only. SQL results and diagnostics use a fixed source label.</summary>
    /// <param name="location">Remote location.</param>
    /// <returns>Path component or an empty format hint.</returns>
    internal static string FormatHint(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var address) ? address.AbsolutePath : string.Empty;
}
