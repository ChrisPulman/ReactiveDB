// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Writes invitations as JSON without reflection, and with the same result on every version of .NET.</summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(LinkInvitation))]
internal sealed partial class LinkFileJson : JsonSerializerContext;
