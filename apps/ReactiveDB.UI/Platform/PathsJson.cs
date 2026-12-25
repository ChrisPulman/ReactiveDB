// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.UI.Platform;

/// <summary>Writes and reads the paths that one start of the application hands to another.</summary>
[JsonSerializable(typeof(string[]))]
internal sealed partial class PathsJson : JsonSerializerContext;
