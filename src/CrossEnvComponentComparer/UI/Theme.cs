using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Colours, fonts and small helpers shared by the tool's controls.</summary>
    internal static class Theme
    {
        public static readonly Color OkBack = ColorTranslator.FromHtml("#DFF6DD");
        public static readonly Color OkFore = ColorTranslator.FromHtml("#0B6A0B");
        public static readonly Color WarnBack = ColorTranslator.FromHtml("#FFF4CE");
        public static readonly Color WarnFore = ColorTranslator.FromHtml("#7A5A00");
        public static readonly Color BadBack = ColorTranslator.FromHtml("#FDE7E9");
        public static readonly Color BadFore = ColorTranslator.FromHtml("#A4262C");
        public static readonly Color MutedBack = ColorTranslator.FromHtml("#F3F2F1");
        public static readonly Color MutedFore = ColorTranslator.FromHtml("#505050");
        public static readonly Color AddedBack = ColorTranslator.FromHtml("#E3F6E3");
        public static readonly Color RemovedBack = ColorTranslator.FromHtml("#FDE2E1");
        public static readonly Color ModifiedBack = ColorTranslator.FromHtml("#FFF4CE");
        public static readonly Color Accent = ColorTranslator.FromHtml("#1E4078");

        public static readonly Font Mono = new Font("Consolas", 9f);

        public static Color StateFore(ResultState state)
        {
            switch (state)
            {
                case ResultState.Found:
                    return SystemColors.WindowText;
                case ResultState.NotFound:
                case ResultState.Cancelled:
                    return MutedFore;
                default:
                    return BadFore;
            }
        }

        public static Color StateBack(ResultState state)
        {
            switch (state)
            {
                case ResultState.Found:
                    return SystemColors.Window;
                case ResultState.NotFound:
                case ResultState.Cancelled:
                    return MutedBack;
                default:
                    return BadBack;
            }
        }

        public static string StateGlyph(ResultState state)
        {
            switch (state)
            {
                case ResultState.Found:
                    return "●";
                case ResultState.NotFound:
                    return "○";
                case ResultState.Cancelled:
                    return "–";
                default:
                    return "✖";
            }
        }

        public static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(0, 8, 0, 2), Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold) };
        }

        public static Label Hint(string text)
        {
            return new Label { Text = text, AutoSize = true, ForeColor = MutedFore, Margin = new Padding(0, 2, 0, 4), MaximumSize = new Size(340, 0) };
        }

        public static ListView DetailsList(params (string title, int width)[] columns)
        {
            var list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                GridLines = false,
                ShowItemToolTips = true,
            };
            foreach (var (title, width) in columns)
            {
                list.Columns.Add(title, width);
            }

            EnableDoubleBuffer(list);
            return list;
        }

        public static void EnableDoubleBuffer(Control control)
        {
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(control, true, null);
        }

        /// <summary>Grey placeholder text in a TextBox (Windows cue banner).</summary>
        public static void SetCue(TextBox box, string cue)
        {
            void Apply() => SendMessage(box.Handle, 0x1501, (IntPtr)1, cue ?? string.Empty);
            if (box.IsHandleCreated)
            {
                Apply();
            }
            else
            {
                box.HandleCreated += (s, e) => Apply();
            }
        }

        public static void CopyListToClipboard(ListView list)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(string.Join("\t", list.Columns.Cast<ColumnHeader>().Select(c => c.Text)));
            foreach (ListViewItem item in list.Items)
            {
                sb.AppendLine(string.Join("\t", item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)));
            }

            if (sb.Length > 0)
            {
                Clipboard.SetText(sb.ToString());
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }
}
