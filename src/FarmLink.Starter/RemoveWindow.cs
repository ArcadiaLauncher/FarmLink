using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Says what goes and what stays, and removes FarmLink after one click.</summary>
internal sealed class RemoveWindow : WoodWindow
{
    private readonly WoodButton remove, keep;
    private readonly WoodCheck list;
    private readonly bool hasPrograms = StreamSetup.IsInstalled || StreamSetup.IsTest;
    private bool isWorking;

    public RemoveWindow(int unit) : base(unit, "Remove FarmLink", 284, 172)
    {
        this.AccessibleDescription = "This takes FarmLink, its icons and its settings off this PC. Your farms stay as they are.";
        this.list = new(unit) { Text = "Show me Windows' list to remove them too", Font = this.Letters, Bounds = new(12 * unit, 118 * unit, 236 * unit, 17 * unit), Visible = this.hasPrograms };
        this.Controls.Add(this.list);
        this.remove = this.AddButton("Remove", 124, 143, 60, this.Remove);
        this.keep = this.AddButton("Keep FarmLink", 188, 143, 84, this.Close);
        this.CancelButton = this.keep;
        this.ActiveControl = this.keep;
    }

    private async void Remove()
    {
        this.isWorking = true;
        this.remove.Enabled = this.keep.Enabled = this.list.Enabled = false;
        this.Text = "Removing FarmLink. One moment...";
        try
        {
            if (await Removal.Run() is { } left)
            {
                MessageBox.Show(this, "FarmLink is removed. Your farms are still here." + (left.Length == 0 ? "" : $"\n\nThese files aren't FarmLink's or are still in use, so they stayed:\n{string.Join("\n", left.Length > 6 ? left.Take(5).Append("...") : left)}\n\nin {AppDomain.CurrentDomain.BaseDirectory}"),
                    App.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (this.list.Checked)
                    Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose();
                Removal.DeleteMyself();
                this.isWorking = false;
                this.DialogResult = DialogResult.OK;
                this.Close();
                return;
            }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        this.isWorking = false;
        this.remove.Enabled = this.keep.Enabled = this.list.Enabled = true;
        this.Text = "Remove FarmLink";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        e.Cancel |= this.isWorking && e.CloseReason == CloseReason.UserClosing;
    }

    protected override void Draw(Graphics page)
    {
        this.Write(page, "This takes FarmLink off this PC:", 12, 13, isBold: true);
        string[] parts = ["- the mod, this app and its icons", "- the touch controls for phones", "- its settings in Sunshine and in the firewall", "- the settings of your friend's game"];
        for (int i = 0; i < parts.Length; i++)
            this.Write(page, parts[i], 14, 28 + i * 14);
        this.Write(page, "Your farms stay as they are.", 12, 87, isBold: true);
        if (this.hasPrograms)
            this.Write(page, "Sunshine and ViGEmBus are programs of their own.", 12, 104);
    }
}
