using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DSPRE.ROMFiles;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Avalonia
{
    public sealed class UnreadableScriptsWindow : Window
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<(int File, long Offset)> Seen = new HashSet<(int, long)>();
        private static readonly List<ScriptFile.UnreadableCommand> Waiting = new List<ScriptFile.UnreadableCommand>();
        private readonly StackPanel _rows = new StackPanel { Spacing = 4, Margin = new Thickness(16, 0, 16, 8) };

        public static void Install()
        {
            ScriptFile.UnreadableCommandFound += Found;
            ProjectSession.ClearOnLoad(() =>
            {
                lock (Gate) { Seen.Clear(); Waiting.Clear(); }
                Dispatcher.UIThread.Post(() => Open()?.Close());
            });
        }

        private UnreadableScriptsWindow()
        {
            Width = 560;
            MinHeight = 180;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Button close = new Button { Content = "Close", MinWidth = 80, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
            close.Click += (_, _) => Close();
            ScrollViewer list = new ScrollViewer { Content = _rows, MaxHeight = 400 };
            Content = DialogSizing.Body(list, close, new TextBlock
            {
                Text = "DSPRE stopped at a command it doesn't know, so the rest of each file is missing from the script lists. Details are in the log.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16, 16, 16, 10),
            });
            DialogSizing.Grow(this, list);
        }

        private static UnreadableScriptsWindow Open()
            => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<UnreadableScriptsWindow>().FirstOrDefault();

        private static void Found(ScriptFile.UnreadableCommand command)
        {
            lock (Gate)
            {
                if (!Seen.Add((command.FileId, command.Offset))) return;
                Waiting.Add(command);
                if (Waiting.Count > 1) return;
            }
            Dispatcher.UIThread.Post(ShowWaiting, DispatcherPriority.Background);
        }

        private static void ShowWaiting()
        {
            List<ScriptFile.UnreadableCommand> found;
            lock (Gate)
            {
                found = new List<ScriptFile.UnreadableCommand>(Waiting);
                Waiting.Clear();
            }
            if (found.Count == 0) return;
            UnreadableScriptsWindow window = Open();
            bool isNew = window == null;
            window ??= new UnreadableScriptsWindow();
            foreach (ScriptFile.UnreadableCommand command in found) window._rows.Children.Add(Row(command));
            window.Title = "Unreadable script files (" + window._rows.Children.Count + ")";
            Window owner = OwnerWindow.Current ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (isNew && owner != null) window.Show(owner);
        }

        private static Control Row(ScriptFile.UnreadableCommand command)
        {
            string where = command.ScriptNumber > 0 ? ", script " + command.ScriptNumber
                : command.FunctionNumber > 0 ? ", function " + command.FunctionNumber : "";
            DockPanel row = new DockPanel();
            if (command.FileId >= 0)
            {
                Button open = new Button { Content = "Open in Script editor", Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
                open.Click += (_, _) => AvaloniaEditorLauncher.OpenScriptEditor(command.FileId, command.ScriptNumber);
                DockPanel.SetDock(open, Dock.Right);
                row.Children.Add(open);
            }
            row.Children.Add(new TextBlock
            {
                Text = $"Script file {command.FileId}{where}: command {command.CommandId} at 0x{command.Offset:X}",
                VerticalAlignment = VerticalAlignment.Center,
            });
            return row;
        }
    }
}
