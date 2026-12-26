// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB;

namespace Smoke;

/// <summary>Stores tags such as #release as UTF-8 text without the leading character.</summary>
internal sealed class ExtensionTagCodec() : ExtensionCodec<string>("app_tag", 1)
{
    /// <inheritdoc/>
    protected override string Parse(string text) => text is ['#', _, ..] ? text[1..] : throw new FormatException("Expected a tag such as #release.");

    /// <inheritdoc/>
    protected override string Format(string value) => $"#{value}";

    /// <inheritdoc/>
    protected override byte[] Encode(string value) => Encoding.UTF8.GetBytes(value);

    /// <inheritdoc/>
    protected override string Decode(ReadOnlySpan<byte> payload, int version) =>
        payload.IsEmpty ? throw new FormatException("A tag cannot be empty.") : Encoding.UTF8.GetString(payload);
}
