using CAP.Avalonia.Commands;
using CAP_Core.DesignText;

namespace CAP.Avalonia.ViewModels.DesignText;

/// <summary>Outcome of one design-text apply.</summary>
/// <param name="Applied">True when the edit is on the canvas and is one entry in the history.</param>
/// <param name="Error">The exception a step threw (everything was rolled back), or null.</param>
/// <param name="Problems">Why the resulting layout was refused (everything was rolled back).</param>
internal sealed record DesignTextTransactionOutcome(bool Applied, Exception? Error, IReadOnlyList<DesignTextDiagnostic> Problems);

/// <summary>
/// Runs the planned steps as one history entry, all or nothing: a step that throws, or a final
/// layout the check refuses, undoes the steps already executed in reverse and leaves nothing on
/// the undo stack. <see cref="CompositeCommand"/> stays unchanged for its other callers.
/// </summary>
internal static class DesignTextTransaction
{
    /// <summary>Executes <paramref name="steps"/> through <paramref name="commands"/>.</summary>
    /// <param name="commands">The design history.</param>
    /// <param name="description">Undo-history label.</param>
    /// <param name="steps">The commands, in execution order.</param>
    /// <param name="checkResult">Checks the design after the first execution; any problem rolls back.</param>
    public static DesignTextTransactionOutcome Run(CommandManager commands, string description,
        IReadOnlyList<IUndoableCommand> steps, Func<IReadOnlyList<DesignTextDiagnostic>> checkResult)
    {
        try
        {
            commands.ExecuteCommand(new AllOrNothingCommand(description, steps, checkResult));
            return new DesignTextTransactionOutcome(true, null, Array.Empty<DesignTextDiagnostic>());
        }
        catch (RolledBackException rolledBack)
        {
            return new DesignTextTransactionOutcome(false, rolledBack.InnerException, rolledBack.Problems);
        }
    }

    private sealed class RolledBackException(Exception? cause, IReadOnlyList<DesignTextDiagnostic> problems)
        : Exception("The design-text edit was rolled back.", cause)
    {
        public IReadOnlyList<DesignTextDiagnostic> Problems { get; } = problems;
    }

    private sealed class AllOrNothingCommand(string description, IReadOnlyList<IUndoableCommand> steps,
        Func<IReadOnlyList<DesignTextDiagnostic>> checkResult) : IUndoableCommand
    {
        private bool _checked;

        public string Description => description;

        public void Execute()
        {
            for (var done = 0; done < steps.Count; done++)
            {
                try
                {
                    steps[done].Execute();
                }
                catch (Exception ex)
                {
                    UndoFirst(done);
                    throw new RolledBackException(ex, Array.Empty<DesignTextDiagnostic>());
                }
            }
            if (_checked)
                return;
            var problems = checkResult();
            if (problems.Count > 0)
            {
                UndoFirst(steps.Count);
                throw new RolledBackException(null, problems);
            }
            _checked = true;
        }

        public void Undo() => UndoFirst(steps.Count);

        private void UndoFirst(int count)
        {
            for (var i = count - 1; i >= 0; i--)
                steps[i].Undo();
        }
    }
}
