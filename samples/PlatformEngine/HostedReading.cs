// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace PlatformEngine;

/// <summary>An application-owned immutable shape used by HOST-01.</summary>
/// <param name="Id">Stable primary key.</param>
/// <param name="Name">Measurement name.</param>
/// <param name="Value">Exact measurement value.</param>
internal sealed record HostedReading(int Id, string Name, decimal Value);
