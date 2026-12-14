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
        failure.RedoHistoryCleared.ShouldBeTrue();
        failure.Message.ShouldContain("redo history was cleared");
        retired.ShouldBe(new IUndoableCommand[] { broken, later });
        notifications.ShouldContain(nameof(CommandManager.UndoDescription));
        changed.ShouldBeTrue();
        manager.RedoCount.ShouldBe(0);
        manager.UndoDescription.ShouldBe("Earlier");
        manager.Undo().ShouldBeTrue();
        earlier.Undone.ShouldBeTrue();
    }

    [Fact]
    public void FailedUndo_WithoutRedoEntries_DoesNotClaimRedoHistoryWasCleared()
    {
        var manager = new CommandManager();
        manager.ExecuteCommand(new TestCommand("Broken crossing", true));

        var failure = Should.Throw<UndoFailedException>(() => manager.Undo());

        failure.RedoHistoryCleared.ShouldBeFalse();
        failure.Message.ShouldNotContain("redo history");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedRedo_RetiresEntryAndLaterRedoStepsAndKeepsUndoHistory(bool observerFails)
    {
        var manager = new CommandManager();
        var earlier = new TestCommand("Earlier", false);
        var broken = new TestCommand("Broken crossing", false);
        var later = new TestCommand("Later", false);
        manager.ExecuteCommand(earlier);
        manager.ExecuteCommand(broken);
        manager.ExecuteCommand(later);
        manager.Undo();
        manager.Undo();
        broken.FailsOnExecute = !observerFails;
        manager.Executing += command =>
        {
            if (observerFails && ReferenceEquals(command, broken)) throw new KeyNotFoundException("stale wire id");
        };
        var retired = new List<IUndoableCommand>();
        var notifications = new List<string?>();
        var changed = false;
        manager.HistoryEntryRetired += retired.Add;
        manager.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        manager.StateChanged += (_, _) => changed = true;

        var failure = Should.Throw<RedoFailedException>(() => manager.Redo());

        failure.InnerException.ShouldBeOfType<KeyNotFoundException>();
        failure.Description.ShouldBe("Broken crossing");
        failure.RedoHistoryCleared.ShouldBeTrue();
        failure.Message.ShouldContain("remaining redo steps were cleared");
        failure.Message.ShouldNotContain("stale wire id");
        retired.ShouldBe(new IUndoableCommand[] { broken, later });
        notifications.ShouldContain(nameof(CommandManager.RedoDescription));
        changed.ShouldBeTrue();
        manager.CanRedo.ShouldBeFalse();
        manager.UndoDescription.ShouldBe("Earlier");
        manager.Undo().ShouldBeTrue();
        earlier.Undone.ShouldBeTrue();
    }

    [Fact]
    public void FailedRedo_OfLastEntry_DoesNotClaimRedoStepsWereCleared()
    {
        var manager = new CommandManager();
        var broken = new TestCommand("Broken crossing", false);
        manager.ExecuteCommand(broken);
        manager.Undo();
        broken.FailsOnExecute = true;

        var failure = Should.Throw<RedoFailedException>(() => manager.Redo());

        failure.RedoHistoryCleared.ShouldBeFalse();
        failure.Message.ShouldNotContain("redo steps");
        manager.UndoCount.ShouldBe(0);
        manager.RedoCount.ShouldBe(0);
    }

    private sealed class TestCommand(string description, bool fails) : IUndoableCommand
    {
        public string Description => description;
        public bool Undone { get; private set; }
        public bool FailsOnExecute { get; set; }
        public void Execute()
        {
            if (FailsOnExecute) throw new KeyNotFoundException("stale wire id");
        }
        public void Undo()
        {
            if (fails) throw new KeyNotFoundException("stale wire id");
            Undone = true;
        }
    }
}
