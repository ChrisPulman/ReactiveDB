// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>A stream or a storage of a compound file.</summary>
/// <param name="Name">The stored name. Windows Installer encodes the names of its tables.</param>
/// <param name="IsStorage">Whether the entry has children instead of content.</param>
/// <param name="ClassId">The class identifier.</param>
/// <param name="Content">The content of a stream.</param>
/// <param name="Children">The entries of a storage in the order of the signature.</param>
internal sealed record UiCompoundEntry(string Name, bool IsStorage, byte[] ClassId, byte[] Content, List<UiCompoundEntry> Children);
