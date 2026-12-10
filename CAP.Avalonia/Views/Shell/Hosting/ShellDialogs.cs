using Avalonia.Controls;
using Avalonia.VisualTree;

namespace CAP.Avalonia.Views.Shell.Hosting;

/// <summary>Lets dialog content close whichever frame hosts it, a window or an in-page frame.</summary>
public static class ShellDialogs
{
    /// <summary>Closes the dialog that hosts <paramref name="content"/>; does nothing when it is not shown.</summary>
    public static void Close(Control content)
    {
        if (content.FindAncestorOfType<InPageWindowFrame>(includeSelf: true) is { } frame)
        {
            frame.Close();
            return;
        }
        if (TopLevel.GetTopLevel(content) is Window window)
            window.Close();
    }
}
