// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace FactorySites;

/// <summary>The public file that an enrolled site gives to its peers. It contains no secret.</summary>
/// <param name="Format">File format name.</param>
/// <param name="Role">Site name.</param>
/// <param name="Host">DNS name in the server certificate.</param>
/// <param name="Port">TCP port that the peers dial.</param>
/// <param name="ServerCertificate">Server certificate as Base64 DER.</param>
/// <param name="ClientCertificate">Client certificate as Base64 DER.</param>
internal sealed record PublicSite(string? Format, string? Role, string? Host, int Port, string? ServerCertificate, string? ClientCertificate);
