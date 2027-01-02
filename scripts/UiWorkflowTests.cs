// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Checks how the release workflow passes the Windows installers on, and runs its own steps with small files.</summary>
[DebuggerDisplay("{_work}")]
public sealed class UiWorkflowTests
{
    /// <summary>The package publication job.</summary>
    private const string Publish = "publish-nuget";

    /// <summary>The package verification job.</summary>
    private const string Signatures = "verify-signatures";

    /// <summary>The version of the test release.</summary>
    private const string Version = "1.2.3-rc.4";

    /// <summary>The job that builds the installers.</summary>
    private const string Build = "installers";

    /// <summary>The job that signs the installers.</summary>
    private const string Sign = "sign-installers";

    /// <summary>The job that verifies the installers.</summary>
    private const string Verify = "verify-installers";

    /// <summary>The job that publishes the installers.</summary>
    private const string Release = "create-release";

    /// <summary>The step that compares the installers before the signature.</summary>
    private const string InputCheck = "Check that the unsigned installers are those of the build";

    /// <summary>The step that compares the installers before the publication.</summary>
    private const string OutputCheck = "Check both downloaded installers";

    /// <summary>The variable that the workflow uses for the outputs of a step.</summary>
    private const string OutputVariable = "GITHUB_OUTPUT";

    /// <summary>The variable with the checksum of the x64 installer.</summary>
    private const string X64Variable = "X64_SHA256";

    /// <summary>The variable with the checksum of the Arm64 installer.</summary>
    private const string Arm64Variable = "ARM64_SHA256";

    /// <summary>The variable with the checksums of the unsigned installers.</summary>
    private const string UnsignedVariable = "UNSIGNED";

    /// <summary>The working directory of one test.</summary>
    private DirectoryInfo _work = null!;

    /// <summary>Gets the lines of the workflow.</summary>
    private static string[] Workflow { get; } = File.ReadAllLines(GetPath());

    /// <summary>Gets the directory with the installers.</summary>
    private string Installers => Path.Combine(_work.FullName, "signed-installers");

    /// <summary>Gets the x64 installer.</summary>
    private string X64 => Path.Combine(Installers, UiInstaller.GetName(Version, "win-x64"));

    /// <summary>Creates two small installers.</summary>
    /// <returns>The asynchronous setup.</returns>
    [Before(Test)]
    public async Task CreateAsync()
    {
        _work = Directory.CreateTempSubdirectory("reactivedb-ui-workflow-");
        _ = Directory.CreateDirectory(Installers);
        foreach (var runtime in UiInstaller.Runtimes)
        {
            await File.WriteAllTextAsync(Path.Combine(Installers, UiInstaller.GetName(Version, runtime)), runtime);
        }
    }

    /// <summary>Deletes the files of the test.</summary>
    /// <returns>The asynchronous cleanup.</returns>
    [After(Test)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DeleteAsync() => DirectoryCleanup.DeleteAsync(_work);

    /// <summary>No job with secrets runs WiX, and each job of the installers waits for the one before.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task BuildsWithoutSecretsAsync()
    {
        const string builder = "BuildUiInstaller";
        const string secrets = "secrets.";
        const string environment = "environment:";
        var build = ReadJob(Build);
        await Assert.That(build).Contains(builder);
        await Assert.That(build).DoesNotContain(secrets);
        await Assert.That(build).DoesNotContain(environment);
        var sign = ReadJob(Sign);
        await Assert.That(sign).Contains($"{environment} release");
        await Assert.That(sign).DoesNotContain(builder);
        await Assert.That(sign.IndexOf(InputCheck, StringComparison.Ordinal)).IsBetween(0, sign.IndexOf(secrets, StringComparison.Ordinal));
        await Assert.That(sign).Contains($"${{{{ needs.{Build}.outputs.unsigned }}}}");
        await Assert.That(ReadNeeds(Sign)).Contains(Build);
        await Assert.That(ReadNeeds(Verify)).Contains(Sign);
        await Assert.That(ReadJob(Verify)).DoesNotContain(secrets);
        await Assert.That(ReadNeeds(Publish)).Contains(Verify);
        await Assert.That(ReadNeeds(Release)).Contains(Verify);
    }

    /// <summary>Only the installers of the build are signed.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SignsOnlyBuiltInstallersAsync()
    {
        const string end = "\nEND";
        var output = await RunAsync(Build, "Record the checksums of the unsigned installers", Installers);
        await Assert.That(output).StartsWith("unsigned<<END\n");
        var unsigned = output[(output.IndexOf('\n', StringComparison.Ordinal) + 1)..output.LastIndexOf(end, StringComparison.Ordinal)];
        _ = await CheckAsync(unsigned);
        await Assert.That(() => CheckAsync(string.Empty)).Throws<InvalidOperationException>();
        await Assert.That(() => CheckAsync(unsigned.Split('\n')[0])).Throws<InvalidOperationException>();

        var extra = Path.Combine(Installers, "extra.msi");
        await File.WriteAllTextAsync(extra, "extra");
        await Assert.That(() => CheckAsync(unsigned)).Throws<InvalidOperationException>();
        File.Delete(extra);
        await File.WriteAllTextAsync(X64, "changed");
        await Assert.That(() => CheckAsync(unsigned)).Throws<InvalidOperationException>();

        Task<string> CheckAsync(string checksums) => RunAsync(Sign, InputCheck, Installers, (UnsignedVariable, checksums));
    }

    /// <summary>Only the verified installers are published.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PublishesOnlyVerifiedInstallersAsync()
    {
        var release = ReadJob(Release);
        await Assert.That(release.IndexOf(OutputCheck, StringComparison.Ordinal)).IsBetween(0, release.IndexOf("gh release upload", StringComparison.Ordinal));
        var checksums = new List<string>();
        foreach (var runtime in UiInstaller.Runtimes)
        {
            await Assert.That(release).Contains($"${{{{ needs.{Verify}.outputs.{runtime} }}}}");
            await Assert.That(ReadJob(Verify)).Contains($"{runtime}: ${{{{ steps.checksum.outputs.{runtime} }}}}");
            var output = await RunAsync(Verify, "Record the checksum of the verified installer", _work.FullName, ("RID", runtime));
            await Assert.That(output).StartsWith($"{runtime}=");
            checksums.Add(output[(runtime.Length + 1)..].TrimEnd());
        }

        _ = await CheckAsync(checksums[0], checksums[1]);
        await Assert.That(() => CheckAsync(checksums[1], checksums[0])).Throws<InvalidOperationException>();
        await Assert.That(() => CheckAsync(checksums[0], string.Empty)).Throws<InvalidOperationException>();
        await Assert.That(() => CheckAsync(string.Empty, checksums[1])).Throws<InvalidOperationException>();
        await File.WriteAllTextAsync(X64, "changed");
        await Assert.That(() => CheckAsync(checksums[0], checksums[1])).Throws<InvalidOperationException>();

        Task<string> CheckAsync(string x64, string arm64) => RunAsync(Release, OutputCheck, Installers, (X64Variable, x64), (Arm64Variable, arm64));
    }

    /// <summary>Final signed files pass the scanner before consumers or publication, including verification-only rehearsals.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ScansSignedFilesBeforeUseAndPublicationAsync()
    {
        const string scanner = "dotnet run --file release-tools/scripts/ScanRelease.cs -- ";
        var packages = ReadJob(Signatures);
        var application = ReadJob("verify-ui");
        var installers = ReadJob(Verify);
        await Assert.That(packages.IndexOf($"{scanner}packages", StringComparison.Ordinal)).IsBetween(0, packages.IndexOf("VerifySignatures.cs", StringComparison.Ordinal));
        await Assert.That(application.IndexOf($"{scanner}signed-ui", StringComparison.Ordinal)).IsBetween(0, application.IndexOf("StartUi.cs", StringComparison.Ordinal));
        await Assert.That(installers.IndexOf($"{scanner}signed-installers", StringComparison.Ordinal)).IsBetween(0, installers.IndexOf("InstallUi.cs", StringComparison.Ordinal));
        await Assert.That(packages).Contains("runs-on: windows-latest");
        await Assert.That(installers).Contains("runs-on: ${{ matrix.os }}");
        await Assert.That(installers).Contains("- os: windows-latest");
        await Assert.That(installers).Contains("- os: windows-11-vs2026-arm");
        await Assert.That(application).Contains($"- name: Scan signed application archives with Microsoft Defender\n        if: matrix.os == 'windows-latest'\n        run: {scanner}signed-ui");
        foreach (var job in new[] { packages, application, installers })
        {
            await Assert.That(job).DoesNotContain("verifyOnly");
            await Assert.That(job).DoesNotContain("continue-on-error");
        }

        foreach (var prerequisite in new[] { Signatures, "verify-ui", Verify })
        {
            await Assert.That(ReadNeeds(Publish)).Contains(prerequisite);
        }

        await Assert.That(ReadNeeds(Release)).Contains(Publish);
        await Assert.That(ReadNeeds("verify-installed-package")).Contains(Signatures);
    }

    /// <summary>Uses the source restore before archiving with the separate release tools.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PackagesInPublishJobAsync()
    {
        var workflow = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(GetPath())!, "build-ui.yml"));
        var build = workflow.IndexOf("dotnet build apps/ReactiveDB.UI", StringComparison.Ordinal);
        var publish = workflow.IndexOf("dotnet publish apps/ReactiveDB.UI", StringComparison.Ordinal);
        var layout = workflow.IndexOf("dotnet run --file scripts/PackageUi.cs", StringComparison.Ordinal);
        var archive = workflow.IndexOf("dotnet run --file release-tools/scripts/ArchiveUi.cs", StringComparison.Ordinal);
        await Assert.That(build).IsGreaterThanOrEqualTo(0);
        await Assert.That(publish).IsGreaterThan(build);
        await Assert.That(layout).IsGreaterThan(publish);
        await Assert.That(archive).IsGreaterThan(layout);
        await Assert.That(workflow[layout..archive]).Contains("--published published");
        await Assert.That(workflow[build..layout]).DoesNotContain("dotnet clean");
        await Assert.That(workflow[..build]).Contains("path: release-tools");
    }

    /// <summary>The pull request package rehearsal compiles and scans on Windows before running its consumer.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ScansPullRequestPackagesBeforeConsumerAsync()
    {
        var workflow = (await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(GetPath())!, "verify.yml"))).Replace("\r\n", "\n", StringComparison.Ordinal);
        const string condition = "        if: inputs.releaseVersion == '' && matrix.os == 'windows-latest' && matrix.framework == 'net11.0'\n";
        const string compile = "dotnet build scripts/ScanRelease.cs -p:TreatWarningsAsErrors=true";
        const string scan = "dotnet run --file scripts/ScanRelease.cs -- packages";
        await Assert.That(workflow).Contains($"- name: Compile the release scanner on pull requests\n{condition}        run: {compile}");
        await Assert.That(workflow).Contains($"- name: Scan packed packages with Microsoft Defender on pull requests\n{condition}        run: {scan}");
        var packed = workflow.IndexOf("-o packages\n", StringComparison.Ordinal);
        var compiled = workflow.IndexOf(compile, StringComparison.Ordinal);
        var scanned = workflow.IndexOf(scan, StringComparison.Ordinal);
        var consumer = workflow.IndexOf("dotnet run --file scripts/TestPackageConsumer.cs -- \"$TFM\" packages", StringComparison.Ordinal);
        await Assert.That(compiled).IsBetween(packed + 1, scanned - 1);
        await Assert.That(scanned).IsBetween(compiled + 1, consumer - 1);
    }

    /// <summary>Reads a job without its comments.</summary>
    /// <param name="name">The job.</param>
    /// <returns>The lines, separated by line feeds.</returns>
    /// <exception cref="InvalidDataException">The workflow has no such job.</exception>
    private static string ReadJob(string name)
    {
        var start = Array.IndexOf(Workflow, $"  {name}:");
        if (start < 0)
        {
            throw new InvalidDataException($"The workflow has no job '{name}'.");
        }

        var job = new StringBuilder();
        for (var index = start + 1; index < Workflow.Length; index++)
        {
            var line = Workflow[index];
            if (line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ')
            {
                break;
            }

            _ = job.Append(line).Append('\n');
        }

        return job.ToString();
    }

    /// <summary>Reads the jobs that a job waits for.</summary>
    /// <param name="name">The job.</param>
    /// <returns>The names.</returns>
    /// <exception cref="InvalidDataException">The job waits for nothing.</exception>
    private static string[] ReadNeeds(string name)
    {
        const string prefix = "    needs: [";
        var line = Array.Find(ReadJob(name).Split('\n'), static line => line.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"The job '{name}' waits for nothing.");
        return line[prefix.Length..].TrimEnd(']').Split(", ");
    }

    /// <summary>Reads the script of a step.</summary>
    /// <param name="job">The job.</param>
    /// <param name="step">The name of the step.</param>
    /// <returns>The script.</returns>
    /// <exception cref="InvalidDataException">The job has no such step.</exception>
    private static string ReadScript(string job, string step)
    {
        const string block = "        run: |";
        const string indent = "          ";
        var lines = ReadJob(job).Split('\n');
        var start = Array.IndexOf(lines, $"      - name: {step}");
        start = start < 0 ? start : Array.IndexOf(lines, block, start);
        if (start < 0)
        {
            throw new InvalidDataException($"The job '{job}' has no step '{step}'.");
        }

        var script = new StringBuilder();
        for (var index = start + 1; lines[index].StartsWith(indent, StringComparison.Ordinal); index++)
        {
            _ = script.Append(lines[index].AsSpan(indent.Length)).Append('\n');
        }

        return script.ToString();
    }

    /// <summary>Finds bash. The first one in the search path of Windows can belong to the Linux subsystem, so the one of Git is used, as in GitHub Actions.</summary>
    /// <returns>The program.</returns>
    private static async Task<string> FindBashAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "bash";
        }

        var programs = (await ReleaseSignatures.RunAsync("git", null, "--exec-path")).Trim();
        return Path.GetFullPath(Path.Combine(programs, "..", "..", "..", "bin", "bash.exe"));
    }

    /// <summary>Finds the workflow.</summary>
    /// <param name="source">The path of this file.</param>
    /// <returns>The file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetPath([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(source)!)!, ".github", "workflows", "BuildDeploy.yml");

    /// <summary>Runs a step like GitHub Actions.</summary>
    /// <param name="job">The job.</param>
    /// <param name="step">The name of the step.</param>
    /// <param name="directory">The working directory.</param>
    /// <param name="variables">Additional environment variables.</param>
    /// <returns>The outputs of the step.</returns>
    /// <exception cref="InvalidOperationException">The step fails.</exception>
    private async Task<string> RunAsync(string job, string step, string directory, params (string Name, string Value)[] variables)
    {
        var output = Path.Combine(_work.FullName, "output");
        await File.WriteAllTextAsync(output, string.Empty);
        (string Name, string Value)[] common =
        [
            ("VERSION", Version),
            ("RUNNER_TEMP", _work.FullName),
            ("GITHUB_STEP_SUMMARY", Path.Combine(_work.FullName, "summary")),
            (OutputVariable, output),
        ];
        var script = new StringBuilder();
        foreach (var (name, value) in ((string Name, string Value)[])[.. common, .. variables])
        {
            _ = script.Append("export ").Append(name).Append("='").Append(value).Append("'\n");
        }

        var path = Path.Combine(_work.FullName, "step.sh");
        await File.WriteAllTextAsync(path, script.Append(ReadScript(job, step)).ToString());
        _ = await ReleaseSignatures.RunAsync(await FindBashAsync(), directory, "--noprofile", "--norc", "-eo", "pipefail", path);
        return await File.ReadAllTextAsync(output);
    }
}
