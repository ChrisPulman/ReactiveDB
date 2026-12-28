// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>Coordinates the installed application with its update helper.</summary>
internal interface IUpdateInstallation
{
    /// <summary>Gets the application or release version.</summary>
    string Version { get; }

    /// <summary>Gets the platform identifier.</summary>
    string Rid { get; }

    /// <summary>Gets the private download directory.</summary>
    string Cache { get; }

    /// <summary>Checks the installation and parent for write access.</summary>
    /// <returns>Whether automatic replacement is possible.</returns>
    bool CanReplace();

    /// <summary>Starts the external helper after closing is confirmed.</summary>
    /// <param name="package">Verified release.</param>
    /// <param name="restart">Whether to reopen.</param>
    void Queue(UpdatePackage package, bool restart);

    /// <summary>Commits the update on successful startup.</summary>
    /// <returns>A saved bundle notice, if any.</returns>
    string? Confirm();

    /// <summary>Reads and clears a persisted installation failure for a manual check.</summary>
    /// <returns>The failure message, if any.</returns>
    string? TakeFailure();
}
