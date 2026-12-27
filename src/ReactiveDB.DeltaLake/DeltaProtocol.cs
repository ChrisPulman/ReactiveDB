// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reader capabilities enabled by the active Delta protocol.</summary>
/// <param name="TimestampNtz">Whether timestamps without a time zone are enabled.</param>
/// <param name="ColumnMapping">Whether metadata can map logical to physical columns.</param>
/// <param name="DeletionVectors">Whether files can have deletion vectors.</param>
/// <param name="V2Checkpoint">Whether checkpoints can have sidecar files.</param>
internal sealed record DeltaProtocol(bool TimestampNtz, bool ColumnMapping, bool DeletionVectors, bool V2Checkpoint);
