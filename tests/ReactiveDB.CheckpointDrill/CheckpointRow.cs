// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.CheckpointDrill;

/// <summary>One typed row for the large-data checkpoint drill.</summary>
/// <param name="Id">Stable row key.</param>
/// <param name="Value">Large ASCII payload.</param>
internal sealed record CheckpointRow(int Id, string Value);
