using System;
using System.Globalization;
using CAP.Avalonia.ViewModels.Process.CutAway.Rows;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Editing;

/// <summary>Why a typed value was refused.</summary>
public enum ProcessValueError
{
    /// <summary>The value was accepted.</summary>
    None,
    /// <summary>The text is not a number.</summary>
    NotANumber,
    /// <summary>The value must be declared.</summary>
    Required,
    /// <summary>The value is below the allowed range.</summary>
    TooSmall,
    /// <summary>The value is above the allowed range.</summary>
    TooLarge,
}

/// <summary>The allowed range of a value right now, including limits set by related values.</summary>
/// <param name="Min">Smallest allowed value.</param>
/// <param name="Max">Largest allowed value.</param>
public readonly record struct ProcessValueRange(double Min, double Max)
{
    /// <summary>Returns <paramref name="value"/> limited to the range.</summary>
    public double Clamp(double value) => Math.Clamp(value, Min, Math.Max(Min, Max));
}

/// <summary>
/// The single place where the process editor changes a value. Typed values outside the allowed
/// range are refused with a reason; dragged values are clamped to it. Related values limit each
/// other: a width never drops below the fab minimum width, and the tightest bend never exceeds the
/// recommended one. Every finished change is recorded for undo.
/// </summary>
public sealed class ProcessValueEditor
{
    private readonly IProcessLevelValues _process;
    private ProcessValueRef? _dragRef;
    private double? _dragStart;

    /// <summary>Creates the editor for <paramref name="process"/>'s process-wide values.</summary>
    public ProcessValueEditor(IProcessLevelValues process, ProcessEditHistory history)
    {
        _process = process;
        History = history;
    }

    /// <summary>The undo and redo stacks.</summary>
    public ProcessEditHistory History { get; }

    /// <summary>The value being dragged, or null.</summary>
    public ProcessValueRef? DragRef => _dragRef;

    /// <summary>True while a drag is in progress.</summary>
    public bool IsDragging => _dragRef != null;

    /// <summary>Raised after any value changed, during a drag on every move.</summary>
    public event EventHandler? ValueChanged;

    /// <summary>Returns the current value; null when it is not declared.</summary>
    public double? Get(ProcessValueRef value) => value.Field switch
    {
        ProcessValueField.CoreThicknessNm => _process.CoreThicknessNm,
        ProcessValueField.ThicknessToleranceNm => _process.ThicknessToleranceNm,
        ProcessValueField.WidthToleranceNm => _process.WidthToleranceNm,
        ProcessValueField.MinSpacingUm => _process.MinWaveguideSpacingUm,
        ProcessValueField.WidthUm => Row(value).WidthUm,
        ProcessValueField.MinWidthUm => Row(value).MinWidthUm,
        ProcessValueField.MinRadiusUm => Row(value).MinRadiusUm,
        ProcessValueField.RecommendedRadiusUm => Row(value).RecommendedRadiusUm,
        ProcessValueField.BandOffsetUm => Band(value).Model.OffsetUm,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    /// <summary>Returns the range <paramref name="value"/> may take, given the related values.</summary>
    public ProcessValueRange RangeOf(ProcessValueRef value)
    {
        var spec = ProcessValueSpecs.Of(value.Field);
        return value.Field switch
        {
            ProcessValueField.WidthUm => new(Math.Max(spec.Min, Row(value).MinWidthUm ?? spec.Min), spec.Max),
            ProcessValueField.MinWidthUm => new(spec.Min, Row(value).WidthUm),
            ProcessValueField.MinRadiusUm => new(spec.Min,
                Row(value).RecommendedRadiusUm > 0 ? Row(value).RecommendedRadiusUm : spec.Max),
            ProcessValueField.RecommendedRadiusUm => new(Row(value).MinRadiusUm, spec.Max),
            _ => new(spec.Min, spec.Max),
        };
    }

    /// <summary>
    /// Parses and applies a typed value. Empty text clears an optional value. Returns the reason
    /// when the text is refused; the value then stays unchanged.
    /// </summary>
    public ProcessValueError TrySetText(ProcessValueRef value, string? text)
    {
        var spec = ProcessValueSpecs.Of(value.Field);
        if (string.IsNullOrWhiteSpace(text))
            return spec.IsOptional ? Commit(value, null) : ProcessValueError.Required;
        if (!TryParse(text, out var parsed))
            return ProcessValueError.NotANumber;
        var range = RangeOf(value);
        if (parsed < range.Min)
            return ProcessValueError.TooSmall;
        return parsed > range.Max ? ProcessValueError.TooLarge : Commit(value, parsed);
    }

    /// <summary>Starts dragging <paramref name="value"/>; ends any drag still in progress first.</summary>
    public void BeginDrag(ProcessValueRef value)
    {
        EndDrag();
        _dragRef = value;
        _dragStart = Get(value);
    }

    /// <summary>Moves the dragged value to <paramref name="raw"/>, snapped and clamped. Returns the value applied.</summary>
    public double DragTo(double raw, bool fine)
    {
        if (_dragRef == null)
            throw new InvalidOperationException("No drag in progress.");
        var applied = RangeOf(_dragRef).Clamp(ProcessValueSpecs.Of(_dragRef.Field).Snap(raw, fine));
        Apply(_dragRef, applied);
        return applied;
    }

    /// <summary>Finishes the drag and records it as one undoable edit.</summary>
    public void EndDrag()
    {
        if (_dragRef == null)
            return;
        History.Record(new ProcessEditEntry(_dragRef, _dragStart, Get(_dragRef)));
        _dragRef = null;
    }

    /// <summary>Abandons the drag and restores the value it started from.</summary>
    public void CancelDrag()
    {
        if (_dragRef == null)
            return;
        Apply(_dragRef, _dragStart);
        _dragRef = null;
    }

    /// <summary>Takes back the latest edit.</summary>
    public void Undo()
    {
        if (History.TakeUndo() is { } entry)
            Apply(entry.Ref, entry.Before);
    }

    /// <summary>Repeats the latest undone edit.</summary>
    public void Redo()
    {
        if (History.TakeRedo() is { } entry)
            Apply(entry.Ref, entry.After);
    }

    /// <summary>Formats <paramref name="value"/> in its display format, culture-invariant.</summary>
    public static string Format(ProcessValueField field, double? value) =>
        value?.ToString(ProcessValueSpecs.Of(field).Format, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Parses a number culture-invariantly, accepting a comma as decimal separator.</summary>
    public static bool TryParse(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);

    private ProcessValueError Commit(ProcessValueRef value, double? next)
    {
        var before = Get(value);
        Apply(value, next);
        History.Record(new ProcessEditEntry(value, before, next));
        return ProcessValueError.None;
    }

    private void Apply(ProcessValueRef value, double? next)
    {
        switch (value.Field)
        {
            case ProcessValueField.CoreThicknessNm: _process.CoreThicknessNm = next; break;
            case ProcessValueField.ThicknessToleranceNm: _process.ThicknessToleranceNm = next; break;
            case ProcessValueField.WidthToleranceNm: _process.WidthToleranceNm = next; break;
            case ProcessValueField.MinSpacingUm: _process.MinWaveguideSpacingUm = next; break;
            case ProcessValueField.WidthUm: Row(value).WidthUm = next ?? Row(value).WidthUm; break;
            case ProcessValueField.MinWidthUm: Row(value).MinWidthUm = next; break;
            case ProcessValueField.MinRadiusUm: Row(value).MinRadiusUm = next ?? 0; break;
            case ProcessValueField.RecommendedRadiusUm: Row(value).RecommendedRadiusUm = next ?? 0; break;
            case ProcessValueField.BandOffsetUm: Band(value).OffsetText = Format(value.Field, next); break;
        }
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private static ProcessXsectionRowViewModel Row(ProcessValueRef value) =>
        value.Target as ProcessXsectionRowViewModel
        ?? throw new ArgumentException($"{value.Field} needs a cross-section row.", nameof(value));

    private static ProcessCompanionLayerRowViewModel Band(ProcessValueRef value) =>
        value.Target as ProcessCompanionLayerRowViewModel
        ?? throw new ArgumentException($"{value.Field} needs a band row.", nameof(value));
}
