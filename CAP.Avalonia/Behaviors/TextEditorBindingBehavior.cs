using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Data;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;

namespace CAP.Avalonia.Behaviors;

/// <summary>
/// Attached behavior that gives AvaloniaEdit's <see cref="TextEditor"/> a two-way
/// bindable text property and installs TextMate syntax highlighting (Python unless
/// <see cref="GrammarExtensionProperty"/> says otherwise) with a dark theme.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TextEditor.Text"/> is a plain CLR property, not a styled property, so
/// <c>Text="{Binding ...}"</c> does not bind two-way. This behavior bridges the gap by
/// syncing <see cref="TextEditor.Document"/>.Text with the bound <see cref="BoundTextProperty"/>
/// in both directions, guarding against re-entrancy per editor instance.
/// </para>
/// <para>
/// Usage in XAML:
/// <code>
/// &lt;AvaloniaEdit:TextEditor behaviors:TextEditorBindingBehavior.BoundText="{Binding Code, Mode=TwoWay}"/&gt;
/// </code>
/// </para>
/// <para>
/// Grammar/theme installation is wrapped in a try/catch so a failure (missing grammar,
/// runtime issue) degrades gracefully to a plain, still-editable editor.
/// </para>
/// </remarks>
public static class TextEditorBindingBehavior
{
    /// <summary>Per-editor sync state, keyed by the editor instance.</summary>
    private sealed class EditorState
    {
        public bool UpdatingFromProperty;
        public bool UpdatingFromEditor;
        public bool Highlighted;
        public AvaloniaEdit.TextMate.TextMate.Installation? Installation;
        public RegistryOptions? Registry;
    }

    // Weak keys: an editor that is never attached, or that a TabControl detaches and re-attaches
    // when the user switches tabs, keeps its state without the table keeping its window alive.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextEditor, EditorState> States = new();

    /// <summary>
    /// Two-way bindable text content for a <see cref="TextEditor"/>.
    /// </summary>
    public static readonly AttachedProperty<string?> BoundTextProperty =
        AvaloniaProperty.RegisterAttached<TextEditor, string?>(
            "BoundText",
            typeof(TextEditorBindingBehavior),
            defaultValue: null,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// File extension whose TextMate grammar colours the editor (".py" by default, ".yaml" for
    /// the design text).
    /// </summary>
    public static readonly AttachedProperty<string> GrammarExtensionProperty =
        AvaloniaProperty.RegisterAttached<TextEditor, string>(
            "GrammarExtension", typeof(TextEditorBindingBehavior), defaultValue: ".py");

    /// <summary>Gets the grammar file extension.</summary>
    public static string GetGrammarExtension(AvaloniaObject element) => element.GetValue(GrammarExtensionProperty);

    /// <summary>Sets the grammar file extension.</summary>
    public static void SetGrammarExtension(AvaloniaObject element, string value) => element.SetValue(GrammarExtensionProperty, value);

    /// <summary>Gets the bound text of a <see cref="TextEditor"/>.</summary>
    public static string? GetBoundText(AvaloniaObject element) => element.GetValue(BoundTextProperty);

    /// <summary>Sets the bound text of a <see cref="TextEditor"/>.</summary>
    public static void SetBoundText(AvaloniaObject element, string? value) => element.SetValue(BoundTextProperty, value);

    static TextEditorBindingBehavior()
    {
        BoundTextProperty.Changed.AddClassHandler<TextEditor>(OnBoundTextChanged);
        GrammarExtensionProperty.Changed.AddClassHandler<TextEditor>((editor, _) =>
        {
            if (States.TryGetValue(editor, out var state))
                ApplyGrammar(editor, state);
        });
    }

    private static void OnBoundTextChanged(TextEditor editor, AvaloniaPropertyChangedEventArgs e)
    {
        if (!States.TryGetValue(editor, out var state))
        {
            state = new EditorState();
            States.AddOrUpdate(editor, state);
            editor.TextChanged += (_, _) => OnEditorTextChanged(editor, state);
            InstallPythonHighlighting(editor, state);
        }

        // Ignore the echo from our own editor→property write.
        if (state.UpdatingFromEditor)
            return;

        var newText = e.NewValue as string ?? string.Empty;
        if (editor.Document?.Text == newText)
            return;

        state.UpdatingFromProperty = true;
        try
        {
            // Keep the caret near where it was: a regenerated document is mostly the same text.
            var caret = editor.CaretOffset;
            editor.Document!.Text = newText;
            editor.CaretOffset = Math.Min(caret, editor.Document.TextLength);
        }
        finally
        {
            state.UpdatingFromProperty = false;
        }
    }

    private static void OnEditorTextChanged(TextEditor editor, EditorState state)
    {
        // Ignore the echo from our own property→editor write.
        if (state.UpdatingFromProperty)
            return;

        state.UpdatingFromEditor = true;
        try
        {
            SetBoundText(editor, editor.Document?.Text ?? string.Empty);
        }
        finally
        {
            state.UpdatingFromEditor = false;
        }
    }

    /// <summary>
    /// Installs the TextMate Python grammar with a dark theme. Any failure is swallowed so
    /// the editor remains usable as a plain text editor.
    /// </summary>
    private static void InstallPythonHighlighting(TextEditor editor, EditorState state)
    {
        if (state.Highlighted)
            return;

        try
        {
            state.Registry = new RegistryOptions(ThemeName.DarkPlus);
            state.Installation = editor.InstallTextMate(state.Registry);
            state.Highlighted = true;
            ApplyGrammar(editor, state);
        }
        catch (Exception)
        {
            // Grammar/theme init failed — fall back to plain editing.
            state.Highlighted = false;
        }
    }

    private static void ApplyGrammar(TextEditor editor, EditorState state)
    {
        if (state.Installation is not { } textMate || state.Registry is not { } registry)
            return;
        try
        {
            var scope = registry.GetScopeByExtension(GetGrammarExtension(editor));
            if (!string.IsNullOrEmpty(scope))
                textMate.SetGrammar(scope);
        }
        catch (Exception)
        {
            // Unknown grammar: keep the current colouring.
        }
    }
}
