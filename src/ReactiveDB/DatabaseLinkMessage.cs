// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A bounded message on an upgraded stream.</summary>
/// <param name="Kind">Message type.</param>
/// <param name="Id">Correlation identifier.</param>
/// <param name="Version">Version or zero.</param>
/// <param name="Payload">Encoded data.</param>
internal readonly record struct DatabaseLinkMessage(DatabaseLinkKind Kind, int Id, long Version, byte[] Payload);
