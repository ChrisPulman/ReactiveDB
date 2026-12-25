// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Edits SQL. Only the visible lines are prepared and drawn, so the cost does not depend on the length of the text.</summary>
internal sealed partial class CodeEditor : Control, IDisposable
{
    /// <summary>Width of the caret.</summary>
    internal const double CaretWidth = 2;

    /// <summary>Space between the line numbers and the text.</summary>
    internal const double TextMargin = 10;

    /// <summary>Digits reserved for line numbers.</summary>
    private const int MinimumDigits = 2;

    /// <summary>Lines and columns kept visible around the caret.</summary>
    private const int VisibleMargin = 2;

    /// <summary>Identifies the text size.</summary>
    private static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<CodeEditor>();

    /// <summary>Time that the caret stays visible or hidden.</summary>
    private static readonly TimeSpan BlinkTime = TimeSpan.FromMilliseconds(530);

    /// <summary>Subscriptions to the text.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Lets the caret blink.</summary>
    private readonly DispatcherTimer _blink = new() { Interval = BlinkTime };

    /// <summary>Font of the present size, or null until it is needed.</summary>
    private CodeFont? _font;

    /// <summary>Scroll position.</summary>
    private Vector _offset;

    /// <summary>Longest line of the present version, or null until it is needed.</summary>
    private int? _longest;

    /// <summary>Horizontal position that the caret returns to while it moves through shorter lines, or null.</summary>
    private double? _column;

    /// <summary>Initializes static members of the <see cref="CodeEditor"/> class.</summary>
    static CodeEditor()
    {
        AffectsRender<CodeEditor>(IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<CodeEditor>(true);
        ClipToBoundsProperty.OverrideDefaultValue<CodeEditor>(true);
        CursorProperty.OverrideDefaultValue<CodeEditor>(new(StandardCursorType.Ibeam));
    }

    /// <summary>Initializes a new instance of the <see cref="CodeEditor"/> class.</summary>
    /// <param name="syntax">Language of the text.</param>
    private CodeEditor(CodeSyntax syntax)
    {
        Syntax = syntax;
        States = new(Buffer.Text, syntax);
    }

    /// <summary>Gets the text.</summary>
    internal CodeBuffer Buffer { get; } = new();

    /// <summary>Gets the language of the text.</summary>
    internal CodeSyntax Syntax { get; }

    /// <summary>Gets the state at the start of each line.</summary>
    internal CodeStates States { get; }

    /// <summary>Gets the colors.</summary>
    internal CodeColors Colors { get; } = CodeColors.Create();

    /// <summary>Gets notifications that the extent, viewport or position changed.</summary>
    internal Signal<Vector> Scrolled { get; } = new();

    /// <summary>Gets typed text after it was inserted.</summary>
    internal Signal<string> Typed { get; } = new();

    /// <summary>Gets requests to change the text size by a number of steps.</summary>
    internal Signal<int> Zoomed { get; } = new();

    /// <summary>Gets or sets the function that handles a key before the editor does.</summary>
    internal Func<KeyEventArgs, bool>? KeyFilter { get; set; }

    /// <summary>Gets or sets the function that creates the context menu.</summary>
    internal Func<IReadOnlyList<Control>>? Menu { get; set; }

    /// <summary>Gets or sets the place of an error, or null.</summary>
    internal CodeRange? Error
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the statement that a command would run, or null.</summary>
    internal CodeRange? Active
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the part that is running or ran last, or null.</summary>
    internal CodeRange? Ran
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets the found places in order.</summary>
    internal IReadOnlyList<CodeRange> Matches
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    /// <summary>Gets the text size.</summary>
    internal double TextSize => GetValue(FontSizeProperty);

    /// <summary>Gets the font of the present size.</summary>
    internal CodeFont Font => _font ??= new(new(Build.Monospace), TextSize);

    /// <summary>Gets the width of the area with line numbers.</summary>
    internal double Gutter => (Math.Max(MinimumDigits, Buffer.Text.Count.ToString(CultureInfo.InvariantCulture).Length) * Font.Cell) + TextMargin + TextMargin;

    /// <summary>Gets the size of the whole text.</summary>
    internal Size Extent => new(Math.Max((_longest ??= Longest()) * Font.Cell, Painter.Widest) + TextMargin + (VisibleMargin * Font.Cell), Buffer.Text.Count * Font.LineHeight);

    /// <summary>Gets the size of the visible text.</summary>
    internal Size Viewport => new(Math.Max(0, Bounds.Width - Gutter), Math.Max(0, Bounds.Height));

    /// <summary>Gets the first and last visible line.</summary>
    internal (int First, int Last) VisibleLines =>
        ((int)(_offset.Y / Font.LineHeight), Math.Min(Buffer.Text.Count - 1, (int)((_offset.Y + Bounds.Height) / Font.LineHeight)));

    /// <summary>Gets the text that is still being composed.</summary>
    internal string Preedit => Input.Preedit;

    /// <summary>Gets the area of the caret in this control.</summary>
    internal Rect CaretArea => new(X(Buffer.Caret) + Painter.PreeditWidth, Top(Buffer.Caret.Line), CaretWidth, Font.LineHeight);

    /// <summary>Gets a value indicating whether the blinking caret is visible now.</summary>
    internal bool IsCaretVisible { get; private set; }

    /// <summary>Gets or sets the scroll position, limited to the extent.</summary>
    internal Vector Offset
    {
        get => _offset;
        set
        {
            var limited = new Vector(Math.Clamp(value.X, 0, Math.Max(0, Extent.Width - Viewport.Width)), Math.Clamp(value.Y, 0, Math.Max(0, Extent.Height - Viewport.Height)));
            if (limited == _offset)
            {
                return;
            }

            _offset = limited;
            Refresh();
        }
    }

    /// <summary>Gets the object that draws the text.</summary>
    private CodePainter Painter => field ??= new(this);

    /// <summary>Gets the object that receives text while it is composed.</summary>
    private CodeInputClient Input => field ??= new(this);

    /// <inheritdoc/>
    public void Dispose()
    {
        _blink.Stop();
        _subscriptions.Dispose();
        Painter.Dispose();
        Buffer.Dispose();
        Scrolled.Dispose();
        Typed.Dispose();
        Zoomed.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public override void Render(DrawingContext context) => Painter.Draw(context);

    /// <summary>Creates an editor whose colors follow the theme.</summary>
    /// <param name="syntax">Language of the text.</param>
    /// <returns>The editor.</returns>
    internal static CodeEditor Create(CodeSyntax syntax)
    {
        var editor = new CodeEditor(syntax);
        _ = Build.Paint(editor, FontSizeProperty, TextSizes.Editor);
        editor.Colors.Follow(editor, editor.OnColorsChanged);
        _ = editor.Buffer.Changed.Subscribe(editor.OnChanged).DisposeWith(editor._subscriptions);
        _ = editor.Buffer.Moved.Subscribe(_ => editor.OnMoved()).DisposeWith(editor._subscriptions);
        editor._blink.Tick += (_, _) => editor.Blink();
        editor.TextInputMethodClientRequested += (_, e) => e.Client = editor.Input;
        editor.AddHandler(ContextRequestedEvent, editor.OnContextRequested);
        return editor;
    }

    /// <summary>Shows the caret at once and starts to blink again.</summary>
    internal void ShowCaret()
    {
        _blink.Stop();
        IsCaretVisible = IsFocused;
        if (IsFocused)
        {
            _blink.Start();
        }

        InvalidateVisual();
    }

    /// <summary>Gets the top edge of a line.</summary>
    /// <param name="line">Line.</param>
    /// <returns>Position in the control.</returns>
    internal double Top(int line) => (line * Font.LineHeight) - _offset.Y;

    /// <summary>Gets the left edge of a character.</summary>
    /// <param name="position">Place of the character.</param>
    /// <returns>Position in the control.</returns>
    internal double X(CodePosition position) => Gutter - _offset.X + Painter.Line(position.Line).Left(position.Column);

    /// <summary>Finds the place that is nearest to a point.</summary>
    /// <param name="point">Position in the control.</param>
    /// <returns>The place.</returns>
    internal CodePosition PositionAt(Point point)
    {
        var line = Math.Clamp((int)Math.Floor((point.Y + _offset.Y) / Font.LineHeight), 0, Buffer.Text.Count - 1);
        return new(line, Painter.Line(line).Column(point.X - Gutter + _offset.X));
    }

    /// <summary>Moves the caret.</summary>
    /// <param name="position">New place.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    internal void Move(CodePosition position, bool extend)
    {
        Buffer.Selection = new(extend ? Buffer.Selection.Anchor : position, position);
        Reveal();
    }

    /// <summary>Moves the caret to other lines and keeps its horizontal position.</summary>
    /// <param name="lines">Number of lines, negative to move up.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    internal void MoveLines(int lines, bool extend)
    {
        var caret = Buffer.Caret;
        var x = _column ?? Painter.Line(caret.Line).Left(caret.Column);
        var line = Math.Clamp(caret.Line + lines, 0, Buffer.Text.Count - 1);
        var position = line == caret.Line && lines != 0 ? EndOf(line, lines > 0) : new(line, Painter.Line(line).Column(x));
        Move(position, extend);
        _column = x;

        CodePosition EndOf(int last, bool isEnd) => new(last, isEnd ? Buffer.Text[last].Length : 0);
    }

    /// <summary>Selects text and scrolls it into view.</summary>
    /// <param name="range">Text to select.</param>
    internal void Select(CodeRange range)
    {
        Buffer.Selection = range;
        Reveal();
    }

    /// <summary>Scrolls the caret into view. A distant line is shown in the middle.</summary>
    internal void Reveal()
    {
        var caret = Buffer.Caret;
        var height = Font.LineHeight;
        var top = caret.Line * height;
        var y = _offset.Y;
        if (top < y || top + height > y + Viewport.Height)
        {
            var isNear = top > y - (VisibleMargin * height) && top < y + Viewport.Height + (VisibleMargin * height);
            var nearest = top < y ? top : top + height - Viewport.Height;
            y = isNear ? nearest : top - ((Viewport.Height - height) / (1 + 1));
        }

        var left = Painter.Line(caret.Line).Left(caret.Column);
        var margin = VisibleMargin * Font.Cell;
        var x = Math.Max(Math.Min(_offset.X, Math.Max(0, left - margin)), left + margin + TextMargin - Viewport.Width);
        Offset = new(x, y);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationPeer OnCreateAutomationPeer() => new CodeEditorPeer(this);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontSizeProperty)
        {
            Painter.Clear();
            _font = null;
            var line = change.GetOldValue<double>() is > 0 and var old ? _offset.Y / old : 0;
            _offset = new(_offset.X, line * TextSize);
            Limit();
        }
        else if (change.Property == BoundsProperty)
        {
            Limit();
        }
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        ShowCaret();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _blink.Stop();
        IsCaretVisible = false;
        InvalidateVisual();
    }

    /// <summary>Hides or shows the caret.</summary>
    private void Blink()
    {
        IsCaretVisible = !IsCaretVisible;
        InvalidateVisual();
    }

    /// <summary>Measures the longest line.</summary>
    /// <returns>Number of characters.</returns>
    private int Longest()
    {
        var result = 0;
        for (var line = 0; line < Buffer.Text.Count; line++)
        {
            result = Math.Max(result, Buffer.Text[line].Length);
        }

        return result;
    }

    /// <summary>Follows a change of the text.</summary>
    /// <param name="splice">Replaced lines.</param>
    private void OnChanged(CodeSplice splice)
    {
        States.Change(splice);
        _longest = null;
        Painter.ForgetWidth();
        Report();
        Error = null;
        Ran = null;
        InvalidateVisual();
    }

    /// <summary>Follows a move of the caret.</summary>
    private void OnMoved()
    {
        _column = null;
        ShowCaret();
        Input.Follow();
        Limit();
    }

    /// <summary>Prepares the lines again with other colors.</summary>
    private void OnColorsChanged()
    {
        Painter.Clear();
        InvalidateVisual();
    }

    /// <summary>Limits the scroll position to a changed extent.</summary>
    private void Limit()
    {
        var before = _offset;
        Offset = before;
        if (before == _offset)
        {
            Refresh();
        }
    }

    /// <summary>Draws the editor again and tells scroll bars about its position.</summary>
    private void Refresh()
    {
        // A closed view can still be resized until the window removes it.
        if (Scrolled.IsDisposed)
        {
            return;
        }

        Scrolled.OnNext(_offset);
        InvalidateVisual();
    }
}
