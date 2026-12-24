// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that nullable integer slots survive promotion to structural keys.</summary>
public sealed class IntegerSetSlotPromotionTests
{
    /// <summary>First integer component.</summary>
    private const int FirstValue = 17;

    /// <summary>Second integer component.</summary>
    private const int SecondValue = 29;

    /// <summary>Value that requires structural storage.</summary>
    private const string StructuralValue = "promoted";

    /// <summary>Promotion preserves every null mask, slot number, and boxed integer type.</summary>
    /// <param name="width">Number of key components.</param>
    /// <param name="structuralComponent">Component containing the first noninteger value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(2, 0)]
    [Arguments(2, 1)]
    public async Task PromotionPreservesNullableSlots(int width, int structuralComponent)
    {
        var comparer = new NumericKeyComparer();
        var slots = new SqlIntegerSetSlots(width, comparer, true);
        object?[][] initialKeys = width == 1
            ? [[null], [FirstValue]]
            : [[null, null], [FirstValue, null], [null, SecondValue], [FirstValue, SecondValue]];

        for (var index = 0; index < initialKeys.Length; index++)
        {
            var key = initialKeys[index];
            var slot = slots.Locate(ref key, out var exists);
            await Assert.That(slot).IsEqualTo(index);
            await Assert.That(exists).IsFalse();
        }

        var structuralKey = new object?[width];
        structuralKey[structuralComponent] = StructuralValue;
        var structuralSlot = slots.Locate(ref structuralKey, out var structuralExists);
        await Assert.That(structuralSlot).IsEqualTo(initialKeys.Length);
        await Assert.That(structuralExists).IsFalse();
        await Assert.That(comparer.HashedLong).IsFalse();
        await Assert.That(comparer.HashedInteger).IsTrue();

        for (var index = 0; index < initialKeys.Length; index++)
        {
            var key = (object?[])initialKeys[index].Clone();
            var slot = slots.Locate(ref key, out var exists);
            await Assert.That(slot).IsEqualTo(index);
            await Assert.That(exists).IsTrue();

            var numericEquivalent = new object?[width];
            for (var component = 0; component < width; component++)
            {
                var value = initialKeys[index][component];
                numericEquivalent[component] = value is int number ? (object)(long)number : value;
            }

            var equivalentSlot = slots.Locate(ref numericEquivalent, out var equivalentExists);
            await Assert.That(equivalentSlot).IsEqualTo(index);
            await Assert.That(equivalentExists).IsTrue();
        }

        structuralKey[structuralComponent] = StructuralValue;
        await Assert.That(slots.Locate(ref structuralKey, out var repeatedExists)).IsEqualTo(structuralSlot);
        await Assert.That(repeatedExists).IsTrue();

        var newKey = new object?[width];
        Array.Fill(newKey, SecondValue);
        await Assert.That(slots.Locate(ref newKey, out var newExists)).IsEqualTo(initialKeys.Length + 1);
        await Assert.That(newExists).IsFalse();
        Array.Fill(newKey, SecondValue);
        await Assert.That(slots.Locate(ref newKey, out var duplicateExists)).IsEqualTo(initialKeys.Length + 1);
        await Assert.That(duplicateExists).IsTrue();
    }

    /// <summary>Uses identical equality and hashes for boxed integers and boxed longs.</summary>
    private sealed class NumericKeyComparer : IEqualityComparer<object?[]>
    {
        /// <summary>Gets whether hashing observed a boxed long.</summary>
        public bool HashedLong { get; private set; }

        /// <summary>Gets whether hashing observed a boxed integer.</summary>
        public bool HashedInteger { get; private set; }

        /// <inheritdoc/>
        public bool Equals(object?[]? x, object?[]? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null || x.Length != y.Length)
            {
                return false;
            }

            for (var component = 0; component < x.Length; component++)
            {
                if (!object.Equals(Normalize(x[component]), Normalize(y[component])))
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public int GetHashCode(object?[] obj)
        {
            HashCode hash = default;
            foreach (var value in obj)
            {
                HashedLong |= value is long;
                HashedInteger |= value is int;
                hash.Add(Normalize(value));
            }

            return hash.ToHashCode();
        }

        /// <summary>Normalizes numeric components while preserving null and text.</summary>
        /// <param name="value">Component to normalize.</param>
        /// <returns>The numeric or original component.</returns>
        private static object? Normalize(object? value) => value is int number ? (long)number : value;
    }
}
