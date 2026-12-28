#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include UiArchive.cs
#:include UiFile.cs
#:include UiMacBundle.cs
#:include UiMacReport.cs
#:include UiMacSwitch.cs
#:include UiRelease.cs

using ReactiveDB.Verification;

const int usageError = 2;

const string codesign = "codesign";

// This narrow mode lets each native build lane exercise normalisation before both archives exist.
if (args is ["--code", var originalArchive, var finalArchive, var runtimeIdentifier]
    && UiMacBundle.Runtimes.Contains(runtimeIdentifier, StringComparer.Ordinal))
{
    await UiMacBundle.CompareCodeAsync(originalArchive, finalArchive, runtimeIdentifier);
    return 0;
}

if (args is not [var version, var built, var final, var signature, .. var remaining]
    || (signature, remaining) is not ((UiMacSwitch.AdHoc, []) or (UiMacSwitch.DeveloperId, [{ Length: > 0 }])))
{
    await Console.Error.WriteLineAsync("""
        Usage: dotnet run --file scripts/VerifyMacUi.cs -- <version> <archives of the build jobs> <final archives> <signature>
          <signature>  ad-hoc, or developer-id followed by the Apple team
        """);
    return usageError;
}

var team = remaining is [var expected] ? expected : null;

var evidence = new System.Text.StringBuilder().AppendLine("### Verified macOS signatures").AppendLine();

var work = Directory.CreateTempSubdirectory("reactivedb-ui-mac-");

try
{
    foreach (var runtime in UiMacBundle.Runtimes)
    {
        var name = UiRelease.GetArchive(version, runtime);
        UiMacBundle.Compare(Path.Combine(built, name), Path.Combine(final, name), runtime, signature);
        await UiMacBundle.CompareCodeAsync(Path.Combine(built, name), Path.Combine(final, name), runtime);
        var bundle = await UiMacBundle.ExtractAsync(Path.Combine(final, name), runtime, Path.Combine(work.FullName, runtime));
        _ = await UiMacBundle.RunAsync(codesign, "--verify", "--deep", "--strict", "--all-architectures", "--verbose=2", bundle);
        foreach (var file in (string[])[.. UiMacBundle.FindCode(bundle), bundle])
        {
            // codesign describes a signature in its error output and prints entitlements to its standard output.
            UiMacReport.RequireSignature((await UiMacBundle.RunAsync(codesign, "--display", "--verbose=4", file)).Error, team);
            if (!string.IsNullOrWhiteSpace((await UiMacBundle.RunAsync(codesign, "--display", "--entitlements", "-", "--xml", file)).Output))
            {
                throw new InvalidDataException($"'{file}' has entitlements.");
            }
        }

        if (team is null)
        {
            _ = evidence.AppendLine($"- {runtime}: ad-hoc signature, no Apple certificate, not notarised");
            continue;
        }

        _ = await UiMacBundle.RunAsync("xcrun", "stapler", "validate", bundle);

        // Two independent checks of the ticket: the requirement of codesign and the decision of Gatekeeper.
        _ = await UiMacBundle.RunAsync(codesign, "--verify", "--strict", "-R=notarized", "--check-notarization", bundle);
        var (output, error) = await UiMacBundle.RunAsync("spctl", "--assess", "--type", "execute", "--verbose=4", bundle);
        UiMacReport.RequireNotarised(output + error);
        _ = evidence.AppendLine($"- {runtime}: Developer ID signature of team {team}, hardened runtime, timestamp and attached ticket");
    }
}
finally
{
    await DirectoryCleanup.DeleteAsync(work);
}

await Console.Out.WriteLineAsync(evidence.ToString());

await UiMacBundle.ReportAsync("GITHUB_STEP_SUMMARY", evidence.ToString());

return 0;
