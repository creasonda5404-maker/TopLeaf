using System;
using System.Drawing;
using System.Windows.Forms;

namespace TopLeaf.App
{
    /// <summary>Notification-area icon with the essentials. Uses the standard NotifyIcon API.</summary>
    internal sealed class Tray : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly ToolStripMenuItem _dnd, _hide;

        public Tray(Controller c)
        {
            _icon = new NotifyIcon { Text = "TopLeaf", Visible = false };
            try { _icon.Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch { _icon.Icon = SystemIcons.Application; }
            var menu = new ContextMenuStrip();
            menu.Items.Add("Settings…", null, (s, e) => c.OpenSettings());
            menu.Items.Add("Notifications", null, (s, e) => c.OpenNotificationCentre(null));
            _dnd = new ToolStripMenuItem("Do not disturb", null, (s, e) => c.SetDoNotDisturb(!c.Notes.DoNotDisturb));
            menu.Items.Add(_dnd);
            _hide = new ToolStripMenuItem("Hide the bars", null, (s, e) => c.SetHidden(!c.UserHidden));
            menu.Items.Add(_hide);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit TopLeaf", null, (s, e) => c.Exit());
            menu.Opening += (s, e) => { _dnd.Checked = c.Notes.DoNotDisturb; _hide.Text = c.UserHidden ? "Show the bars" : "Hide the bars"; };
            _icon.ContextMenuStrip = menu;
            _icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) c.OpenSettings(); };
        }

        public void Show() { _icon.Visible = true; }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
