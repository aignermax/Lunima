using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace CAP.Avalonia.ViewModels.Process.CutAway.Rows;

/// <summary>
/// Keeps a collection of notifying row view models in step with the editor's DTO collection. The
/// DTO collection stays the single source of truth for saving and row ownership; the rows only
/// add change notification. Rows are reused by model reference, so an add or remove elsewhere
/// does not replace the row a user is typing into.
/// </summary>
/// <typeparam name="TModel">The DTO type.</typeparam>
/// <typeparam name="TRow">The row view model type.</typeparam>
public sealed class ObservableRowMirror<TModel, TRow>
    where TModel : class
    where TRow : class, INotifyPropertyChanged
{
    private readonly ObservableCollection<TModel> _source;
    private readonly Func<TModel, TRow> _createRow;
    private readonly Dictionary<TModel, TRow> _rowsByModel = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the mirror and fills it from <paramref name="source"/>.</summary>
    public ObservableRowMirror(ObservableCollection<TModel> source, Func<TModel, TRow> createRow)
    {
        _source = source;
        _createRow = createRow;
        _source.CollectionChanged += OnSourceChanged;
        Sync();
    }

    /// <summary>The notifying rows, in the order of the source collection.</summary>
    public ObservableCollection<TRow> Rows { get; } = new();

    /// <summary>Raised after a row was added, removed or edited.</summary>
    public event EventHandler? Changed;

    /// <summary>Returns the row that edits <paramref name="model"/>, or null when it is not in the source.</summary>
    public TRow? RowFor(TModel model) => _rowsByModel.TryGetValue(model, out var row) ? row : null;

    private void OnSourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Sync();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Sync()
    {
        var keep = new HashSet<TModel>(_source, ReferenceEqualityComparer.Instance);
        foreach (var stale in new List<TModel>(_rowsByModel.Keys))
        {
            if (keep.Contains(stale))
                continue;
            _rowsByModel[stale].PropertyChanged -= OnRowChanged;
            _rowsByModel.Remove(stale);
        }

        Rows.Clear();
        foreach (var model in _source)
            Rows.Add(GetOrCreate(model));
    }

    private TRow GetOrCreate(TModel model)
    {
        if (_rowsByModel.TryGetValue(model, out var existing))
            return existing;
        var row = _createRow(model);
        row.PropertyChanged += OnRowChanged;
        _rowsByModel[model] = row;
        return row;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
