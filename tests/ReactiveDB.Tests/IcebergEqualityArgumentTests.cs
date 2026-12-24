// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies argument validation for equality-aware snapshot reads.</summary>
public sealed class IcebergEqualityArgumentTests
{
    /// <summary>Rejects a missing snapshot before enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullSnapshot()
    {
        var error = await Assert.That(static () => IcebergTable.ReadAsync(
            null!,
            static (_, _) => throw new InvalidOperationException(),
            static (_, _) => null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo("snapshot");
    }

    /// <summary>Rejects a missing stream resolver before enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullResolver()
    {
        var error = await Assert.That(static () => IcebergTable.ReadAsync(
            IcebergMixedFixture.Snapshot,
            null!,
            static (_, _) => null,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo("resolver");
    }

    /// <summary>Rejects a missing field resolver before enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullFieldResolver()
    {
        var error = await Assert.That(static () => IcebergTable.ReadAsync(
            IcebergMixedFixture.Snapshot,
            static (_, _) => throw new InvalidOperationException(),
            null!,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(error!.ParamName).IsEqualTo("resolveField");
    }
}
