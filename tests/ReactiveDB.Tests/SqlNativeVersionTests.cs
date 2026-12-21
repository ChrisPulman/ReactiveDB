// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.InteropServices;

namespace ReactiveDB.Tests;

/// <summary>Tests library build and runtime identification.</summary>
public sealed class SqlNativeVersionTests
{
    /// <summary>The relation exposes the assembly version and runtime identifier in one row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VersionReportsAssemblyAndRuntime()
    {
        var assembly = typeof(Database).Assembly;
        var information = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = information?.Split('+')[0] ?? assembly.GetName().Version?.ToString();
        var rows = await new Database().Current.QuerySql("SELECT library_version, source_id, platform FROM reactivedb_version()", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["library_version"]).IsEqualTo(version);
        await Assert.That(rows[0]["platform"]).IsEqualTo(RuntimeInformation.RuntimeIdentifier);
        var revision = rows[0]["source_id"] as string;
        if (revision is null)
        {
            return;
        }

        await Assert.That(information).IsEqualTo($"{version}+{revision}");
        foreach (var character in revision)
        {
            await Assert.That(char.IsAsciiHexDigit(character)).IsTrue();
        }
    }

    /// <summary>Version parsing rejects arbitrary or incomplete revision metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParseVersionHandlesMissingAndInvalidMetadata()
    {
        const string sampleVersion = "1.2.3";
        const string maximumRevision = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        (string? Input, string? Version, string? Revision)[] cases =
        [
            (null, null, null),
            (sampleVersion, sampleVersion, null),
            ($"{sampleVersion}+", sampleVersion, null),
            ($"{sampleVersion}+abcdef", sampleVersion, null),
            ($"{sampleVersion}+abcdefg", sampleVersion, null),
            ($"{sampleVersion}+abcdef0", sampleVersion, "abcdef0"),
            ($"{sampleVersion}+{maximumRevision}", sampleVersion, maximumRevision),
            ($"{sampleVersion}+{maximumRevision}0", sampleVersion, null),
        ];
        foreach (var (input, expectedVersion, expectedRevision) in cases)
        {
            var (version, revision) = SqlInformation.ParseVersion(input is null ? null : new(input));
            await Assert.That(version).IsEqualTo(expectedVersion);
            await Assert.That(revision).IsEqualTo(expectedRevision);
        }
    }

    /// <summary>Version rows participate in normal SQL filtering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VersionCanBeFiltered() =>
        GroupingAssertions.CheckAsync("SELECT library_version FROM reactivedb_version() WHERE library_version IS NULL", []);
}
