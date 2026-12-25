// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Tests the measurement that the memory tests rely on.</summary>
public sealed class ObjectSizeTests
{
    /// <summary>Everything that an object refers to counts, and shared objects count once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsEverythingOnce()
    {
        const int count = 1000;
        const int header = 24;
        const long numbers = header + (count * sizeof(long));
        const long text = header + (count * sizeof(char));
        const long tolerance = 200;
        var values = new long[count];
        var word = new string('a', count);
        await Assert.That(ObjectSize.Of(values)).IsEqualTo(numbers);
        await Assert.That(ObjectSize.Of(word)).IsEqualTo(text);
        await Assert.That(ObjectSize.Of(new object[] { values, values, word })).IsBetween(numbers + text, numbers + text + tolerance);
        await Assert.That(ObjectSize.Of(new Dictionary<int, (long[] Numbers, string Word)> { [1] = (values, word) })).IsBetween(numbers + text, numbers + text + tolerance + tolerance);
        await Assert.That(ObjectSize.Of(new HashSet<long>(values.Length))).IsGreaterThan(numbers);
    }
}
