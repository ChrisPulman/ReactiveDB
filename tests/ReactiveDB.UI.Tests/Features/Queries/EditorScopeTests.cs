// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks which scripts can change the schema of an editor.</summary>
public sealed class EditorScopeTests
{
    /// <summary>Only whole words that change a schema lead to a question to the server.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="expected">Whether the schema can be another one afterwards.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT user_id FROM users WHERE cause = 'other'", false)]
    [Arguments("SELECT 1 -- use the schema", false)]
    [Arguments("SELECT \"schema\" FROM information", false)]
    [Arguments("SET search_path TO sales", true)]
    [Arguments("SELECT set_config('search_path', 'sales', false)", true)]
    [Arguments("DROP SCHEMA sales", true)]
    [Arguments("RESET ALL", true)]
    [Arguments("ROLLBACK", true)]
    public async Task OnlyWholeWordsMatter(string sql, bool expected) =>
        await Assert.That(EditorScope.Changes(CodeSyntax.PostgreSql, sql)).IsEqualTo(expected);
}
