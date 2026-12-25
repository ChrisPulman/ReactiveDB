// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Shows a complete value: text, a JSON document, bytes or a picture. The value can be changed, loaded from a file and saved to one.</summary>
internal sealed class ValueDialog
{
    /// <summary>Height of the text.</summary>
    private const double TextHeight = 260;

    /// <summary>Largest height of a picture.</summary>
    private const double PictureHeight = 220;

    /// <summary>Largest pictures that are decoded, in bytes.</summary>
    private const int PictureBytes = 32 * 1024 * 1024;

    /// <summary>Largest file that is loaded, in bytes.</summary>
    private const long LargestFile = 256L * 1024 * 1024;

    /// <summary>Characters that are shown. A text box needs many seconds to arrange more.</summary>
    private const int ShownCharacters = 100_000;

    /// <summary>Bytes shown as hexadecimal digits.</summary>
    private const int ShownBytes = 4096;

    /// <summary>Bytes on each line.</summary>
    private const int LineBytes = 16;

    /// <summary>First printable character.</summary>
    private const byte FirstPrintable = 0x20;

    /// <summary>First character after the printable ones.</summary>
    private const byte AfterPrintable = 0x7F;

    /// <summary>UTF-8 that refuses other bytes instead of replacing them.</summary>
    private static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>Application that shows the dialog.</summary>
    private readonly AppShell _shell;

    /// <summary>Cell of the value.</summary>
    private readonly ValuePlace _place;

    /// <summary>Text of the value, or the digits of its bytes.</summary>
    private readonly TextBox _text = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = TextHeight, VerticalContentAlignment = VerticalAlignment.Top };

    /// <summary>Size of the value.</summary>
    private readonly TextBlock _size = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Picture stored in the bytes.</summary>
    private readonly Image _picture = new() { IsVisible = false, MaxHeight = PictureHeight, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>Bytes of the value, or null for text.</summary>
    private byte[]? _bytes;

    /// <summary>Complete text when only its beginning is shown, or null.</summary>
    private string? _whole;

    /// <summary>Whether the bytes come from a file that was loaded here.</summary>
    private bool _isLoaded;

    /// <summary>Whether the value was missing and nothing was entered yet.</summary>
    private bool _isMissing;

    /// <summary>Action of the latest button. Its result is what went wrong, or null.</summary>
    private Task<string?> _working = Task.FromResult<string?>(null);

    /// <summary>Initializes a new instance of the <see cref="ValueDialog"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="place">Cell of the value.</param>
    private ValueDialog(AppShell shell, ValuePlace place)
    {
        _shell = shell;
        _place = place;
    }

    /// <summary>Gets a value indicating whether the value consists of bytes.</summary>
    private bool IsBinary => _bytes is not null || _place.Format.Kind is ValueKind.Binary;

    /// <summary>Gets the complete text.</summary>
    private string Text => _whole ?? _text.Text ?? string.Empty;

    /// <summary>Shows a value and hands over a changed one.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="place">Cell of the value.</param>
    /// <param name="value">Value, or null.</param>
    /// <param name="text">Text to edit, or to show when the value is not text.</param>
    /// <param name="accept">Receives the text, the bytes or null.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(AppShell shell, ValuePlace place, object? value, string text, Action<object?> accept)
    {
        var dialog = new ValueDialog(shell, place) { _bytes = BytesOf(value), _isMissing = value is null };
        try
        {
            await dialog.RunAsync(text, accept);
        }
        finally
        {
            (dialog._picture.Source as Bitmap)?.Dispose();
        }
    }

    /// <summary>Reads a text file.</summary>
    /// <param name="path">File in UTF-8, or in another Unicode encoding with its mark.</param>
    /// <returns>The text.</returns>
    /// <exception cref="InputException">The file has another encoding, so that characters would be lost.</exception>
    internal static async Task<string> ReadTextAsync(string path)
    {
        try
        {
            return await Task.Run(() => File.ReadAllTextAsync(path, Strict));
        }
        catch (DecoderFallbackException)
        {
            throw new InputException("The file is not UTF-8 text. Save it as UTF-8 in the program that wrote it and load it again.");
        }
    }

    /// <summary>Gets the bytes of a value.</summary>
    /// <param name="value">Value, in the type that its source uses.</param>
    /// <returns>The bytes, or null when the value has none.</returns>
    private static byte[]? BytesOf(object? value) => value switch
    {
        byte[] bytes => bytes,
        Blob blob => blob.Bytes.ToArray(),
        _ => null,
    };

    /// <summary>Writes bytes as hexadecimal digits and characters.</summary>
    /// <param name="bytes">Bytes.</param>
    /// <returns>Lines with an offset, digits and characters.</returns>
    private static string Dump(byte[] bytes)
    {
        var text = new StringBuilder();
        for (var start = 0; start < Math.Min(bytes.Length, ShownBytes); start += LineBytes)
        {
            var line = bytes.AsSpan(start, Math.Min(LineBytes, bytes.Length - start));
            _ = text.Append(start.ToString("X8", CultureInfo.InvariantCulture)).Append("  ");
            for (var index = 0; index < LineBytes; index++)
            {
                _ = index < line.Length ? text.Append(line[index].ToString("X2", CultureInfo.InvariantCulture)).Append(' ') : text.Append(' ', "00 ".Length);
            }

            _ = text.Append(' ');
            foreach (var value in line)
            {
                _ = text.Append(value is >= FirstPrintable and < AfterPrintable ? (char)value : '.');
            }

            _ = text.AppendLine();
        }

        return bytes.Length > ShownBytes ? text.Append($"… and {StatusText.Size(bytes.Length - ShownBytes)} more").ToString() : text.ToString();
    }

    /// <summary>Indents a JSON document.</summary>
    /// <param name="text">Document.</param>
    /// <returns>The same document on several lines.</returns>
    /// <exception cref="JsonException">The text is not a JSON document.</exception>
    private static string Indent(string text)
    {
        using var document = JsonDocument.Parse(text);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new() { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            document.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>Runs the dialog.</summary>
    /// <param name="text">Text to edit.</param>
    /// <param name="accept">Receives the changed value.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task RunAsync(string text, Action<object?> accept)
    {
        var editable = _place.Refusal is null;
        var buttons = CreateButtons(editable);
        _text.FontFamily = _place.Format.Kind is ValueKind.Text ? FontFamily.Default : Build.Monospace;
        AutomationProperties.SetName(_text, _place.Name);
        var parts = new StackPanel { Spacing = Build.Gap };
        if (_place.Refusal is { } refusal)
        {
            parts.Children.Add(Build.Text(refusal, Palette.Muted));
        }

        parts.Children.AddRange([buttons, _picture, _text, _size]);
        _text.TextChanged += (_, _) => Measure();
        if (IsBinary)
        {
            await ShowBytesAsync();
        }
        else
        {
            _text.PlaceholderText = _isMissing ? "null" : string.Empty;
            ShowText(text);
        }

        var options = new DialogOptions { IsWide = true, Start = () => _ = _text.Focus() };
        if (!editable)
        {
            _ = await _shell.Dialogs.ShowAsync(_place.Name, parts, null, null, options);
            return;
        }

        _ = await _shell.Dialogs.ShowAsync(_place.Name, parts, "Use this value", (_, token) => AcceptAsync(accept, text, token), options);
    }

    /// <summary>Checks the value and hands it over. A file that is still being chosen or read becomes the value first.</summary>
    /// <param name="accept">Receives the changed value.</param>
    /// <param name="before">Text before it was edited.</param>
    /// <param name="cancellationToken">Stops waiting for the file.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InputException">The text is not a value of the column, or the file could not be read.</exception>
    private async Task AcceptAsync(Action<object?> accept, string before, CancellationToken cancellationToken)
    {
        if (!_working.IsCompleted && await _working.WaitAsync(cancellationToken) is { } problem)
        {
            throw new InputException(problem);
        }

        if (IsBinary)
        {
            if (_isLoaded)
            {
                accept(_bytes);
            }

            return;
        }

        var text = Text;
        if (text.Length == 0 && _isMissing)
        {
            return;
        }

        // SQLite can store values that do not fit the type of the column, and closing the window must not require another one.
        if (text.Length != 0 && text != before && await Task.Run(() => ValueParser.Parse(text, _place.Format).Error) is { } error)
        {
            throw new InputException(error);
        }

        accept(text);
    }

    /// <summary>Shows a text, or the beginning of a very long one, which cannot be changed here.</summary>
    /// <param name="text">Complete text.</param>
    private void ShowText(string text)
    {
        _whole = text.Length > ShownCharacters ? text : null;
        _text.IsReadOnly = _place.Refusal is not null || _whole is not null;
        _text.Text = _whole is null ? text : text[..ShownCharacters];
        Measure();
    }

    /// <summary>Creates the buttons above the value.</summary>
    /// <param name="editable">Whether the value can be changed.</param>
    /// <returns>The row of buttons.</returns>
    private WrapPanel CreateButtons(bool editable)
    {
        var buttons = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        if (editable)
        {
            buttons.Children.Add(Build.Action("Load from file…", "Replace the value with the content of a file", () => Start(LoadAsync)));
        }

        buttons.Children.Add(Build.Action("Save to file…", "Write the value to a file", () => Start(SaveAsync)));
        if (_place.Format.Kind is ValueKind.Json or ValueKind.Nested)
        {
            buttons.Children.Add(Build.Action("Indent", "Write the document on several lines", () => Start(IndentAsync)));
        }

        return buttons;
    }

    /// <summary>Starts an action of a button as soon as the one before has ended.</summary>
    /// <param name="action">Action.</param>
    private void Start(Func<Task> action) => _working = TryAsync(_working, action);

    /// <summary>Runs an action and explains its failure below the value.</summary>
    /// <param name="earlier">Action to wait for.</param>
    /// <param name="action">Action.</param>
    /// <returns>What went wrong, or null.</returns>
    private async Task<string?> TryAsync(Task<string?> earlier, Func<Task> action)
    {
        _ = await Task.WhenAny(earlier);
        try
        {
            await action();
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InputException)
        {
            _size.Text = error is JsonException ? "This is not a JSON document." : ErrorText.For(error);
            return _size.Text;
        }
    }

    /// <summary>Indents the document in the input.</summary>
    /// <returns>Completion.</returns>
    /// <exception cref="InputException">The document was changed meanwhile.</exception>
    private async Task IndentAsync()
    {
        var text = Text;
        var indented = await Task.Run(() => Indent(text));
        ShowText(Text == text ? indented : throw new InputException("The text was changed meanwhile. Indent it again."));
    }

    /// <summary>Locks the text while a file is read, because the file replaces everything that is typed meanwhile.</summary>
    /// <typeparam name="T">Kind of content.</typeparam>
    /// <param name="reading">Content of the file.</param>
    /// <returns>The content.</returns>
    private async Task<T> LockAsync<T>(Task<T> reading)
    {
        var isLocked = _text.IsReadOnly;
        (_text.IsReadOnly, _size.Text) = (true, "Reading the file. The value can be changed again when it is here.");
        try
        {
            return await reading;
        }
        finally
        {
            _text.IsReadOnly = isLocked;
        }
    }

    /// <summary>Replaces the value with the content of a file.</summary>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="InputException">The file is too large.</exception>
    private async Task LoadAsync()
    {
        if (await _shell.Files.OpenAsync($"Load {_place.Name} from a file", []) is not { } path)
        {
            return;
        }

        if (new FileInfo(path).Length > LargestFile)
        {
            throw new InputException($"The file is larger than {StatusText.Size(LargestFile)}. A cell is not the right place for it.");
        }

        if (!IsBinary)
        {
            ShowText(await LockAsync(ReadTextAsync(path)));
            return;
        }

        _bytes = await LockAsync(Task.Run(() => File.ReadAllBytesAsync(path)));
        _isLoaded = true;
        await ShowBytesAsync();
    }

    /// <summary>Writes the value to a file.</summary>
    /// <returns>Completion of the file.</returns>
    /// <exception cref="InputException">There is no value.</exception>
    private async Task SaveAsync()
    {
        if (IsBinary ? _bytes is null : _isMissing && Text.Length == 0)
        {
            throw new InputException("This cell has no value to save.");
        }

        (string Name, string Extension) type = _place.Format.Kind switch
        {
            ValueKind.Binary => ("Binary file", ".bin"),
            ValueKind.Json or ValueKind.Nested => ("JSON document", ".json"),
            _ => ("Text file", ".txt"),
        };
        if (await _shell.Files.SaveAsync($"Save {_place.Name} to a file", _place.Name, type) is not { } path)
        {
            return;
        }

        var text = Text;
        var bytes = IsBinary ? _bytes ?? [] : await Task.Run(() => Encoding.UTF8.GetBytes(text));
        _ = await Task.Run(() => AtomicFile.WriteIfChangedAsync(path, bytes, CancellationToken.None));
        _size.Text = $"Saved {StatusText.Size(bytes.Length)} to {path}.";
    }

    /// <summary>Shows bytes, and the picture that they contain.</summary>
    /// <returns>Completion of the picture.</returns>
    private async Task ShowBytesAsync()
    {
        var bytes = _bytes ?? [];
        _text.IsReadOnly = true;
        _text.TextWrapping = TextWrapping.NoWrap;
        _text.PlaceholderText = _bytes is null ? "null" : "No bytes";
        _text.Text = Dump(bytes);
        _size.Text = _bytes is null ? "No value" : StatusText.Size(bytes.Length);
        var before = _picture.Source as Bitmap;
        _picture.Source = bytes.Length is 0 or > PictureBytes ? null : await Task.Run(() => Decode(bytes));
        _picture.IsVisible = _picture.Source is not null;
        before?.Dispose();

        static Bitmap? Decode(byte[] bytes)
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                return new(stream);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or IOException)
            {
                // Most values are not pictures.
                return null;
            }
        }
    }

    /// <summary>Counts the characters of the text.</summary>
    private void Measure()
    {
        if (IsBinary)
        {
            return;
        }

        var size = StatusText.Count(Text.Length, "character");
        _size.Text = _whole is null
            ? size
            : $"{size}. This window shows the first {ShownCharacters:N0} and cannot change them. To change the text, save it to a file, edit the file and load it again.";
    }
}
