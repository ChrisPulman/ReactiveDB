// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Tests the CI association evidence with fake registry, shell, process and window observations.</summary>
public sealed class UiAssociationEvidenceTests
{
    /// <summary>A folder name that requires quoting on the command line.</summary>
    private const string Folder = "User databases";

    /// <summary>The original app's fake process ID.</summary>
    private const int PrimaryProcess = 42;

    /// <summary>A different fake process ID.</summary>
    private const int OtherProcess = 43;

    /// <summary>A different fake window identity.</summary>
    private const int OtherWindow = 2;

    /// <summary>Rejects a competing choice, wrong executable and unquoted file argument.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task ChecksFreshRegistrationAsync()
    {
        const string path = @"C:\Program Files\ReactiveDB\ReactiveDB.UI.exe";
        const string progId = UiAssociationEvidence.ProgramId;
        var registry = new UiAssociationEvidence(progId, [progId], false, false, $"\"{path}\" \"%1\"", path);

        await Assert.That(registry.IsRegisteredFor(path)).IsTrue();
        await Assert.That((registry with { UserChoice = true }).IsRegisteredFor(path)).IsFalse();
        await Assert.That((registry with { Choices = [progId, "Other.Database"] }).IsRegisteredFor(path)).IsFalse();
        await Assert.That((registry with { Executable = null }).IsRegisteredFor(path)).IsFalse();
        await Assert.That((registry with { Executable = "other.exe" }).IsRegisteredFor(path)).IsFalse();
        await Assert.That((registry with { Command = $"\"{path}\" %1" }).IsRegisteredFor(path)).IsFalse();
    }

    /// <summary>Rejects a registration with any remaining shell resolution or ProgID.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task ChecksRemovalAsync()
    {
        var registry = new UiAssociationEvidence(null, [], false, false, null, null);

        await Assert.That(registry.IsUnassociated).IsTrue();
        await Assert.That((registry with { Default = UiAssociationEvidence.ProgramId }).IsUnassociated).IsFalse();
        await Assert.That((registry with { Choices = [UiAssociationEvidence.ProgramId] }).IsUnassociated).IsFalse();
        await Assert.That((registry with { UserChoice = true }).IsUnassociated).IsFalse();
        await Assert.That((registry with { Command = "ReactiveDB.UI.exe" }).IsUnassociated).IsFalse();
        await Assert.That((registry with { Executable = "ReactiveDB.UI.exe" }).IsUnassociated).IsFalse();
    }

    /// <summary>Requires the exact path and one live source after a cold shell open.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task ChecksColdOpenAsync()
    {
        const string name = "Café 'stock' database.dbrx";
        var path = Path.Combine(Folder, name);
        const string row = $"{name}, data source, ReactiveDB, collapsed, level 1";
        var process = new UiShellOpenEvidence([PrimaryProcess], 1, [path], [row]);

        await Assert.That(process.Matches(PrimaryProcess, 0, [path])).IsTrue();
        await Assert.That((process with { Window = 0 }).Matches(PrimaryProcess, 0, [path])).IsFalse();
        await Assert.That((process with { Paths = [Path.Combine("Other folder", name)] }).Matches(PrimaryProcess, 0, [path])).IsFalse();
        await Assert.That((process with { Sources = [] }).Matches(PrimaryProcess, 0, [path])).IsFalse();
        await Assert.That((process with { Processes = [PrimaryProcess, OtherProcess] }).Matches(PrimaryProcess, 0, [path])).IsFalse();
    }

    /// <summary>Requires each database once in the original process and window after handover.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task ChecksHandoverAsync()
    {
        string[] paths = [Path.Combine(Folder, "First.dbrx"), Path.Combine(Folder, "Second.dbrx")];
        const string first = "First.dbrx, data source, ReactiveDB, collapsed, level 1";
        const string second = "Second.dbrx, data source, ReactiveDB, expanded, level 1";
        var process = new UiShellOpenEvidence([PrimaryProcess], 1, [paths[1], paths[0]], [first, second]);

        await Assert.That(process.Matches(PrimaryProcess, 1, paths)).IsTrue();
        await Assert.That((process with { Processes = [OtherProcess] }).Matches(PrimaryProcess, 1, paths)).IsFalse();
        await Assert.That((process with { Window = OtherWindow }).Matches(PrimaryProcess, 1, paths)).IsFalse();
        await Assert.That((process with { Sources = [first, second, second] }).Matches(PrimaryProcess, 1, paths)).IsFalse();
        await Assert.That((process with { Sources = [second, second] }).Matches(PrimaryProcess, 1, paths)).IsFalse();
        await Assert.That((process with { Paths = [paths[0], paths[1], paths[1]] }).Matches(PrimaryProcess, 1, paths)).IsFalse();
    }

    /// <summary>Creates actual database files and detects a modification to either original.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task ChecksOriginalDatabaseBytesAsync()
    {
        using var fixture = new UiAssociationFixture();
        await fixture.CreateAsync(CancellationToken.None);
        await fixture.RequireUnchangedAsync(CancellationToken.None);
        await Assert.That(new FileInfo(fixture.First).Length).IsGreaterThan(0);
        await Assert.That(new FileInfo(fixture.Second).Length).IsGreaterThan(0);

        await File.AppendAllTextAsync(fixture.Second, "changed");
        await Assert.That(() => fixture.RequireUnchangedAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }
}
