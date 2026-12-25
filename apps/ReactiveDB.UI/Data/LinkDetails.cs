// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Values entered to reach a ReactiveDB database link.</summary>
/// <param name="Host">Server name, which must match its certificate.</param>
/// <param name="Port">TCP port.</param>
/// <param name="Certificate">PKCS#12 client certificate path.</param>
/// <param name="Password">Certificate password, which is never stored.</param>
/// <param name="Authority">Private certificate authority path, or empty for system trust.</param>
/// <param name="CheckRevocation">Whether revocation is checked online.</param>
internal sealed record LinkDetails(string Host, int Port, string Certificate, string Password, string Authority, bool CheckRevocation);
