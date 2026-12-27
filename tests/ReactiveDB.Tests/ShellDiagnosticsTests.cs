// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;
using ReactiveDB.Shell;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>OPS-12 writes a support bundle that has counters and events, but no content of the database.</summary>
public sealed class ShellDiagnosticsTests
{
    /// <summary>Bundle file.</summary>
    private const string BundleName = "bundle.json";

    /// <summary>Skips the user script.</summary>
    private const string NoInit = "-no-init";

    /// <summary>Bundle option.</summary>
    private const string Option = "-diagnostics";

    /// <summary>Setting value field.</summary>
    private const string Value = "value";

    /// <summary>Setting change field.</summary>
    private const string Changed = "changed";

    /// <summary>Text that must not be in a bundle: a name, a value and statement text.</summary>
    private static readonly string[] Private = ["hidden_table", "hidden column", "hidden_value", "hidden_path", "INSERT", "CREATE"];

    /// <summary>The command describes the open database and has none of its content.</summary>
    /// <param name="persistent">Whether the shell opens a file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandWritesPrivateBundle(bool persistent) => WithPathAsync(async path =>
    {
        var bundle = Path.Combine(Path.GetDirectoryName(path)!, BundleName);
        var script = $"""
            SET logging_level='debug';
            SET enable_logging=true;
            SET search_path='main';
            CREATE TABLE hidden_table ("hidden column" VARCHAR PRIMARY KEY);
            INSERT INTO hidden_table VALUES ('hidden_value');
            INSERT INTO hidden_table VALUES ('hidden_value');
            SELECT * FROM hidden_path;
            .diagnostics "{bundle.Replace('\\', '/')}"
            """;
        var (code, error) = await RunAsync([NoInit, persistent ? path : ":memory:"], script);
        await Assert.That(code).IsEqualTo(1);
        await Assert.That(error).Contains("hidden_path");
        var text = await File.ReadAllTextAsync(bundle);
        foreach (var part in Private)
        {
            await Assert.That(text).DoesNotContain(part);
        }

        await Assert.That(text).DoesNotContain(Path.GetFileName(Path.GetDirectoryName(path)!));
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("version").GetInt32()).IsEqualTo(1);
        await Assert.That(root.GetProperty("objects").GetProperty("tables").GetString()).IsEqualTo("1");
        await Assert.That(root.GetProperty("storage")[0].GetProperty("row_count").GetString()).IsEqualTo("1");
        var messages = new List<string?>();
        foreach (var entry in root.GetProperty("events").EnumerateArray())
        {
            messages.Add(entry.GetProperty("message").GetString());
        }

        await Assert.That(messages).Contains("failed").And.Contains("rollback").And.Contains("commit");
    });

    /// <summary>A text setting shows its value only when it holds a fixed word.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsAreFiltered() => WithPathAsync(static async path =>
    {
        var bundle = Path.Combine(Path.GetDirectoryName(path)!, BundleName);
        var (code, error) = await RunAsync([NoInit, Option, bundle, ":memory:", "SET logging_level='debug'; CREATE SCHEMA hidden_path; SET search_path='hidden_path'"], string.Empty);
        await Assert.That(error).IsEmpty();
        await Assert.That(code).IsEqualTo(0);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(bundle));
        var settings = new Dictionary<string, JsonElement>();
        foreach (var setting in document.RootElement.GetProperty(nameof(settings)).EnumerateArray())
        {
            settings.Add(setting.GetProperty("name").GetString()!, setting);
        }

        await Assert.That(settings["logging_level"].GetProperty(Value).GetString()).IsEqualTo("debug");
        await Assert.That(settings["logging_level"].GetProperty(Changed).GetBoolean()).IsTrue();
        await Assert.That(settings["logging_component"].GetProperty(Changed).GetBoolean()).IsFalse();
        await Assert.That(settings["search_path"].TryGetProperty(Value, out _)).IsFalse();
        await Assert.That(settings["search_path"].GetProperty(Changed).GetBoolean()).IsTrue();
        await Assert.That(settings["logging_capacity"].TryGetProperty(Value, out _)).IsTrue();
    });

    /// <summary>The option needs no statement and never replaces a file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OptionKeepsExistingFile() => WithPathAsync(static async path =>
    {
        var bundle = Path.Combine(Path.GetDirectoryName(path)!, BundleName);
        string[] arguments = [NoInit, Option, bundle];
        await Assert.That((await RunAsync(arguments, "SELECT not_read")).Code).IsEqualTo(0);
        var first = await File.ReadAllBytesAsync(bundle);
        var (code, error) = await RunAsync(arguments, string.Empty);
        await Assert.That(code).IsEqualTo(1);
        await Assert.That(error).IsNotEmpty();
        await Assert.That(await File.ReadAllBytesAsync(bundle)).IsEquivalentTo(first);
        await Assert.That((await RunAsync([Option], string.Empty)).Code).IsNotEqualTo(0);
        await Assert.That((await RunAsync([NoInit], ".diagnostics\n")).Code).IsEqualTo(1);
    });

    /// <summary>Runs the shell with captured errors.</summary>
    /// <param name="arguments">Command line.</param>
    /// <param name="script">Standard input.</param>
    /// <returns>Exit code and diagnostics.</returns>
    private static async Task<(int Code, string Error)> RunAsync(string[] arguments, string script)
    {
        using var input = new StringReader(script);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        var code = await ShellApplication.RunAsync(arguments, input, output, error, CancellationToken.None);
        return (code, error.ToString());
    }
}
