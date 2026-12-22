// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks mixed signed and unsigned wide bitwise operations against arbitrary-precision arithmetic.</summary>
public sealed class WideBitDifferentialTests
{
    /// <summary>Checks exact values and result types for both operand orders across a deterministic corpus.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MixedUnsignedAndSigned_MatchesBigIntegerReference()
    {
        const int seed = 2430;
        const int samples = 16;
        const int limbBits = 64;
        const int highBit = 127;
        const ulong highMultiplier = 0x9E3779B97F4A7C15UL;
        const ulong lowMultiplier = 0xD1B54A32D192ED03UL;
        var wideValues = new List<UInt128> { UInt128.One << highBit, UInt128.MaxValue };
        var signedValues = new List<object>
        {
            sbyte.MinValue, (sbyte)-1, sbyte.MaxValue,
            short.MinValue, (short)-1, short.MaxValue,
            int.MinValue, -1, int.MaxValue,
            long.MinValue, -1L, long.MaxValue,
            Int128.MinValue, -Int128.One, Int128.Zero, Int128.MaxValue,
        };

        for (var index = 0; index < samples; index++)
        {
            var high = unchecked(((ulong)index + seed) * highMultiplier);
            var low = unchecked(((ulong)index + seed) * lowMultiplier);
            wideValues.Add(((UInt128)high << limbBits) | low | (UInt128.One << highBit));
            signedValues.Add(unchecked((sbyte)low));
            signedValues.Add(unchecked((short)low));
            signedValues.Add(unchecked((int)low));
            signedValues.Add(unchecked((long)low));
            signedValues.Add(unchecked((Int128)(((UInt128)high << limbBits) | low)));
        }

        foreach (var wide in wideValues)
        {
            var wideReference = BigInteger.CreateChecked(wide);
            foreach (var signed in signedValues)
            {
                var signedReference = SignedReference(signed);

                foreach (var operation in new[] { "&", "|", "XOR" })
                {
                    var expected = operation switch
                    {
                        "&" => wideReference & signedReference,
                        "|" => wideReference | signedReference,
                        _ => wideReference ^ signedReference,
                    };

                    var forward = SqlBits.Binary(wide, signed, operation);
                    var reverse = SqlBits.Binary(signed, wide, operation);
                    await Assert.That(forward?.GetType()).IsEqualTo(typeof(BigInteger));
                    await Assert.That(reverse?.GetType()).IsEqualTo(typeof(BigInteger));
                    await Assert.That(forward).IsEqualTo((object)expected);
                    await Assert.That(reverse).IsEqualTo((object)expected);
                }
            }
        }
    }

    /// <summary>Converts a signed test operand to the arbitrary-precision reference type.</summary>
    /// <param name="value">Signed test operand.</param>
    /// <returns>The equivalent arbitrary-precision value.</returns>
    /// <exception cref="InvalidOperationException">The operand has an unsupported type.</exception>
    private static BigInteger SignedReference(object value) => value switch
    {
        sbyte number => new BigInteger(number),
        short number => new BigInteger(number),
        int number => new BigInteger(number),
        long number => new BigInteger(number),
        Int128 number => BigInteger.CreateChecked(number),
        _ => throw new InvalidOperationException(),
    };
}
