#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ReleasePackages.cs
#:include UiInstallerVersion.cs

using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ReactiveDB.Verification;

var solution = XDocument.Load("ReactiveDB.slnx");

var projects = new List<string>();

foreach (var attribute in solution.Descendants("Project").Attributes(nameof(Path)))
{
    var path = attribute.Value.Replace('\\', '/');
    if (path.StartsWith("src/", StringComparison.OrdinalIgnoreCase))
    {
        projects.Add(path);
    }
}

ReleasePackages.ValidateProjects(projects);

var sha = Git("rev-parse", "HEAD").Trim();

ReleasePackages.ValidateSourceTree(Git("ls-tree", "-r", "-z", "--name-only", sha, "--", "src"));

var tags = Git("tag", "--list", "v*").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

var stable = new Regex(@"\Av(\d+\.\d+\.\d+)\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

var basis = new Version(0, 0, 0);

foreach (var tag in tags)
{
    var match = stable.Match(tag);
    if (match.Success && Version.Parse(match.Groups[1].Value) > basis)
    {
        basis = Version.Parse(match.Groups[1].Value);
    }
}

var version = Environment.GetEnvironmentVariable("BUMP")?.ToLowerInvariant() switch
{
    "major" => $"{checked(basis.Major + 1)}.0.0",
    "minor" => $"{basis.Major}.{checked(basis.Minor + 1)}.0",
    "patch" => $"{basis.Major}.{basis.Minor}.{checked(basis.Build + 1)}",
    _ => throw new InvalidOperationException("Invalid release level."),
};

var channel = Environment.GetEnvironmentVariable("CHANNEL") ?? string.Empty;

if (!channel.Equals("none", StringComparison.OrdinalIgnoreCase))
{
    if (!new[] { "alpha", "beta", "rc" }.Contains(channel, StringComparer.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("Invalid release channel.");
    }

    var prefix = $"{version}-{channel}.";
    var numbered = new Regex(@"\A\d+\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    var number = 0;
    foreach (var tag in tags)
    {
        var match = numbered.Match(tag.StartsWith($"v{prefix}", StringComparison.Ordinal) ? tag[(prefix.Length + 1)..] : string.Empty);
        if (match.Success)
        {
            number = Math.Max(number, int.Parse(match.Value, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    version = $"{prefix}{checked(number + 1)}";
}

if (tags.Contains($"v{version}", StringComparer.OrdinalIgnoreCase))
{
    throw new InvalidOperationException($"Tag v{version} already exists.");
}

// Fails here, before anything is built, when Windows Installer could not order the version.
_ = UiInstallerVersion.Map(version);

File.AppendAllText(
    Environment.GetEnvironmentVariable("GITHUB_OUTPUT") ?? throw new InvalidOperationException("Missing GITHUB_OUTPUT."),
    $"version={version}{Environment.NewLine}sha={sha}{Environment.NewLine}packages={string.Join(' ', ReleasePackages.Ids)}{Environment.NewLine}");

File.AppendAllText(
    Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") ?? throw new InvalidOperationException("Missing GITHUB_STEP_SUMMARY."),
    $"ReactiveDB {version} from {sha}{Environment.NewLine}");

static string Git(params string[] arguments)
{
    var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start Git.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    var status = process.WaitForExitStatus();
    Task.WaitAll(output, error);
    return status.ExitCode == 0 ? output.Result : throw new InvalidOperationException(error.Result);
}
