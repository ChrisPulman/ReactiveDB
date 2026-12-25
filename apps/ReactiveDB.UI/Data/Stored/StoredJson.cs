// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.UI.Data.Stored;

/// <summary>Reads and writes stored lists without reflection.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(List<HistoryEntry>))]
[JsonSerializable(typeof(List<SavedQuery>))]
internal sealed partial class StoredJson : JsonSerializerContext;
