using CAP.Avalonia.ViewModels.Canvas.Services;

namespace CAP.Avalonia.Commands.History;

internal sealed class HistoryScopeObserver : IDisposable
{
    private readonly CommandManager _commands;
    private Guid[] _path;
    internal GroupEditService Groups { get; }
    internal IReadOnlyList<Guid> Scope => Array.AsReadOnly(_path);

    internal HistoryScopeObserver(GroupEditService groups, CommandManager commands)
    {
        Groups = groups;
        _commands = commands;
        _path = Path();
        groups.EditStateChanged += Changed;
        groups.DocumentReset += Reset;
    }

    private Guid[] Path() => Groups.BreadcrumbPath.Select(g => g.Id).ToArray();

    private void Reset()
    {
        _path = Path();
        _commands.History.Clear();
    }

    private void Changed()
    {
        var next = Path();
        var common = 0;
        while (common < Math.Min(_path.Length, next.Length) && _path[common] == next[common]) common++;
        for (var i = _path.Length - 1; i >= common; i--)
            Record("leave_group", _path[i], _path.Take(i + 1).ToArray(), _path.Take(i).ToArray());
        for (var i = common; i < next.Length; i++)
            Record("enter_group", next[i], next.Take(i).ToArray(), next.Take(i + 1).ToArray());
        _path = next;
    }

    private void Record(string action, Guid id, Guid[] before, Guid[] after)
    {
        var entry = EditingHistory.Entry(action, "available", new(action, [id], []), before);
        _commands.History.Add(action, entry, _commands.UndoCount, _commands.RedoCount,
            Array.AsReadOnly(after));
    }

    public void Dispose()
    {
        Groups.EditStateChanged -= Changed;
        Groups.DocumentReset -= Reset;
    }
}
