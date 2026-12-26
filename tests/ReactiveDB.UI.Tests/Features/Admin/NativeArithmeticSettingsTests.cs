// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Checks the choices and SQL used by the arithmetic and logging settings form.</summary>
public sealed class NativeArithmeticSettingsTests
{
    /// <summary>The displayed setting can be changed through its form and reset.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="initial">Default value.</param>
    /// <param name="changed">Other value.</param>
    /// <param name="literal">Expected SQL literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ieee_floating_point_ops", "true", "false", "false")]
    [Arguments("integer_division", "false", "true", "true")]
    [Arguments("arithmetic_profile", "legacy", "v1", "'v1'")]
    [Arguments("enable_logging", "false", "true", "true")]
    [Arguments("logging_flush", "false", "true", "true")]
    [Arguments("logging_level", "info", "debug", "'debug'")]
    [Arguments("logging_storage", "memory", "stderr", "'stderr'")]
    [Arguments("logging_component", "all", "query", "'query'")]
    public async Task ChoiceChangesAndResetsSetting(string name, string initial, string changed, string literal)
    {
        await using var session = SourceFactory.CreateMemory(1);
        var settings = await NativeSettings.ReadAsync(session, CancellationToken.None);
        var row = settings.Find(AdminNames.Name, name)!;
        var field = NativeSettings.CreateField(row, name);
        await Assert.That(row.Text(AdminNames.Value).ToLowerInvariant()).IsEqualTo(initial);
        await Assert.That(row.Text(AdminNames.Description)).IsNotEmpty();
        await Assert.That(field.Kind).IsEqualTo(FieldKind.Choice);
        await Assert.That(field.Default).IsEqualTo(initial);
        var choices = new List<string?>();
        foreach (var choice in field.Choices)
        {
            choices.Add(choice.Value?.ToString());
        }

        await Assert.That(choices).Contains(changed);

        var values = new FormValues(new Dictionary<string, object?> { ["value"] = changed });
        await Assert.That(NativeSettings.Literal(name, values)).IsEqualTo(literal);
        _ = await session.ExecuteAsync($"SET {name} = {NativeSettings.Literal(name, values)}", CancellationToken.None);
        settings = await NativeSettings.ReadAsync(session, CancellationToken.None);
        await Assert.That(settings.Find(AdminNames.Name, name)!.Text(AdminNames.Value).ToLowerInvariant()).IsEqualTo(changed);
        _ = await session.ExecuteAsync($"RESET {name}", CancellationToken.None);
        settings = await NativeSettings.ReadAsync(session, CancellationToken.None);
        await Assert.That(settings.Find(AdminNames.Name, name)!.Text(AdminNames.Value).ToLowerInvariant()).IsEqualTo(initial);
    }
}
