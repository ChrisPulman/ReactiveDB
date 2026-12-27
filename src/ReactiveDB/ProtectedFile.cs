// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one new encrypted file.</summary>
/// <param name="Role">File purpose.</param>
/// <param name="Image">Consecutive parts of the plaintext.</param>
/// <param name="Number">Journal commit, or null for the next checkpoint generation.</param>
/// <param name="Layout">Plaintext checkpoint format.</param>
/// <param name="Keys">Keys that a rotation prepares, or null for the current keys.</param>
internal sealed record ProtectedFile(
    ProtectedRole Role,
    ReadOnlyMemory<byte>[] Image,
    long? Number = null,
    CheckpointLayout Layout = CheckpointLayout.Legacy,
    ProtectedKeys? Keys = null);
