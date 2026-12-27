// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Stores amounts such as "EUR 1250". Version 1 uses 32-bit amounts and version 2 uses 64-bit amounts.</summary>
/// <param name="version">Payload version to write.</param>
/// <param name="name">SQL type name.</param>
/// <param name="descending">Whether to order by falling amount instead of by encoded bytes.</param>
[System.Diagnostics.DebuggerDisplay("Money codec version {Version}")]
public sealed class CodecMoneyCodec(int version = 1, string name = "app_money", bool descending = false) : ExtensionCodec<CodecMoney>(name, version)
{
    /// <summary>Length of a currency code.</summary>
    private const int CurrencyLength = 3;

    /// <summary>Gets an optional observer for cancellation during CSV conversion.</summary>
    internal Action<string>? Parsing { get; init; }

    /// <inheritdoc/>
    protected override Comparison<CodecMoney>? Ordering => descending ? static (left, right) => right.Cents.CompareTo(left.Cents) : null;

    /// <inheritdoc/>
    protected override CodecMoney Parse(string text)
    {
        Parsing?.Invoke(text);
        return text.Length > CurrencyLength + 1 && text[CurrencyLength] == ' '
            && long.TryParse(text.AsSpan(CurrencyLength + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var cents)
            ? new(cents, text[..CurrencyLength])
            : throw new FormatException("Expected a currency code and an integer amount.");
    }

    /// <inheritdoc/>
    protected override string Format(CodecMoney value) => string.Create(CultureInfo.InvariantCulture, $"{value.Currency} {value.Cents}");

    /// <inheritdoc/>
    protected override byte[] Encode(CodecMoney value)
    {
        var width = Width(Version);
        var payload = new byte[width + CurrencyLength];
        if (width == sizeof(int))
        {
            BinaryPrimitives.WriteInt32BigEndian(payload, checked((int)value.Cents));
        }
        else
        {
            BinaryPrimitives.WriteInt64BigEndian(payload, value.Cents);
        }

        _ = Encoding.ASCII.GetBytes(value.Currency, payload.AsSpan(width));
        return payload;
    }

    /// <inheritdoc/>
    protected override CodecMoney Decode(ReadOnlySpan<byte> payload, int version)
    {
        var width = Width(version);
        if (payload.Length != width + CurrencyLength)
        {
            throw new FormatException("Unexpected payload length.");
        }

        var cents = width == sizeof(int) ? BinaryPrimitives.ReadInt32BigEndian(payload) : BinaryPrimitives.ReadInt64BigEndian(payload);
        return new(cents, Encoding.ASCII.GetString(payload[width..]));
    }

    /// <summary>Gets the size of the amount.</summary>
    /// <param name="version">Payload version.</param>
    /// <returns>Number of bytes.</returns>
    private static int Width(int version) => version == 1 ? sizeof(int) : sizeof(long);
}
