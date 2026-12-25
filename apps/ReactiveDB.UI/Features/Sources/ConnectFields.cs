// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Describes and reads the connection form.</summary>
internal static class ConnectFields
{
    /// <summary>Password field.</summary>
    internal const string Password = "password";

    /// <summary>Name field.</summary>
    internal const string Name = "name";

    /// <summary>Save field.</summary>
    internal const string Saves = "saves";

    /// <summary>Password storage field.</summary>
    internal const string Keeps = "keeps";

    /// <summary>SQLite file field.</summary>
    internal const string Target = "file";

    /// <summary>First server.</summary>
    private const string ThisComputer = "localhost";

    /// <summary>Name of the link choice.</summary>
    private const string Link = "ReactiveDB database link";

    /// <summary>Type field.</summary>
    private const string Adapter = "adapter";

    /// <summary>Creation field.</summary>
    private const string Creates = "creates";

    /// <summary>Host field.</summary>
    private const string Host = "host";

    /// <summary>Port field.</summary>
    private const string Port = "port";

    /// <summary>Database field.</summary>
    private const string Database = "database";

    /// <summary>User field.</summary>
    private const string User = "user";

    /// <summary>Provider settings field.</summary>
    private const string Extra = "extra";

    /// <summary>Client certificate field.</summary>
    private const string Certificate = "certificate";

    /// <summary>Certificate authority field.</summary>
    private const string Authority = "authority";

    /// <summary>Revocation field.</summary>
    private const string Revocation = "revocation";

    /// <summary>Explains the list of databases.</summary>
    private const string DatabaseHelp = "Open the list to see the databases of the server.";

    /// <summary>Explains the automatic encryption.</summary>
    private const string EncryptionHelp = "Automatic uses encryption when the server offers it.";

    /// <summary>Help for settings without a field of their own.</summary>
    private const string ExtraHelp = "Names and values from a connection string, separated by semicolons, such as";

    /// <summary>Field that shows the other settings.</summary>
    private const string More = "more";

    /// <summary>Encryption field.</summary>
    private const string Encryption = "encryption";

    /// <summary>Certificate authority field of a server.</summary>
    private const string ServerAuthority = "serverAuthority";

    /// <summary>Connection time limit field.</summary>
    private const string ConnectSeconds = "connectSeconds";

    /// <summary>Statement time limit field.</summary>
    private const string CommandSeconds = "commandSeconds";

    /// <summary>Explains why a password is not kept.</summary>
    private const string NoVault = "Passwords are not saved, because this computer has no password store that ReactiveDB can use.";

    /// <summary>Read-only field.</summary>
    private const string Protects = "protects";

    /// <summary>Longest time limit in seconds.</summary>
    private const int LongestSeconds = 86_400;

    /// <summary>Types of certificate files.</summary>
    private static readonly (string Name, string[] Extensions) Authorities = ("Certificates", [".pem", ".crt", ".cer"]);

    /// <summary>Creates the fields.</summary>
    /// <param name="start">First values.</param>
    /// <param name="vault">Password facility of the operating system, or null.</param>
    /// <returns>Fields in display order.</returns>
    internal static FormField[] Create(ConnectStart start, IPasswordVault? vault)
    {
        var dialect = start.Address?.Dialect;
        var known = start.Address?.Details ?? new(ThisComputer, 0, string.Empty, string.Empty, string.Empty, string.Empty);
        var file = string.Empty;
        if (dialect == ProviderDialect.Sqlite)
        {
            (file, known) = (known.Host, known with { Host = ThisComputer });
        }

        return
        [
            FormField.Choice(Adapter, "Database type", [.. Adapters(start.OnlySaves)]) with { Default = dialect },
            .. FileFields(file),
            .. AccountFields(known, known.Port != 0, start.KeepsPassword && vault is not null, LoadAsync),
            .. SaveFields(start, vault),
            .. MoreFields(known),
        ];

        async Task<IReadOnlyList<FormChoice>> LoadAsync(FormValues values, CancellationToken cancellationToken) =>
            await DatabasesAsync(await ReadServerAsync(values, start, vault, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the server.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>The server, or null for a file or a database link.</returns>
    internal static ServerAddress? ReadServer(FormValues values)
    {
        if (values.Choice<ProviderDialect>(Adapter) is not { } dialect || dialect == ProviderDialect.Sqlite)
        {
            return null;
        }

        var (host, port) = (values.Text(Host), (int)values.Whole(Port, dialect.DefaultPort));
        (host, port) = dialect == ProviderDialect.SqlServer ? ConnectionText.Locate(host, port) : (host, port);
        return new(dialect, new(host, port, values.Text(Database), values.Text(User), values.Text(Password), values.Text(Extra))
        {
            Label = values.Flag(Saves) ? values.Text(Name) : string.Empty,
            Encryption = values.Choice<ServerEncryption>(Encryption),
            Authority = HasAuthority(values) ? values.Text(ServerAuthority) : string.Empty,
            ConnectSeconds = (int?)values.Number(ConnectSeconds),
            CommandSeconds = (int?)values.Number(CommandSeconds),
            IsReadOnly = values.Flag(Protects),
        });
    }

    /// <summary>Reads the server with its password, which the operating system can have.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="start">First values of the form.</param>
    /// <param name="vault">Password facility of the operating system, or null.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The server, or null for a file or a database link.</returns>
    internal static async Task<ServerAddress?> ReadServerAsync(FormValues values, ConnectStart start, IPasswordVault? vault, CancellationToken cancellationToken)
    {
        if (ReadServer(values) is not { } address || address.Details.Password.Length != 0 || !start.KeepsPassword || vault is null)
        {
            return ReadServer(values);
        }

        var password = await vault.ReadAsync(start.Name, cancellationToken).ConfigureAwait(false);
        return address with { Details = address.Details with { Password = password ?? string.Empty } };
    }

    /// <summary>Opens a SQLite file or a database link.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="cancellationToken">Cancels the connection.</param>
    /// <returns>The session and its entry in the recent list.</returns>
    /// <exception cref="InputException">The file does not exist.</exception>
    internal static async Task<(IDataSession Session, RecentSource? Recent)> OpenAsync(FormValues values, CancellationToken cancellationToken)
    {
        if (values.Choice<ProviderDialect>(Adapter) is null)
        {
            var link = new LinkDetails(values.Text(Host), (int)values.Whole(Port), values.Text(Certificate), values.Text(Password), values.Text(Authority), values.Flag(Revocation));
            return (await LinkSession.OpenAsync(link, cancellationToken).ConfigureAwait(false), null);
        }

        var creates = values.Flag(Creates);
        var isReadOnly = values.Flag(Protects) && !creates;
        var path = PathOf(values);
        if (!creates && !File.Exists(path))
        {
            throw new InputException($"{path} does not exist. Choose another file, or select 'Create the file'.");
        }

        var session = await SourceFactory.OpenSqliteAsync(path, creates, isReadOnly, cancellationToken).ConfigureAwait(false);
        return (session, new(string.Empty, path, Extra: isReadOnly ? RecentSource.ReadOnly : string.Empty));
    }

    /// <summary>Reports whether connecting creates a file.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>Whether the user asked for it.</returns>
    internal static bool CreatesFile(FormValues values) => IsFile(values) && values.Flag(Creates);

    /// <summary>Checks a file that will be created, without creating it.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>What connecting will do, or null when nothing will be created.</returns>
    /// <exception cref="InputException">The file cannot be created.</exception>
    internal static string? CheckNewFile(FormValues values)
    {
        if (!CreatesFile(values))
        {
            return null;
        }

        var path = PathOf(values);
        if (File.Exists(path))
        {
            throw new InputException($"{path} exists already. Clear 'Create the file' to open it, or choose another name.");
        }

        var folder = Path.GetDirectoryName(path);
        return Directory.Exists(folder) ? $"'Connect' will create {path}." : throw new InputException($"The folder {folder} does not exist.");
    }

    /// <summary>Reads the path of a database file. A path that is not complete starts in the folder of the user.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string PathOf(FormValues values) => Path.GetFullPath(values.Text(Target), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>Lists the databases of the server.</summary>
    /// <param name="address">Server, or null.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Database names.</returns>
    private static async Task<IReadOnlyList<FormChoice>> DatabasesAsync(ServerAddress? address, CancellationToken cancellationToken)
    {
        if (address is null)
        {
            return [];
        }

        // A name that is not complete or does not exist must not prevent the list.
        var details = address.Details with { Database = address.Dialect == ProviderDialect.PostgreSql ? "postgres" : string.Empty };
        var session = (ProviderSession)await SourceFactory.OpenServerAsync(address.Dialect, details, cancellationToken).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            var names = await session.DatabasesAsync(cancellationToken).ConfigureAwait(false);
            return FormChoice.From([.. names]);
        }
    }

    /// <summary>Lists the types of databases.</summary>
    /// <param name="onlyServers">Whether only servers are offered.</param>
    /// <returns>The choices.</returns>
    private static List<FormChoice> Adapters(bool onlyServers)
    {
        var adapters = new List<FormChoice>();
        foreach (var dialect in ProviderDialect.Servers)
        {
            adapters.Add(new(dialect == ProviderDialect.MySql ? "MySQL or MariaDB" : dialect.Name, dialect));
        }

        if (!onlyServers)
        {
            adapters.Add(new("SQLite file", ProviderDialect.Sqlite));
            adapters.Add(new(Link));
        }

        return adapters;
    }

    /// <summary>Describes the fields of a SQLite file.</summary>
    /// <param name="file">First path, or an empty string.</param>
    /// <returns>The fields.</returns>
    private static FormField[] FileFields(string file) =>
    [
        FormField.OpenFile(Target, "Database file", ("SQLite database", [.. SourceFactory.SqliteExtensions])) with { Default = file, IsVisible = IsFile, IsRequired = true },
        FormField.Check(Creates, "Create the file") with { IsVisible = IsFile },
    ];

    /// <summary>Describes the fields of the address and the account.</summary>
    /// <param name="known">Known details.</param>
    /// <param name="hasPort">Whether the port is known.</param>
    /// <param name="isKept">Whether the operating system has the password.</param>
    /// <param name="load">Lists the databases of the server.</param>
    /// <returns>The fields.</returns>
    private static FormField[] AccountFields(
        ServerDetails known,
        bool hasPort,
        bool isKept,
        Func<FormValues, CancellationToken, Task<IReadOnlyList<FormChoice>>> load) =>
    [
        FormField.Text(Host, "Server", known.Host) with { IsVisible = IsRemote, IsRequired = true, Hint = HostHelp },
        FormField.Number(Port, "Port", hasPort ? known.Port : null) with
        {
            IsVisible = IsRemote,
            Suggest = static values => values.Choice<ProviderDialect>(Adapter)?.DefaultPort.ToString(CultureInfo.CurrentCulture) ?? string.Empty,
            Validate = CheckPort,
            Hint = static values => IsSqlServer(values) ? "Leave 1433 for a named instance. The server tells its port." : string.Empty,
        },
        .. LinkFields(),
        FormField.Text(User, "User", known.User) with
        {
            IsVisible = IsServer,
            Hint = static values => IsSqlServer(values) ? "Leave empty to sign in with your Windows account." : string.Empty,
        },
        FormField.Password(Password, "Password") with
        {
            Default = known.Password,
            IsVisible = IsRemote,
            Placeholder = isKept ? "Stored by the operating system" : string.Empty,
        },
        FormField.EditableChoice(Database, "Database") with
        {
            Default = known.Database,
            IsVisible = IsServer,
            Hint = static values => values.Choice<ProviderDialect>(Adapter) == ProviderDialect.PostgreSql
                ? $"{DatabaseHelp} When it is empty, the database with the name of the user is opened."
                : DatabaseHelp,
            Load = load,
            LoadsWhenOpened = true,
            DependsOn = [Adapter, Host, Port, User, Password, Encryption, ServerAuthority, Extra],
        },
    ];

    /// <summary>Describes the fields of a database link.</summary>
    /// <returns>The fields.</returns>
    private static FormField[] LinkFields() =>
    [
        FormField.OpenFile(Certificate, "Client certificate", ("Certificates", [".pfx", ".p12"])) with { IsVisible = IsLink, IsRequired = true, Placeholder = "client.pfx" },
        FormField.OpenFile(Authority, "Certificate authority", Authorities) with { IsVisible = IsLink, Help = "Leave empty to use the authorities that this computer trusts." },
        FormField.Check(Revocation, "Check certificate revocation online", true) with { IsVisible = IsLink },
    ];

    /// <summary>Describes the fields of a saved connection.</summary>
    /// <param name="start">First values.</param>
    /// <param name="vault">Password facility of the operating system, or null.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SaveFields(ConnectStart start, IPasswordVault? vault) =>
    [
        FormField.Check(Saves, "Save this connection", start.Name.Length != 0) with
        {
            IsVisible = values => !start.OnlySaves && IsServer(values),
            Help = vault is null ? NoVault : string.Empty,
        },
        FormField.Text(Name, "Name", start.Name) with
        {
            IsVisible = values => IsSaved(start, values),
            IsRequired = true,
            Help = vault is null && start.OnlySaves ? NoVault : string.Empty,
            Suggest = static values => values.Text(Database) is { Length: > 0 } database ? $"{database} on {values.Text(Host)}" : values.Text(Host),
        },
        FormField.Check(Keeps, $"Keep the password in {vault?.Name}", start.KeepsPassword) with
        {
            IsVisible = values => vault is not null && IsSaved(start, values),
            Help = "The settings of ReactiveDB never contain passwords.",
        },
    ];

    /// <summary>Describes the fields that are seldom changed.</summary>
    /// <param name="known">Known details.</param>
    /// <returns>The fields.</returns>
    private static FormField[] MoreFields(ServerDetails known) =>
    [
        FormField.Check(Protects, "Refuse changes", known.IsReadOnly) with { IsVisible = static values => IsServer(values) || (IsFile(values) && !values.Flag(Creates)) },
        FormField.Check(More, "Show encryption, time limits and other settings", HasMore(known)) with { IsVisible = IsServer },
        FormField.Choice(
            Encryption,
            "Encryption",
            new("Automatic", ServerEncryption.Automatic),
            new("Encrypted, and the certificate must be trusted", ServerEncryption.Verified),
            new("Encrypted, but the certificate is not checked", ServerEncryption.Required),
            new("Not encrypted", ServerEncryption.None)) with
        {
            Default = known.Encryption,
            IsVisible = ShowsMore,
            Hint = static values => IsSqlServer(values) ? "Automatic always uses encryption, and the certificate must be trusted." : EncryptionHelp,
        },
        FormField.Note("Others on the network can read your password and data.") with
        {
            IsVisible = static values => ShowsMore(values) && values.Choice<ServerEncryption>(Encryption) is ServerEncryption.None,
        },
        FormField.OpenFile(ServerAuthority, "Certificate authority", Authorities) with
        {
            Default = known.Authority,
            IsVisible = static values => ShowsMore(values) && HasAuthority(values),
            Help = "Leave empty to use the authorities that this computer trusts.",
        },
        Limit(ConnectSeconds, "Seconds to wait for a connection", known.ConnectSeconds, "Leave empty for 15 seconds."),
        Limit(CommandSeconds, "Seconds until a statement is stopped", known.CommandSeconds, "Leave empty to wait until it finishes or you cancel it."),
        FormField.Text(Extra, "Additional settings", known.Extra) with
        {
            IsVisible = ShowsMore,
            Hint = static values => $"{ExtraHelp} {(IsSqlServer(values) ? "MultiSubnetFailover=True" : "Keepalive=30")}.",
        },
    ];

    /// <summary>Describes a time limit.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value, or null.</param>
    /// <param name="help">Help text.</param>
    /// <returns>The field.</returns>
    private static FormField Limit(string id, string label, int? value, string help) =>
        FormField.Number(id, label, value) with { IsVisible = ShowsMore, IsWhole = true, Minimum = 1, Maximum = LongestSeconds, Help = help };

    /// <summary>Reports whether seldom changed settings have values.</summary>
    /// <param name="known">Known details.</param>
    /// <returns>Whether they should be visible.</returns>
    private static bool HasMore(ServerDetails known) =>
        known.Encryption is not ServerEncryption.Automatic || known.Extra.Length != 0 || known.Authority.Length != 0 || known.ConnectSeconds is not null || known.CommandSeconds is not null;

    /// <summary>Reports whether the form describes a server.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether a server is selected.</returns>
    private static bool IsServer(FormValues values) => values[Adapter] is ProviderDialect dialect && dialect != ProviderDialect.Sqlite;

    /// <summary>Reports whether the form describes a SQL Server.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether SQL Server is selected.</returns>
    private static bool IsSqlServer(FormValues values) => values.Choice<ProviderDialect>(Adapter) == ProviderDialect.SqlServer;

    /// <summary>Explains the address. An instance of SQL Server can have a name.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Help text.</returns>
    private static string HostHelp(FormValues values) => IsSqlServer(values)
        ? @"Name or address of the computer. Add the name of an instance, as in server\SQLEXPRESS or (localdb)\MSSQLLocalDB."
        : "Name or address of the computer.";

    /// <summary>Reports whether the form describes a SQLite file.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether SQLite is selected.</returns>
    private static bool IsFile(FormValues values) => values[Adapter] is ProviderDialect dialect && dialect == ProviderDialect.Sqlite;

    /// <summary>Reports whether the form describes a database link.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether a link is selected.</returns>
    private static bool IsLink(FormValues values) => values[Adapter] is not ProviderDialect;

    /// <summary>Reports whether the form needs an address.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether a server or link is selected.</returns>
    private static bool IsRemote(FormValues values) => !IsFile(values);

    /// <summary>Reports whether the connection is saved.</summary>
    /// <param name="start">First values.</param>
    /// <param name="values">Form values.</param>
    /// <returns>Whether it needs a name.</returns>
    private static bool IsSaved(ConnectStart start, FormValues values) => IsServer(values) && (start.OnlySaves || values.Flag(Saves));

    /// <summary>Reports whether the seldom changed settings are visible.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether the user wants to see them.</returns>
    private static bool ShowsMore(FormValues values) => IsServer(values) && values.Flag(More);

    /// <summary>Reports whether the certificate of the server is checked with authorities that the user can choose.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>Whether the authority file applies.</returns>
    private static bool HasAuthority(FormValues values) =>
        values.Choice<ServerEncryption>(Encryption) is ServerEncryption.Verified && !IsSqlServer(values);

    /// <summary>Checks the port.</summary>
    /// <param name="values">Form values.</param>
    /// <returns>The problem, or null.</returns>
    private static string? CheckPort(FormValues values) =>
        values.Number(Port) is { } port && port == decimal.Truncate(port) && port is > 0 and <= ushort.MaxValue ? null : $"Enter a port from 1 to {ushort.MaxValue}.";
}
