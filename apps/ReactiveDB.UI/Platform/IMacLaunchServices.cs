// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Accesses the current user's Launch Services database.</summary>
internal interface IMacLaunchServices
{
    /// <summary>Determines whether a bundle is the default handler.</summary>
    /// <param name="contentType">The type identifier.</param>
    /// <param name="bundleIdentifier">The bundle identifier.</param>
    /// <returns>Whether the bundle handles the type.</returns>
    bool IsDefaultHandler(string contentType, string bundleIdentifier);

    /// <summary>Records a bundle and the types it declares.</summary>
    /// <param name="bundle">The bundle directory.</param>
    /// <returns>Zero, or a Launch Services error.</returns>
    int RegisterBundle(string bundle);

    /// <summary>Makes a bundle the default handler for every role.</summary>
    /// <param name="contentType">The type identifier.</param>
    /// <param name="bundleIdentifier">The bundle identifier.</param>
    /// <returns>Zero, or a Launch Services error.</returns>
    int SetDefaultHandler(string contentType, string bundleIdentifier);
}
