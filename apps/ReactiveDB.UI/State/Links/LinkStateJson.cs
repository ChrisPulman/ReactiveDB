// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State.Links;

/// <summary>Writes shared databases and saved connections as JSON without reflection.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(SharedDefinition))]
[JsonSerializable(typeof(LinkInvitation))]
internal sealed partial class LinkStateJson : JsonSerializerContext;
