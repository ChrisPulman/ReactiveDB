#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Security.Cryptography;

const string PostgresProvider = "postgresql";

const string LocalDb = "sqllocaldb";

const int SecretBytes = 32;

const int TimeoutMinutes = 2;

const int ProbeInterval = 1000;

const string Project = "tests/ReactiveDB.Server.IntegrationTests";

const string Postgres = "docker.io/library/postgres@sha256:6114b760ee2297b648beb51c25a7beb32c5096e4a7c20d9f74191a58f6206934";

const string MySql = "docker.io/library/mysql@sha256:5f6879400661ce93f2d9080c9855cb8b3e2a65b1a509986abb21e78f44268b00";

if (args is not [("sqlserver" or PostgresProvider or "mysql")] and not [(PostgresProvider or "mysql"), "--wsl-podman"])
{
    throw new ArgumentException("Supply sqlserver, postgresql or mysql. Containers optionally support --wsl-podman.");
}

var provider = args[0];

var wsl = args.Length == 2;

foreach (var framework in new[] { "net10.0", "net11.0" })
{
    var name = $"ReactiveDB_{Guid.NewGuid():N}";
    var tests = Command(
        "dotnet",
        "run",
        "--no-build",
        "--project",
        Project,
        "-c",
        "Release",
        "-f",
        framework,
        "--",
        "--coverage",
        "--coverage-output-format",
        "cobertura",
        "--coverage-output",
        "coverage.xml");
    tests.Environment["REACTIVEDB_TEST_SERVER"] = provider;
    if (provider == "sqlserver")
    {
        _ = Run(Command(LocalDb, "create", name));
        try
        {
            _ = Run(Command(LocalDb, "start", name));
            tests.Environment["REACTIVEDB_TEST_INSTANCE"] = name;
            _ = Run(tests);
        }
        finally
        {
            _ = Run(Command(LocalDb, "stop", name, "-k"), allowFailure: true);
            _ = Run(Command(LocalDb, "delete", name));
        }

        continue;
    }

    var postgres = provider == PostgresProvider;
    var port = postgres ? "5432" : "3306";
    var secret = postgres ? "POSTGRES_PASSWORD" : "MYSQL_PASSWORD";
    var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretBytes));
    var start = Container(
        "run",
        "--detach",
        "--rm",
        "--name",
        name,
        "-p",
        $"127.0.0.1::{port}",
        "-e",
        secret,
        "-e",
        postgres ? "POSTGRES_USER=reactivedb" : "MYSQL_USER=reactivedb",
        "-e",
        postgres ? "POSTGRES_DB=reactivedb_test" : "MYSQL_DATABASE=reactivedb_test");
    start.Environment[secret] = password;
    if (!postgres)
    {
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add("MYSQL_ROOT_PASSWORD");
        start.Environment["MYSQL_ROOT_PASSWORD"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretBytes));
    }

    if (wsl)
    {
        start.Environment["WSLENV"] = postgres ? secret : $"{secret}:MYSQL_ROOT_PASSWORD";
    }

    start.ArgumentList.Add(postgres ? Postgres : MySql);
    _ = Run(start);
    try
    {
        var address = Run(Container("port", name, port), capture: true);
        const string Prefix = "127.0.0.1:";
        if (!address.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Expected a loopback port.");
        }

        tests.Environment["REACTIVEDB_TEST_PORT"] = address[Prefix.Length..];
        tests.Environment["REACTIVEDB_TEST_PASSWORD"] = password;
        var timer = Stopwatch.StartNew();
        while (true)
        {
            var probe = postgres
                ? Container("exec", name, "pg_isready", "-h", "127.0.0.1", "-U", "reactivedb", "-d", "reactivedb_test")
                : Container("exec", name, "mysqladmin", "ping", "-h", "127.0.0.1", "--silent");
            if (Run(probe, allowFailure: true) == "0")
            {
                break;
            }

            if (timer.Elapsed > TimeSpan.FromMinutes(TimeoutMinutes))
            {
                throw new TimeoutException("Database did not become ready.");
            }

            Thread.Sleep(ProbeInterval);
        }

        _ = Run(tests);
    }
    finally
    {
        _ = Run(Container("rm", "-f", name));
    }
}

ProcessStartInfo Container(params string[] arguments) =>
    wsl ? Command("wsl", ["--exec", "podman", .. arguments]) : Command("docker", arguments);

static ProcessStartInfo Command(string file, params string[] arguments)
{
    var info = new ProcessStartInfo(file) { UseShellExecute = false };
    foreach (var argument in arguments)
    {
        info.ArgumentList.Add(argument);
    }

    return info;
}

static string Run(ProcessStartInfo info, bool capture = false, bool allowFailure = false)
{
    info.RedirectStandardOutput = capture;
    using var process = Process.Start(info) ?? throw new InvalidOperationException($"Failed to start {info.FileName}.");
    var output = capture ? process.StandardOutput.ReadToEnd().Trim() : string.Empty;
    var status = process.WaitForExitStatus();
    if (!allowFailure && status.ExitCode != 0)
    {
        throw new InvalidOperationException($"{info.FileName} exited with code {status.ExitCode}.");
    }

    return capture ? output : status.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
