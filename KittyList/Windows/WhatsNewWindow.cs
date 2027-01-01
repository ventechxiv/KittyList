using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using KittyList.Core;

namespace KittyList.Windows;

/// <summary>Opens once after an update with what changed. "/kitty changelog" shows every version.</summary>
public sealed class WhatsNewWindow : Window
{
    private readonly Configuration config;
    private readonly List<ReleaseNotesEntry> all = ReleaseNotes.LoadEmbedded();
    private List<ReleaseNotesEntry> shown = [];
    private bool unfold;
    private ImRaii.ColorDisposable? colours;
    private ImRaii.StyleDisposable? shapes;

    public WhatsNewWindow(Configuration config) : base("What's new in KittyList###KittyListWhatsNew")
    {
        this.config = config;
        this.Size = new Vector2(500, 460);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 260), MaximumSize = new Vector2(1600, 1600) };
    }

    public void ShowAll()
    {
        this.shown = this.all;
        this.IsOpen = true;
        this.unfold = true;
    }

    public override void OnOpen() => this.unfold = true;

    public void ShowIfUpdated(Version current)
    {
        var lastSeen = Version.TryParse(this.config.LastSeenChangelog, out var v) ? v : null;
        var fresh = ReleaseNotes.NewSince(this.all, lastSeen, current);
        if (fresh.Count > 0)
        {
            this.shown = fresh;
            this.IsOpen = true;
        }

        if (lastSeen != null && lastSeen >= current) return;
        this.config.LastSeenChangelog = current.ToString();
        this.config.Save();
    }

    public override void PreDraw()
    {
        if (this.unfold) ImGui.SetNextWindowCollapsed(false);
        this.unfold = false;
        this.colours = Theme.Of(this.config.Theme).PushColors();
        this.shapes = Theme.PushShapes(ImGuiHelpers.GlobalScale);
    }

    public override void PostDraw()
    {
        this.shapes?.Dispose();
        this.colours?.Dispose();
    }

    public override void Draw()
    {
        using var padding = Theme.PushPadding(ImGuiHelpers.GlobalScale);
        var footer = (34 * ImGuiHelpers.GlobalScale) + ImGui.GetStyle().ItemSpacing.Y;
        using (var notes = ImRaii.Child("notes", new Vector2(0, -footer)))
        {
            if (notes.Success)
            {
                foreach (var entry in this.shown)
                {
                    ImGui.Text(entry.Date == null ? $"Version {entry.Version}" : $"Version {entry.Version}, {entry.Date}");
                    ImGui.Separator();
                    foreach (var line in entry.Lines)
                    {
                        var bullet = line.StartsWith("- ");
                        if (bullet) ImGui.Bullet();
                        ImGui.TextWrapped(bullet ? line[2..] : line);
                    }

                    ImGui.Spacing();
                }
            }
        }

        if (ImGui.Button("Purrfect!", new Vector2(110, 34) * ImGuiHelpers.GlobalScale)) this.IsOpen = false;
        ImGui.SameLine();
        ImGui.TextDisabled("/kitty changelog opens this again");
    }
}
