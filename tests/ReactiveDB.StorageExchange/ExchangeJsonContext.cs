// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.StorageExchange;

/// <summary>Source-generated persistence metadata for typed exchange rows.</summary>
[JsonSerializable(typeof(Reading[]))]
internal sealed partial class ExchangeJsonContext : JsonSerializerContext;
