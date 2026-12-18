// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection.PortableExecutable;
using ReactiveDB.Verification;

namespace ReactiveDB.Tests;

/// <summary>Checks the association between a managed assembly and its portable symbols.</summary>
public sealed class PortablePdbIdentityTests
{
    /// <summary>Accepts the matching symbols but rejects valid symbols from a different build.</summary>
    /// <param name="assemblyName">The assembly to compare with the test project's symbols.</param>
    /// <param name="matches">Whether the assembly was built with those symbols.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ReactiveDB.Tests.dll", true)]
    [Arguments("ReactiveDB.dll", false)]
    public async Task MatchesBuild(string assemblyName, bool matches)
    {
        await using var assemblyStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, assemblyName));
        using var assembly = new PEReader(assemblyStream, PEStreamOptions.LeaveOpen);
        await using var symbols = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.Tests.pdb"));
        await Assert.That(PortablePdbIdentity.Matches(assembly, symbols)).IsEqualTo(matches);
    }

    /// <summary>Rejects corrupt data even when the symbol file is not empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMalformedSymbols()
    {
        await using var assemblyStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ReactiveDB.Tests.dll"));
        using var assembly = new PEReader(assemblyStream, PEStreamOptions.LeaveOpen);
        await using var symbols = new MemoryStream([0]);
        await Assert.That(() => PortablePdbIdentity.Matches(assembly, symbols)).Throws<BadImageFormatException>();
    }
}
