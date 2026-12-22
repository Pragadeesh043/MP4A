using System.Runtime.InteropServices;
using System.Windows.Automation;
using Microsoft.UI.Xaml;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace Soundroom;

public sealed partial class MainWindow
{
    private TaskbarPlayerWidget? taskbarWidget;

    private async Task<bool> ToggleTaskbarWidgetAsync()
    {
        if (taskbarWidget is not null)
        {
            CloseTaskbarWidget();
            return false;
        }
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            throw new InvalidOperationException("The experimental taskbar widget requires Windows 11.");

        var widget = new TaskbarPlayerWidget(this);
        try
        {
            await widget.OpenAsync();
            if (!ready)
            {
                widget.Dispose();
                return false;
            }
            taskbarWidget = widget;
            return true;
        }
        catch
        {
            widget.Dispose();
            throw;
        }
    }

    private void CloseTaskbarWidget()
    {
        taskbarWidget?.Dispose();
        taskbarWidget = null;
    }

    private sealed class TaskbarPlayerWidget : IDisposable
    {
        private readonly MainWindow owner;
        private static readonly Drawing.Color Ink = Drawing.Color.White;

        private static Drawing2D.GraphicsPath Rounded(Drawing.Rectangle bounds, int radius)
        {
            var path = new Drawing2D.GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (diameter < 2)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class WidgetPanel : Forms.Form
        {
            public WidgetPanel() => DoubleBuffered = true;

            protected override bool ShowWithoutActivation => true;

            protected override Forms.CreateParams CreateParams
            {
                get
                {
                    var parameters = base.CreateParams;
                    parameters.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                    return parameters;
                }
            }
        }

        private sealed class CoverTile : Forms.PictureBox
        {
            protected override void OnPaint(Forms.PaintEventArgs e)
            {
                e.Graphics.Clear(Drawing.Color.Black);
                e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                using var tile = Rounded(ClientRectangle, Height / 5);
                using var background = new Drawing.SolidBrush(Drawing.Color.FromArgb(24, 24, 24));
                e.Graphics.FillPath(background, tile);
                if (Image is { } cover)
                {
                    var saved = e.Graphics.Save();
                    e.Graphics.SetClip(tile, Drawing2D.CombineMode.Intersect);
                    e.Graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
                    float scale = Math.Max((float)Width / cover.Width, (float)Height / cover.Height);
                    float width = Width / scale, height = Height / scale;
                    e.Graphics.DrawImage(cover, ClientRectangle,
                        (cover.Width - width) / 2, (cover.Height - height) / 2,
                        width, height, Drawing.GraphicsUnit.Pixel);
                    e.Graphics.Restore(saved);
                }
            }
        }

        private sealed class TransportButton(int direction) : Forms.Button
        {
            private bool paused;

            public void SetPlaying(bool playing)
            {
                if (paused == playing)
                    return;
                paused = playing;
                AccessibleName = playing ? "Pause" : "Play";
                Invalidate();
            }

            protected override void OnPaint(Forms.PaintEventArgs e)
            {
                e.Graphics.Clear(Drawing.Color.Black);
                e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                int size = Math.Min(Width, Height) - 2;
                bool primary = direction == 0;
                float unit = Math.Max(1, size / 19f);
                float x = Width / 2f, y = Height / 2f;
                using var brush = new Drawing.SolidBrush(Enabled ? Ink : Drawing.Color.FromArgb(110, 110, 110));
                if (primary && paused)
                {
                    e.Graphics.FillRectangle(brush, x - 3.5f * unit, y - 4 * unit, 2.5f * unit, 8 * unit);
                    e.Graphics.FillRectangle(brush, x + unit, y - 4 * unit, 2.5f * unit, 8 * unit);
                }
                else
                {
                    int sign = direction < 0 ? -1 : 1;
                    e.Graphics.FillPolygon(brush, [
                        new Drawing.PointF(x - 3 * sign * unit, y - 4 * unit),
                        new Drawing.PointF(x - 3 * sign * unit, y + 4 * unit),
                        new Drawing.PointF(x + 4 * sign * unit, y)]);
                    if (!primary)
                        e.Graphics.FillRectangle(brush, x + (sign > 0 ? 4 : -6) * unit, y - 4 * unit, 1.6f * unit, 8 * unit);
                }
                if (Focused && ShowFocusCues)
                    Forms.ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
            }
        }

        private readonly Forms.Form panel = new WidgetPanel
        {
            Text = "MP4A Taskbar Widget", FormBorderStyle = Forms.FormBorderStyle.None, ShowInTaskbar = false,
            BackColor = Drawing.Color.Black, ForeColor = Drawing.Color.White,
            AutoScaleMode = Forms.AutoScaleMode.None, TopMost = true
        };
        private readonly Forms.PictureBox artwork = new CoverTile { BackColor = Drawing.Color.Black };
        private readonly TransportButton previous, play, next;
        private readonly Forms.ToolTip tooltips = new();
        private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
        private IntPtr taskbar;
        private string? trackKey;
        private bool checkingPlacement;
        private Drawing.Size layoutSize;
        private int tick;

        public TaskbarPlayerWidget(MainWindow owner)
        {
            this.owner = owner;
            previous = Button(-1, "Previous", () => owner.MoveAsync(-1));
            play = Button(0, "Play", () => owner.playbackRequested
                ? owner.PausePlaybackAsync() : owner.ResumePlaybackAsync());
            next = Button(1, "Next", () => owner.MoveAsync(1));
            panel.Controls.AddRange([artwork, previous, play, next]);
            timer.Tick += async (_, _) => await RefreshAsync();
        }

        private TransportButton Button(int direction, string name, Func<Task> action)
        {
            var button = new TransportButton(direction) { AccessibleName = name, FlatStyle = Forms.FlatStyle.Flat,
                BackColor = Drawing.Color.Black, Cursor = Forms.Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            tooltips.SetToolTip(button, name);
            button.Click += async (_, _) => await owner.RunUiAction(name, action);
            return button;
        }

        public async Task OpenAsync()
        {
            taskbar = FindWindow("Shell_TrayWnd", null);
            var slot = taskbar == IntPtr.Zero ? null : await Task.Run(FindSlot);
            if (slot is not { Hidden: false } || !Position(slot.Value))
                throw new InvalidOperationException("There is no available space on the left side of the taskbar.");
            timer.Start();
            await RefreshAsync();
        }

        private readonly record struct Slot(int Left, int Top, int Width, int Height, int Dpi, bool Hidden = false);

        private Slot? FindSlot()
        {
            if (!GetWindowRect(taskbar, out var bar) || bar.Right - bar.Left < 500 || bar.Bottom - bar.Top is < 28 or > 110)
                return null;
            var screen = Forms.Screen.FromHandle(taskbar).Bounds;
            int height = bar.Bottom - bar.Top;
            if (bar.Top >= screen.Bottom - 4 || bar.Bottom <= screen.Top + 4)
            {
                return new Slot(0, 0, 0, 0, 96, Hidden: true);
            }
            int dpi = (int)GetDpiForWindow(taskbar);
            int Scale(int units) => units * Math.Max(96, dpi) / 96;
            int width = Scale(144);
            int left = bar.Left + Scale(6);
            var elements = AutomationElement.FromHandle(taskbar).FindAll(TreeScope.Descendants,
                new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
            if (elements.Count == 0)
                return null;
            var occupied = elements.Cast<AutomationElement>()
                .Where(element => element.Current.ProcessId != Environment.ProcessId)
                .Select(element => element.Current.BoundingRectangle)
                .Where(rect => !rect.IsEmpty && rect.Width > 0 && rect.Right > bar.Left &&
                    rect.Left < bar.Right && rect.Top < bar.Bottom && rect.Bottom > bar.Top)
                .OrderBy(rect => rect.Left);
            foreach (var rect in occupied)
            {
                if (rect.Left - left >= width + Scale(6))
                    break;
                left = Math.Max(left, (int)Math.Ceiling(rect.Right) + Scale(6));
            }
            if (left + width > (bar.Left + bar.Right) / 2)
                return null;
            return new Slot(left, bar.Top, width, height, dpi);
        }

        private bool Position(Slot slot)
        {
            if (slot.Hidden)
            {
                panel.Hide();
                return true;
            }
            int Scale(int units) => units * Math.Max(96, slot.Dpi) / 96;
            int width = slot.Width;
            int inset = Scale(2);
            int top = slot.Top + inset;
            int height = slot.Height - 2 * inset;
            // Explorer can draw its taskbar surface above foreign child windows.
            // Keep the widget in a top-level window confined to the verified slot.
            if (!panel.Visible)
            {
                panel.StartPosition = Forms.FormStartPosition.Manual;
                panel.SetBounds(slot.Left, top, width, height);
                panel.Show();
            }
            if (!SetWindowPos(panel.Handle, new IntPtr(-1), slot.Left, top, width, height, 0x0010 | 0x0040))
                return false;
            if (layoutSize == panel.ClientSize)
                return true;
            layoutSize = panel.ClientSize;
            using var outline = Rounded(panel.ClientRectangle, height / 3);
            var oldRegion = panel.Region;
            panel.Region = new Drawing.Region(outline);
            oldRegion?.Dispose();
            int size = Math.Min(height - Scale(8), Scale(34));
            int buttonSize = Math.Min(height - Scale(4), Scale(30));
            int gap = Scale(5);
            int artworkLeft = (width - size - gap - 3 * buttonSize) / 2;
            artwork.SetBounds(artworkLeft, (height - size) / 2, size, size);
            int buttonsX = artwork.Right + gap;
            int buttonTop = (height - buttonSize) / 2;
            previous.SetBounds(buttonsX, buttonTop, buttonSize, buttonSize);
            play.SetBounds(buttonsX + buttonSize, buttonTop, buttonSize, buttonSize);
            next.SetBounds(buttonsX + 2 * buttonSize, buttonTop, buttonSize, buttonSize);
            return true;
        }

        private async Task RefreshAsync()
        {
            try
            {
                if (++tick % 3 == 0 && !checkingPlacement)
                {
                    checkingPlacement = true;
                    var slot = IsWindow(taskbar) ? await Task.Run(FindSlot) : null;
                    checkingPlacement = false;
                    if (panel.IsDisposed)
                        return;
                    if (slot is null || !Position(slot.Value))
                    {
                        owner.status = "Taskbar widget closed because its taskbar space is unavailable.";
                        owner.CloseTaskbarWidget();
                        return;
                    }
                }
                var selected = owner.track;
                if (trackKey != selected?.Key)
                {
                    trackKey = selected?.Key;
                    artwork.Image?.Dispose();
                    artwork.Image = null;
                    if (selected is not null)
                        _ = owner.RunUiAction("Loading widget artwork", () => LoadArtworkAsync(selected));
                }
                bool loaded = selected is not null;
                previous.Enabled = play.Enabled = loaded;
                next.Enabled = owner.NextAvailability() ?? (loaded || owner.webQueued.Length > 0);
                play.SetPlaying(owner.playbackRequested);
            }
            catch (Exception error)
            {
                if (panel.IsDisposed)
                    return;
                owner.ShowError("Updating taskbar widget", error);
                owner.CloseTaskbarWidget();
            }
        }

        private async Task LoadArtworkAsync(Track selected)
        {
            var (_, bytes) = await owner.PrepareCoverAsync(selected);
            if (panel.IsDisposed || trackKey != selected.Key || bytes.Length == 0)
                return;
            using var stream = new MemoryStream(bytes);
            using var image = Drawing.Image.FromStream(stream);
            artwork.Image?.Dispose();
            artwork.Image = new Drawing.Bitmap(image);
        }

        public void Dispose()
        {
            timer.Stop();
            artwork.Image?.Dispose();
            tooltips.Dispose();
            panel.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string name, string? caption);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
