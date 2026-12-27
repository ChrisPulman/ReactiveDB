// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Updates;

/// <summary>A downloaded archive verified against the publisher's signed manifest.</summary>
/// <param name="Version">Semantic release version.</param>
/// <param name="Archive">Absolute archive path.</param>
/// <param name="Sha256">Expected lowercase SHA256 digest.</param>
internal sealed record UpdatePackage(string Version, string Archive, string Sha256);
