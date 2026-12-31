// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Shell;

/// <summary>Options for a shell invocation.</summary>
internal sealed class ShellOptions
{
    /// <summary>Gets the database path.</summary>
    internal string Path { get; private set; } = ":memory:";

    /// <summary>Gets the optional SQL text.</summary>
    internal string? Sql { get; private set; }

    /// <summary>Gets the optional initialization file.</summary>
    internal string? Init { get; private set; }

    /// <summary>Gets the optional diagnostic bundle destination.</summary>
    internal string? Diagnostics { get; private set; }

    /// <summary>Gets the only folder that SQL file transfer may use, or null when transfer is refused.</summary>
    internal string? TransferFolder { get; private set; }

    /// <summary>Gets whether initialization is disabled.</summary>
    internal bool NoInit { get; private set; }

    /// <summary>Gets whether the database is read-only.</summary>
    internal bool ReadOnly { get; private set; }

    /// <summary>Gets whether help was requested.</summary>
    internal bool Help { get; private set; }

    /// <summary>Gets whether the version was requested.</summary>
    internal bool Version { get; private set; }

    /// <summary>Gets whether script execution stops on error.</summary>
    internal bool Bail { get; private set; }

    /// <summary>Gets the result formatting options.</summary>
    internal ShellRenderOptions Render { get; private set; } = new();

    /// <summary>Gets the explicitly permitted environment snapshot.</summary>
    internal Dictionary<string, string?> Environment { get; } =
#if NET11_0_OR_GREATER
        [with(StringComparer.OrdinalIgnoreCase)];
#else
        new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Parses shell switches and positional arguments.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <exception cref="ArgumentException">An argument is invalid, missing, or not allowlisted.</exception>
    internal void Parse(IReadOnlyList<string> args)
    {
        var positional = 0;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (ParseFlag(arg))
            {
                continue;
            }

            ParseValueOrPosition(args, ref i, ref positional);
        }
    }

    /// <summary>Reads the next option value.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="index">Index of the option, advanced to its value.</param>
    /// <returns>The option value.</returns>
    /// <exception cref="ArgumentException">The option has no value.</exception>
    private static string Value(IReadOnlyList<string> args, ref int index)
    {
        index++;
        return index < args.Count ? args[index] : throw new ArgumentException("Missing option value.");
    }

    /// <summary>Parses switches that do not take a value.</summary>
    /// <param name="arg">The current argument.</param>
    /// <returns>Whether the argument was a recognized flag.</returns>
    private bool ParseFlag(string arg)
    {
        switch (arg)
        {
            case "-help":
            {
                Help = true;
                return true;
            }

            case "-version":
            {
                Version = true;
                return true;
            }

            case "-readonly":
            {
                ReadOnly = true;
                return true;
            }

            case "-no-init":
            {
                NoInit = true;
                return true;
            }

            case "-bail":
            {
                Bail = true;
                return true;
            }

            default:
            {
                return ParseRenderFlag(arg);
            }
        }
    }

    /// <summary>Parses switches that select output formatting.</summary>
    /// <param name="arg">The current argument.</param>
    /// <returns>Whether the argument was a rendering flag.</returns>
    private bool ParseRenderFlag(string arg)
    {
        switch (arg)
        {
            case "-csv":
            {
                Render = Render with { Mode = "csv" };
                return true;
            }

            case "-json":
            {
                Render = Render with { Mode = "json" };
                return true;
            }

            case "-header":
            {
                Render = Render with { Headers = true };
                return true;
            }

            case "-noheader":
            {
                Render = Render with { Headers = false };
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Parses value switches and positional arguments.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="index">The current argument index.</param>
    /// <param name="positional">The number of positional arguments already parsed.</param>
    /// <exception cref="ArgumentException">An argument is invalid, missing, or not allowlisted.</exception>
    private void ParseValueOrPosition(IReadOnlyList<string> args, ref int index, ref int positional)
    {
        var arg = args[index];
        switch (arg)
        {
            case "-init":
            {
                Init = Value(args, ref index);
                break;
            }

            case "-diagnostics":
            {
                Diagnostics = Value(args, ref index);
                break;
            }

            case "-separator":
            {
                Render = Render with { Separator = Value(args, ref index) };
                break;
            }

            case "-nullvalue":
            {
                Render = Render with { NullValue = Value(args, ref index) };
                break;
            }

            case "-allow-env":
            {
                AllowEnvironment(Value(args, ref index));
                break;
            }

            case "-allow-files":
            {
                AllowFiles(Value(args, ref index));
                break;
            }

            default:
            {
                ParsePosition(arg, ref positional);
                break;
            }
        }
    }

    /// <summary>Allows SQL file transfer inside one existing folder. The full path is fixed now, so later changes of the working directory have no effect.</summary>
    /// <param name="folder">Folder name.</param>
    /// <exception cref="ArgumentException">The folder is missing, is a file-system root or was already set.</exception>
    private void AllowFiles(string folder)
    {
        if (TransferFolder is not null)
        {
            throw new ArgumentException("Only one -allow-files folder can be set.");
        }

        try
        {
            TransferFolder = new Database { FileTransferRoot = folder }.FileTransferRoot;
        }
        catch (DirectoryNotFoundException error)
        {
            throw new ArgumentException(error.Message, error);
        }
    }

    /// <summary>Captures one allowlisted environment variable.</summary>
    /// <param name="name">Variable name.</param>
    /// <exception cref="ArgumentException">The name is not allowlisted.</exception>
    private void AllowEnvironment(string name)
    {
        if (!SqlShellEnvironment.IsAllowed(name))
        {
            throw new ArgumentException("Environment variable is not allowlisted.");
        }

        Environment[name] = System.Environment.GetEnvironmentVariable(name);
    }

    /// <summary>Parses the database path or SQL positional argument.</summary>
    /// <param name="arg">Positional argument.</param>
    /// <param name="positional">The number of positional arguments already parsed.</param>
    /// <exception cref="ArgumentException">The argument is an unknown switch or an excess positional argument.</exception>
    private void ParsePosition(string arg, ref int positional)
    {
        if (arg.StartsWith('-') || positional > 1)
        {
            throw new ArgumentException($"Invalid argument: {arg}");
        }

        if (positional == 0)
        {
            Path = arg;
        }
        else
        {
            Sql = arg;
        }

        positional++;
    }
}
