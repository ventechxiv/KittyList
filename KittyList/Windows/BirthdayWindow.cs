using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using KittyList.Core;

namespace KittyList.Windows;

/// <summary>A little party that pops up on a kitty's birthday.</summary>
public sealed class BirthdayWindow : Window
{
    private static readonly uint[] ConfettiColours = [0xFF8FA3, 0xFFD25E, 0x8EC5FF, 0xC9A7F5, 0x9BD69A];

    private readonly Plugin plugin;
    private List<Guid> kitties = [];
    private ImRaii.ColorDisposable? colours;
    private ImRaii.StyleDisposable? shapes;

    public BirthdayWindow(Plugin plugin) : base("Happy birthday!###KittyListBirthday", ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        this.Size = new Vector2(360, 330);
        this.SizeCondition = ImGuiCond.Appearing;
    }

    public void Celebrate(IEnumerable<KittyCard> birthdays)
    {
        this.kitties = birthdays.Select(c => c.Id).ToList();
        this.IsOpen = this.kitties.Count > 0;
    }

    public override void PreDraw()
    {
        var screen = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowPos(screen.Pos + (screen.Size / 2), ImGuiCond.Appearing, new Vector2(0.5f));
        this.colours = Theme.Of(this.plugin.Config.Theme).PushColors();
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
        var scale = ImGuiHelpers.GlobalScale;
        var time = ImGui.GetTime();
        Confetti(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), ImGui.GetWindowSize(), time, scale);

        // Look them up each time, in case a card was changed or removed while the party is on.
        foreach (var kitty in this.plugin.Config.Cards.Where(c => this.kitties.Contains(c.Id)).ToList())
        {
            using var id = ImRaii.PushId(kitty.Id.ToString());
            var size = 120 * scale;
            ImGui.Dummy(new Vector2(1, 14 * scale));
            var centre = ImGui.GetCursorScreenPos() + new Vector2(ImGui.GetContentRegionAvail().X / 2, size / 2);
            CatPainter.Head(ImGui.GetWindowDrawList(), centre, size, kitty, Mood.Happy, time, partyHat: true);
            ImGui.Dummy(new Vector2(1, size + (8 * scale)));

            Centred($"It's {kitty.Name}'s birthday today!");
            Centred("Bring treats. And headpats.");

            var button = new Vector2(150, 34) * scale;
            ImGui.SetCursorPosX((ImGui.GetWindowWidth() - button.X) / 2);
            if (ImGui.Button("Pounce over!", button))
            {
                this.IsOpen = false;
                this.plugin.Pounce(kitty);
            }
        }
    }

    private static void Centred(string text)
    {
        var room = ImGui.GetWindowWidth() - ImGui.CalcTextSize(text).X;
        ImGui.SetCursorPosX(Math.Max(ImGui.GetStyle().WindowPadding.X, room / 2));
        ImGui.TextWrapped(text);
    }

    /// <summary>Paper bits that drift down and wobble. Each one's path depends only on its number and the time.</summary>
    private static void Confetti(ImDrawListPtr dl, Vector2 corner, Vector2 size, double time, float scale)
    {
        for (var i = 0; i < 36; i++)
        {
            var speed = 0.10 + (i % 5 * 0.025);
            var fall = (float)(((time * speed) + (i * 0.618)) % 1.0);
            var x = (((i * 0.377f) % 1f) * size.X) + (MathF.Sin((float)(time * 2) + i) * 8 * scale);
            var at = corner + new Vector2(x, fall * size.Y);
            var (sin, cos) = MathF.SinCos((float)(time * 2.5) + i);
            var half = new Vector2(cos, sin) * 4 * scale;
            dl.AddLine(at - half, at + half, ImGui.GetColorU32(Theme.Hex(ConfettiColours[i % ConfettiColours.Length], 1f - (fall * 0.6f))), 4 * scale);
        }
    }
}
