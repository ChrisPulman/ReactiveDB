// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.TwoComputers;

/// <summary>Public file of a factory site with the fingerprint that its owner calculated.</summary>
/// <param name="Content">Exact bytes of the public file.</param>
/// <param name="Sha256">SHA-256 fingerprint of the bytes.</param>
internal sealed record PublicFile(byte[] Content, string Sha256);
