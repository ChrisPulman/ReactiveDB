// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>Downloads and verifies releases for the desktop.</summary>
internal interface IUpdateSource
{
    /// <summary>Downloads the latest eligible release.</summary>
    /// <param name="currentVersion">Running version.</param>
    /// <param name="rid">Runtime identifier.</param>
    /// <param name="cache">Private cache directory.</param>
    /// <param name="progress">Version and percentage callback.</param>
    /// <param name="cancellationToken">Window cancellation.</param>
    /// <returns>The verified release, if newer.</returns>
    Task<UpdatePackage?> FetchAsync(string currentVersion, string rid, string cache, Action<string, int> progress, CancellationToken cancellationToken);
}
