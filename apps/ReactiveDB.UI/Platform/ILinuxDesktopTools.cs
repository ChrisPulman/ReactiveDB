// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Runs the optional tools that rebuild desktop caches.</summary>
internal interface ILinuxDesktopTools
{
    /// <summary>Runs a tool against one directory.</summary>
    /// <param name="tool">The tool name.</param>
    /// <param name="directory">The only argument.</param>
    /// <param name="cancellationToken">Stops the tool.</param>
    /// <returns><see langword="false"/> when the tool failed or timed out; a tool that is not installed is not a failure.</returns>
    Task<bool> RefreshAsync(string tool, string directory, CancellationToken cancellationToken);
}
