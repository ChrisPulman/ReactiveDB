// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Returns null where a codec must return a value.</summary>
/// <param name="cancelled">Whether decoding reports cancellation instead.</param>
public sealed class CodecNullCodec(bool cancelled = false) : ExtensionCodec<string>("app_null", 1)
{
    /// <inheritdoc/>
    protected override string Parse(string text) => text;

    /// <inheritdoc/>
    protected override string Format(string value) => value;

    /// <inheritdoc/>
    protected override byte[] Encode(string value) => value.Length == 0 ? null! : [(byte)value.Length];

    /// <inheritdoc/>
    protected override string Decode(ReadOnlySpan<byte> payload, int version) => cancelled ? throw new OperationCanceledException() : null!;
}
