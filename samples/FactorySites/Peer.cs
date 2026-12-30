// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace FactorySites;

/// <summary>One remote site's outgoing connection target and incoming client grant.</summary>
/// <param name="Role">Remote role.</param>
/// <param name="Host">Target DNS name.</param>
/// <param name="Port">Target TCP port.</param>
/// <param name="Fingerprint">Expected client SHA-256 fingerprint.</param>
/// <param name="ServerCertificate">Imported server certificate as Base64 DER, or null when the sites share a root.</param>
/// <param name="ClientCertificate">Imported client certificate as Base64 DER, or null when the sites share a root.</param>
internal sealed record Peer(string Role, string Host, int Port, string Fingerprint, string? ServerCertificate = null, string? ClientCertificate = null);
