// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ReactiveDB.Sync;

namespace ReactiveDB.TwoComputers;

/// <summary>Generated JSON contracts for the coordination protocol.</summary>
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Participant))]
[JsonSerializable(typeof(CaseResult))]
[JsonSerializable(typeof(PublicFile))]
[JsonSerializable(typeof(SyncChange[]))]
[JsonSerializable(typeof(StorageCases.FilePayload))]
internal sealed partial class ControlJson : JsonSerializerContext
{
    /// <summary>Gets the generated contract for a coordination message.</summary>
    /// <typeparam name="T">Message type.</typeparam>
    /// <returns>The contract registered for the message.</returns>
    /// <exception cref="InvalidOperationException">The message type has no contract.</exception>
    internal static JsonTypeInfo<T> Message<T>() => Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new InvalidOperationException($"No coordination JSON contract for {typeof(T).Name}.");
}
