// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A bounded remote object whose independent readers see the same version.</summary>
public interface ISqlRemoteFile
{
    /// <summary>Opens an independent stream over the confirmed version.</summary>
    /// <returns>A seekable stream owned by the caller.</returns>
    Stream OpenRead();
}
