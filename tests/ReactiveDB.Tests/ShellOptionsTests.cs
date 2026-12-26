// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Tests shell invocation options.</summary>
public sealed class ShellOptionsTests
{
    /// <summary>Expected AllowEnvironment literal.</summary>
    private const string AllowEnvironment = "-allow-env";

    /// <summary>Expected SelectOne literal.</summary>
    private const string SelectOne = "SELECT 1";

    /// <summary>Empty arguments preserve the default in-memory session and rendering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Defaults()
    {
        var options = new ShellOptions();
        options.Parse([]);
        await Assert.That(options.Path).IsEqualTo(":memory:");
        await Assert.That(options.Sql).IsNull();
        await Assert.That(options.Init).IsNull();
        await Assert.That(options.Help).IsFalse();
        await Assert.That(options.Version).IsFalse();
        await Assert.That(options.ReadOnly).IsFalse();
        await Assert.That(options.NoInit).IsFalse();
        await Assert.That(options.Bail).IsFalse();
        await Assert.That(options.Render.Mode).IsEqualTo("list");
        await Assert.That(options.Render.Headers).IsFalse();
        await Assert.That(options.Environment.Count).IsEqualTo(0);
    }

    /// <summary>Switches and positional arguments configure a shell session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesSwitchesAndPositionalArguments()
    {
        var options = new ShellOptions();
        options.Parse(["-help", "-version", "-readonly", "-no-init", "-bail", "-csv", "-header", "-init", "init.sql", "-separator", ";", "-nullvalue", "NULL", "data.dbrx", SelectOne]);
        await Assert.That(options.Help).IsTrue();
        await Assert.That(options.Version).IsTrue();
        await Assert.That(options.ReadOnly).IsTrue();
        await Assert.That(options.NoInit).IsTrue();
        await Assert.That(options.Bail).IsTrue();
        await Assert.That(options.Init).IsEqualTo("init.sql");
        await Assert.That(options.Path).IsEqualTo("data.dbrx");
        await Assert.That(options.Sql).IsEqualTo(SelectOne);
        await Assert.That(options.Render.Mode).IsEqualTo("csv");
        await Assert.That(options.Render.Headers).IsTrue();
        await Assert.That(options.Render.Separator).IsEqualTo(";");
        await Assert.That(options.Render.NullValue).IsEqualTo("NULL");
    }

    /// <summary>Later rendering switches override earlier switches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterRenderingSwitchesWin()
    {
        var options = new ShellOptions();
        options.Parse(["-csv", "-json", "-header", "-noheader"]);
        await Assert.That(options.Render.Mode).IsEqualTo("json");
        await Assert.That(options.Render.Headers).IsFalse();
    }

    /// <summary>Allowlisted environment variables are captured and indexed case-insensitively.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllowlistedEnvironmentIsCaptured()
    {
        var options = new ShellOptions();
        options.Parse([AllowEnvironment, "PATH"]);
        await Assert.That(options.Environment.ContainsKey("path")).IsTrue();
        await Assert.That(options.Environment["path"]).IsEqualTo(System.Environment.GetEnvironmentVariable("PATH"));
    }

    /// <summary>Unknown switches, excess positionals and forbidden environment names are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArgumentsAreRejected()
    {
        string[][] cases =
        [
            ["-unknown"],
            ["db", SelectOne, "extra"],
            [AllowEnvironment, "PASSWORD"],
            ["-init"],
            ["-separator"],
            ["-nullvalue"],
            [AllowEnvironment],
        ];
        foreach (var args in cases)
        {
            var options = new ShellOptions();
            await Assert.That(() => options.Parse(args)).Throws<ArgumentException>();
        }
    }
}
