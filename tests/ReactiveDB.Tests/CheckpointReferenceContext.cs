// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Generated row reference test metadata.</summary>
[JsonSerializable(typeof(List<int>[]))]
internal sealed partial class CheckpointReferenceContext : JsonSerializerContext;
