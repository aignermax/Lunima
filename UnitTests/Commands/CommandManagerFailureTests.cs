using CAP.Avalonia.Commands;
using Shouldly;

namespace UnitTests.Commands;

public sealed class CommandManagerFailureTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedUndo_RetiresEntryNotifiesObserversAndAllowsEarlierUndo(bool journalFails)
    {
        var manager = new CommandManager();
        var earlier = new TestCommand("Earlier", false);
        var broken = new TestCommand("Broken crossing", !journalFails);
        var later = new TestCommand("Later", false);
        manager.ExecuteCommand(earlier);
        manager.ExecuteCommand(broken);
        manager.ExecuteCommand(later);
        manager.Undo();
        manager.Undoing += command =>
        {
            if (journalFails && ReferenceEquals(command, broken)) throw new KeyNotFoundException("stale wire id");
        };
        var retired = new List<IUndoableCommand>();
        var notifications = new List<string?>();
        var changed = false;
        manager.HistoryEntryRetired += retired.Add;
        manager.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        manager.StateChanged += (_, _) => changed = true;

        var failure = Should.Throw<UndoFailedException>(() => manager.Undo());

        failure.InnerException.ShouldBeOfType<KeyNotFoundException>();
        failure.Message.ShouldContain("earlier undo steps are still available");
        failure.Message.ShouldNotContain("stale wire id");
        retired.ShouldBe(new IUndoableCommand[] { broken, later });
        notifications.ShouldContain(nameof(CommandManager.UndoDescription));
        changed.ShouldBeTrue();
        manager.RedoCount.ShouldBe(0);
        manager.UndoDescription.ShouldBe("Earlier");
        manager.Undo().ShouldBeTrue();
        earlier.Undone.ShouldBeTrue();
    }

    private sealed class TestCommand(string description, bool fails) : IUndoableCommand
    {
        public string Description => description;
        public bool Undone { get; private set; }
        public void Execute() { }
        public void Undo()
        {
            if (fails) throw new KeyNotFoundException("stale wire id");
            Undone = true;
        }
    }
}
