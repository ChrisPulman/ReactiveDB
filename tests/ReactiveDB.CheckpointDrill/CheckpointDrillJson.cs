// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.CheckpointDrill;

/// <summary>Source-generated schema for the checkpoint drills.</summary>
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(CheckpointRow[]))]
internal sealed partial class CheckpointDrillJson : JsonSerializerContext;
