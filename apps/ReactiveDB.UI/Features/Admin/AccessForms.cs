// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Forms that create accounts and change their rights on a server.</summary>
internal static class AccessForms
{
    /// <summary>Field of an account.</summary>
    private const string UserField = "user";

    /// <summary>Field of the computer of an account.</summary>
    private const string HostField = "host";

    /// <summary>Field of a password.</summary>
    private const string PasswordField = "password";

    /// <summary>Field that lets an account create databases.</summary>
    private const string DatabasesField = "databases";

    /// <summary>Field that lets an account create others.</summary>
    private const string UsersField = "users";

    /// <summary>Field of the target of rights.</summary>
    private const string TargetField = "target";

    /// <summary>Field of the extent of rights.</summary>
    private const string LevelField = "level";

    /// <summary>Field that lets an account pass its rights on.</summary>
    private const string PassField = "pass";

    /// <summary>Field that includes tables created later.</summary>
    private const string LastingField = "lasting";

    /// <summary>Field of the rights to remove.</summary>
    private const string RightsField = "rights";

    /// <summary>Gets the action that creates an account.</summary>
    internal static AdminAction NewUser { get; } = new("New user…", "Create an account that can sign in to this server", CreateAsync) { NeedsRow = false };

    /// <summary>Gets the action that gives rights.</summary>
    internal static AdminAction Grant { get; } = new("Give rights…", "Let an account read or change rows", GrantAsync) { NeedsRow = false };

    /// <summary>Gets the action that takes the rights in a row away.</summary>
    internal static AdminAction Revoke { get; } = new("Take rights away…", "Remove some or all rights in this row", RevokeAsync) { Applies = static row => row.Text(AdminNames.Name).Length != 0 };

    /// <summary>Asks for an account and creates it.</summary>
    /// <param name="target">List of accounts.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task CreateAsync(AdminTarget target)
    {
        var session = (ProviderSession)target.Context.Session;
        var isMySql = session.Provider == ProviderDialect.MySql;
        var isSqlServer = session.Provider == ProviderDialect.SqlServer;
        List<FormField> fields = [FormField.Text(UserField, AdminNames.Name) with { IsRequired = true }];
        if (isMySql)
        {
            fields.Add(FormField.Text(HostField, "Can sign in from", "%") with
            {
                IsRequired = true,
                Help = "Name or address of a computer. % stands for every computer, localhost for the server itself.",
            });
        }

        fields.Add(FormField.Password(PasswordField, "Password") with
        {
            IsRequired = isMySql,
            Help = PasswordHelp(session.Provider),
        });
        if (!isMySql)
        {
            // A SQL Server role has rights in one database only.
            Func<FormValues, bool> isVisible = isSqlServer ? static values => values.Text(PasswordField).Length != 0 : static _ => true;
            fields.Add(FormField.Check(DatabasesField, "Can create databases") with { IsVisible = isVisible });
            fields.Add(FormField.Check(UsersField, "Can create other users") with
            {
                IsVisible = isVisible,
                Help = isSqlServer ? "This right is powerful. It also lets the user give almost any other right on the server." : string.Empty,
            });
        }

        var spec = new FormSpec($"New user on {ServerLocation.Of(session.Location)}", "Create user", fields)
        {
            Text = isSqlServer
                ? "A new user can sign in and open this database but sees no tables yet. Give rights afterwards."
                : "A new user can sign in but sees no tables yet. Give rights afterwards.",
            Reserves = session,
            Sql = values => AccessSql.Create(session, Read(values), true),

            // The form stays open when the server refuses the name or the password.
            Submit = async (values, _, token) => await session.ExecuteAsync(AccessSql.Create(session, Read(values), false), token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return;
        }

        target.Shell.Work.Report($"User {Read(values).Name} was created.");
        target.Refresh();
    }

    /// <summary>Explains the password of a new account.</summary>
    /// <param name="provider">Adapter.</param>
    /// <returns>The help.</returns>
    private static string PasswordHelp(ProviderDialect provider)
    {
        const string log = "The server can write this statement to its log.";
        if (provider == ProviderDialect.MySql)
        {
            return log;
        }

        const string group = "Leave it empty for a group of users that cannot sign in.";
        return provider == ProviderDialect.SqlServer
            ? $"{group} Most servers ask for at least 8 characters with small letters, capital letters and digits or signs."
            : $"{group} {log}";
    }

    /// <summary>Reads the account from a form.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>The account.</returns>
    private static NewAccount Read(FormValues values) => new(values.Text(UserField), values.Text(HostField), values.Text(PasswordField), values.Flag(DatabasesField), values.Flag(UsersField));

    /// <summary>Asks for rights and gives them.</summary>
    /// <param name="target">List of accounts or rights.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task GrantAsync(AdminTarget target)
    {
        var session = (ProviderSession)target.Context.Session;
        var isPostgreSql = session.Provider == ProviderDialect.PostgreSql;
        var text = session.Provider == ProviderDialect.SqlServer ? "Rights on a database or a schema include tables that are created later." : string.Empty;
        var selected = target.Selected?.Text(AdminNames.User);
        FormField[] fields =
        [
            FormField.Choice(UserField, AdminNames.User) with { IsRequired = true, Default = selected, Load = (_, token) => AccountsAsync(session, token) },
            FormField.Choice(TargetField, "On") with { IsRequired = true, Load = (_, token) => TargetsAsync(session, token) },
            FormField.Choice(
                LevelField,
                AdminNames.Rights,
                new("Read rows", GrantLevel.Read),
                new("Read and change rows", GrantLevel.Change, "Also add and delete rows."),
                new("Everything", GrantLevel.All, "Also change the structure.")),
            FormField.Check(LastingField, "Also for tables that are created later", true) with
            {
                IsVisible = values => isPostgreSql && values.Choice<CatalogItem>(TargetField)?.Kind is CatalogKind.Schema,
                Help = "Covers the tables that you create, not those of other users.",
            },
            FormField.Check(PassField, "May pass these rights on"),
        ];
        var spec = new FormSpec("Give rights", "Give rights", fields)
        {
            Text = isPostgreSql ? "Rights on a database cover connecting to it. Choose a schema or a table for its rows." : text,
            Session = session,
            Reserves = session,
            Sql = values => values.Choice<CatalogItem>(TargetField) is null ? string.Empty : AccessSql.Grant(session, ReadGrant(values)),
            IsWide = true,
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return;
        }

        var grant = ReadGrant(values);
        if (await AdminWork.ExecuteAsync(target.Shell, session, $"Giving rights to {grant.User}", [AccessSql.Grant(session, grant)], $"{grant.User} has the new rights."))
        {
            target.Refresh();
        }
    }

    /// <summary>Reads the rights from a form.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>The rights.</returns>
    private static NewGrant ReadGrant(FormValues values) => new(
        values.Text(UserField),
        values.Choice<CatalogItem>(TargetField)!,
        values.Choice<GrantLevel>(LevelField),
        values.Flag(PassField),
        values.Flag(LastingField));

    /// <summary>Lists the accounts of a server.</summary>
    /// <param name="session">Server.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> AccountsAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var table = await ServerQueries.For(session).Accounts!.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>();
        for (var index = 0; index < table.Rows.Length; index++)
        {
            var row = table.Row(index);
            var name = row.Text(AdminNames.User);
            if (!IsFixed(session, row, name))
            {
                choices.Add(new(name, name));
            }
        }

        return choices;
    }

    /// <summary>Tells whether an account has rights that nobody can change.</summary>
    /// <param name="session">Server.</param>
    /// <param name="row">Account.</param>
    /// <param name="name">Its name.</param>
    /// <returns>Whether the server refuses to change them.</returns>
    private static bool IsFixed(ProviderSession session, AdminRow row, string name) => session.Provider == ProviderDialect.SqlServer
        ? name == SqlServerAccess.Owner || row.Flag("You")
        : name.StartsWith("pg_", StringComparison.Ordinal);

    /// <summary>Lists what rights can be given on.</summary>
    /// <param name="session">Server.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The server or its databases, schemas and tables.</returns>
    private static async Task<IReadOnlyList<FormChoice>> TargetsAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var queries = ServerQueries.For(session);
        var isMySql = session.Provider == ProviderDialect.MySql;
        var choices = new List<FormChoice>();
        var databases = await queries.Databases!.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < databases.Rows.Length; index++)
        {
            var row = databases.Row(index);
            if (!isMySql && !row.Flag("Open here"))
            {
                continue;
            }

            // The open database comes first, so that nobody gives rights on more than that by accident.
            var name = row.Text(AdminNames.Name);
            choices.Insert(row.Flag("Open here") ? 0 : choices.Count, new($"Database {name}", new CatalogItem(CatalogKind.Database, name)));
        }

        var tables = await queries.Tables.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        if (!isMySql)
        {
            var schemas = new SortedSet<string>(StringComparer.Ordinal) { session.Provider == ProviderDialect.SqlServer ? SqlServerAccess.Owner : "public" };
            foreach (var row in tables.Rows)
            {
                _ = schemas.Add(CellText.Format(row[0]));
            }

            foreach (var schema in schemas)
            {
                choices.Add(new($"Schema {schema}", new CatalogItem(CatalogKind.Schema, schema)));
            }
        }

        choices.AddRange(TableActions.Choices(tables));
        if (isMySql)
        {
            choices.Add(new("Every database of the server", new CatalogItem(CatalogKind.Database, string.Empty)));
        }

        return choices;
    }

    /// <summary>Asks which rights of a row to remove and removes them.</summary>
    /// <param name="target">Row of the list of rights.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task RevokeAsync(AdminTarget target)
    {
        var row = target.Row;
        var session = (ProviderSession)target.Context.Session;
        var (user, all, isDenied) = (row.Text(AdminNames.User), row.Text(AdminNames.Rights), row.Flag(AdminNames.Denied));
        List<FormChoice> choices = [new("All of them", all)];
        foreach (var right in all.Split(", "))
        {
            choices.Add(new(right, right));
        }

        var name = row.Text(AdminNames.Name);
        var place = $"{row.Text(AdminNames.Kind).ToLowerInvariant()} {(row.Text(AdminNames.Column) is { Length: > 0 } column ? $"{column} of {name}" : name)}";
        var spec = new FormSpec(
            isDenied ? $"Stop refusing rights to {user}" : $"Take rights away from {user}",
            isDenied ? "Stop refusing" : "Take away",
            [FormField.Choice(RightsField, isDenied ? "Refused rights" : "Rights to remove", [.. choices])])
        {
            Text = isDenied
                ? $"{user} can use them on {place} again when something else gives them."
                : $"{user} can then no longer use them on {place}, unless a role gives them again.",
            IsDanger = !isDenied,
            Session = session,
            Reserves = session,
            Sql = values => AccessSql.Revoke(session, row, values.Text(RightsField)),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is { } values
            && await AdminWork.ExecuteAsync(target.Shell, session, $"Changing the rights of {user}", [spec.Sql(values)], $"The rights of {user} were changed."))
        {
            target.Refresh();
        }
    }
}
