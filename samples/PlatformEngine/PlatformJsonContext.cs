// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace PlatformEngine;

/// <summary>Provides reflection-free serialization for the qualification database.</summary>
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(HostedReading[]))]
internal sealed partial class PlatformJsonContext : JsonSerializerContext;
