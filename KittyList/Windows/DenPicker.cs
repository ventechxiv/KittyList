using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using KittyList.Core;

namespace KittyList.Windows;

/// <summary>The row of hideouts for a friend with more than one place.</summary>
public sealed class DenPicker
{
    // How far each kitty is poking out, so it slides instead of jumping.
    private readonly Dictionary<int, float> peeking = [];

    public void Forget() => this.peeking.Clear();

    /// <summary>Draws every den. Returns the one that was clicked, and tells the caller when a new favourite was picked.</summary>
    public KittyCard? Draw(KittyCard card, Theme theme, float scale, out bool favouriteChanged)
    {
        favouriteChanged = false;
        KittyCard? clicked = null;
        Den? newFavourite = null;
        var dl = ImGui.GetWindowDrawList();
        var tile = new Vector2(118, 158) * scale;
        var gap = 8 * scale;

        var title = $"Which of {card.Name}'s dens?";
        ImGui.Text(title);
        var origin = ImGui.GetCursorScreenPos();

        // Always in the same order, so nothing jumps around when the favourite changes.
        var dens = card.Dens.Select(den => (Den: (Den?)den, Place: Dens.At(card, den))).Prepend((Den: (Den?)null, Place: card))
            .OrderBy(d => Dens.KindOf(d.Place)).ThenBy(d => d.Place.Ward).ThenBy(d => d.Place.Plot).ToList();
        for (var i = 0; i < dens.Count; i++)
        {
            var (den, place) = dens[i];
            var kind = Dens.KindOf(place);
            var at = origin + new Vector2(i % 4 * (tile.X + gap), i / 4 * (tile.Y + gap));

            // The heart sits on top of the tile, so it has to be handled first.
            var heart = new Vector2(24 * scale);
            var heartAt = at + new Vector2(tile.X - heart.X - (4 * scale), 4 * scale);
            ImGui.SetCursorScreenPos(heartAt);
            if (ImGui.InvisibleButton($"favourite{i}", heart) && den != null) newFavourite = den;
            var onHeart = ImGui.IsItemHovered();
            if (onHeart) ImGui.SetTooltip(den == null ? "Pounce! goes here" : "Make Pounce! go here");

            ImGui.SetCursorScreenPos(at + new Vector2(0, 28 * scale));
            var pressed = ImGui.InvisibleButton($"den{i}", tile - new Vector2(0, 28 * scale));
            var hovered = ImGui.IsItemHovered();
            if (pressed) clicked = place;
            if (hovered) ImGui.SetTooltip($"{Labels.Of(kind)}\n{Labels.Place(place)}{Extra(place, kind)}\n\nClick to pounce");

            var peek = this.peeking.GetValueOrDefault(i);
            peek = Math.Clamp(peek + ((hovered ? 6f : -6f) * ImGui.GetIO().DeltaTime), 0f, 1f);
            this.peeking[i] = peek;

            dl.AddRectFilled(at, at + tile, ImGui.GetColorU32(hovered ? theme.Field : theme.Back), 12 * scale);
            dl.AddRect(at, at + tile, ImGui.GetColorU32(den == null || hovered ? theme.Accent : theme.Field), 12 * scale, ImDrawFlags.None, 1.5f * scale);
            DenPainter.Draw(dl, kind, at + new Vector2(tile.X / 2, 66 * scale), 82 * scale, card, peek, ImGui.GetTime());
            CatPainter.Heart(dl, heartAt + (heart / 2), 17 * scale, ImGui.GetColorU32(den == null ? Theme.Hex(0xF2607D) : onHeart ? theme.AccentHover : theme.Field));
            Centred(Labels.Hideout(kind), 112, theme.Text);
            Centred(kind == EstateKind.FreeCompany && card.FcRoom > 0 ? $"FC, room {card.FcRoom}" : Labels.Of(kind), 132, theme.Soft);

            void Centred(string text, float y, Vector4 colour) =>
                dl.AddText(at + new Vector2((tile.X - ImGui.CalcTextSize(text).X) / 2, y * scale), ImGui.GetColorU32(colour), text);
        }

        var columns = Math.Min(4, dens.Count);
        var rows = ((dens.Count - 1) / 4) + 1;
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2((columns * (tile.X + gap)) - gap, (rows * (tile.Y + gap)) - gap));

        if (newFavourite != null)
        {
            Dens.MakeFavourite(card, newFavourite);
            favouriteChanged = true;
        }

        return clicked;
    }

    private static string Extra(KittyCard place, EstateKind kind) => kind switch
    {
        EstateKind.Shared when place.DenOwner.Length > 0 => $"\n{place.DenOwner}'s house",
        EstateKind.FreeCompany when place.FcRoom > 0 => $"\nTheir room is number {place.FcRoom}",
        _ => "",
    };
}
