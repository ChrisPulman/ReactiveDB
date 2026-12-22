// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One evaluated frame edge.</summary>
/// <param name="Offset">Signed distance or calendar direction.</param>
/// <param name="Calendar">Optional calendar displacement.</param>
internal readonly record struct SqlFrameDistance(decimal Offset, Interval? Calendar);
