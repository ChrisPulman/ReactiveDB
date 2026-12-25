// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>JSON metadata that the application uses for its rows.</summary>
[JsonSerializable(typeof(Order[]))]
[JsonSerializable(typeof(int[]))]
internal sealed partial class OrderJson : JsonSerializerContext;
