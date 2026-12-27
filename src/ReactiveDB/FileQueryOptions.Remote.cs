// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Configures remote access independently of the local file grant.</summary>
public sealed partial class FileQueryOptions
{
    /// <summary>Gets or initializes the host registration used for remote file queries.</summary>
    public ISqlRemoteFileAccess? RemoteFiles { get; init; }
}
