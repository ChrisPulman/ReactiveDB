// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>Starts a separate process for replacement or restart.</summary>
internal interface IUpdateLauncher
{
    /// <summary>Starts the requested operation.</summary>
    /// <param name="executable">Installed application path.</param>
    /// <param name="arguments">Process arguments.</param>
    void Start(string executable, params string[] arguments);
}
