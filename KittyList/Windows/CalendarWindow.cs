using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using KittyList.Core;

namespace KittyList.Windows;

/// <summary>A cat-shaped month calendar with every kitty sitting on their birthday.</summary>
public sealed class CalendarWindow : Window
{
    private readonly Configuration config;
    private readonly Action<KittyCard> showCard;
    private DateTime month = FirstOfMonth(DateTime.Today);
    private bool unfold;
    private ImRaii.ColorDisposable? colours;
    private ImRaii.StyleDisposable? shapes;

    /// <param name="showCard">Called when a kitty is clicked, to find their card in the book.</param>
    public CalendarWindow(Configuration config, Action<KittyCard> showCard) : base("Birthday calendar###KittyListCalendar", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.config = config;
        this.showCard = showCard;
        this.Size = new Vector2(440, 600);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(380, 540), MaximumSize = new Vector2(900, 1200) };
    }

    private Theme Theme => Theme.Of(this.config.Theme);

    public override void OnOpen()
    {
        this.month = FirstOfMonth(DateTime.Today);
        this.unfold = true;
    }

    public override void PreDraw()
    {
        if (this.unfold) ImGui.SetNextWindowCollapsed(false);
        this.unfold = false;
        this.colours = this.Theme.PushColors();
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
        var width = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        var headerAt = start + new Vector2(0, 34 * scale);
        var header = new Vector2(width, 44 * scale);
        var cell = new Vector2(width / 7, 52 * scale);
        var gridAt = headerAt + new Vector2(0, header.Y + (24 * scale));
        var weeks = (this.DaysBeforeFirst() + DateTime.DaysInMonth(this.month.Year, this.month.Month) + 6) / 7;
        var bottom = gridAt.Y + (cell.Y * weeks) + (6 * scale);

        // The mouse wheel flips through the months. Scroll up to go back.
        var wheel = ImGui.GetIO().MouseWheel;
        var turn = wheel != 0 && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(headerAt, new Vector2(headerAt.X + width, bottom)) ? -Math.Sign(wheel) : 0;

        this.DrawCatShape(ImGui.GetWindowDrawList(), headerAt, header, bottom, scale);
        this.DrawMonthPicker(headerAt, header, scale);
        this.DrawDays(gridAt, cell, scale);

        ImGui.SetCursorScreenPos(new Vector2(start.X, bottom + (10 * scale)));
        this.DrawComingUp();
        if (turn != 0) this.month = this.month.AddMonths(turn);
    }

    /// <summary>Empty boxes before the 1st, using the first day of the week from Windows.</summary>
    private int DaysBeforeFirst() => ((int)this.month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;

    /// <summary>Two ears, a coloured forehead for the month, and a card underneath for the days.</summary>
    private void DrawCatShape(ImDrawListPtr dl, Vector2 at, Vector2 size, float bottom, float scale)
    {
        var accent = ImGui.GetColorU32(this.Theme.Accent);
        var inner = ImGui.GetColorU32(this.Theme.AccentHover);
        foreach (var side in stackalloc float[] { 0f, 1f })
        {
            // Clockwise corners, so ImGui smooths the edges.
            Vector2 Ear(float x, float y) => at + new Vector2(side == 0f ? x * scale : size.X - (x * scale), y * scale);
            Vector2 a = Ear(14, 8), tip = Ear(34, -32), b = Ear(84, 8);
            Vector2 c = Ear(30, 4), innerTip = Ear(38, -18), d = Ear(66, 4);
            dl.AddTriangleFilled(side == 0f ? a : b, tip, side == 0f ? b : a, accent);
            dl.AddTriangleFilled(side == 0f ? c : d, innerTip, side == 0f ? d : c, inner);
        }

        var corner = 16 * scale;
        dl.AddRectFilled(at, new Vector2(at.X + size.X, bottom), ImGui.GetColorU32(this.Theme.Card), corner);
        dl.AddRectFilled(at, at + size, accent, corner, ImDrawFlags.RoundCornersTop);
        dl.AddRect(at, new Vector2(at.X + size.X, bottom), accent, corner, ImDrawFlags.None, 2 * scale);
    }

    private void DrawMonthPicker(Vector2 at, Vector2 size, float scale)
    {
        var button = new Vector2(30, 28) * scale;
        var y = at.Y + ((size.Y - button.Y) / 2);
        ImGui.SetCursorScreenPos(new Vector2(at.X + (12 * scale), y));
        if (ImGui.Button("<", button)) this.month = this.month.AddMonths(-1);
        ImGui.SetCursorScreenPos(new Vector2(at.X + size.X - button.X - (12 * scale), y));
        if (ImGui.Button(">", button)) this.month = this.month.AddMonths(1);

        var title = this.month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        var text = ImGui.CalcTextSize(title);
        var titleAt = at + ((size - text) / 2);
        ImGui.GetWindowDrawList().AddText(titleAt, ImGui.GetColorU32(this.Theme.OnAccent), title);
        ImGui.SetCursorScreenPos(titleAt);
        if (ImGui.InvisibleButton("today", text)) this.month = FirstOfMonth(DateTime.Today);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Back to this month");
    }

    private void DrawDays(Vector2 at, Vector2 cell, float scale)
    {
        var dl = ImGui.GetWindowDrawList();
        var soft = ImGui.GetColorU32(this.Theme.Soft);
        var firstWeekday = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (var i = 0; i < 7; i++)
        {
            var name = CultureInfo.InvariantCulture.DateTimeFormat.GetShortestDayName((DayOfWeek)((firstWeekday + i) % 7));
            var x = at.X + (cell.X * (i + 0.5f)) - (ImGui.CalcTextSize(name).X / 2);
            dl.AddText(new Vector2(x, at.Y - (20 * scale)), soft, name);
        }

        var skip = this.DaysBeforeFirst();
        for (var day = 1; day <= DateTime.DaysInMonth(this.month.Year, this.month.Month); day++)
        {
            var slot = skip + day - 1;
            this.DrawDay(dl, this.month.AddDays(day - 1), at + new Vector2(slot % 7 * cell.X, slot / 7 * cell.Y), cell, scale);
        }
    }

    private void DrawDay(ImDrawListPtr dl, DateTime date, Vector2 at, Vector2 cell, float scale)
    {
        var gap = new Vector2(2 * scale);
        var centre = at + (cell / 2);
        var kitties = this.config.Cards.Where(c => c.IsBirthday(date)).ToList();
        var today = date == DateTime.Today;
        if (today) dl.AddRectFilled(at + gap, at + cell - gap, ImGui.GetColorU32(this.Theme.Field), 10 * scale);

        if (kitties.Count == 0)
        {
            // Days gone by get a paw print, like a stamp card.
            if (date < DateTime.Today) CatPainter.Paw(dl, centre + new Vector2(0, 6 * scale), 22 * scale, ImGui.GetColorU32(this.Theme.Field));
        }
        else
        {
            ImGui.SetCursorScreenPos(at + gap);
            if (ImGui.InvisibleButton($"day{date.Day}", cell - (gap * 2))) this.showCard(kitties[0]);
            var hovered = ImGui.IsItemHovered();
            var time = ImGui.GetTime();
            CatPainter.Head(dl, centre + new Vector2(0, 7 * scale), 34 * scale, kitties[0], today || hovered ? Mood.Happy : Mood.Awake, time, date.Day, partyHat: true);
            if (kitties.Count > 1) dl.AddText(at + new Vector2(cell.X - (22 * scale), 2 * scale), ImGui.GetColorU32(this.Theme.Text), $"+{kitties.Count - 1}");
            if (hovered) ImGui.SetTooltip($"{string.Join("\n", kitties.Select(k => k.Name))}\n\nClick to find their card");
        }

        dl.AddText(at + new Vector2(6, 2) * scale, ImGui.GetColorU32(today || kitties.Count > 0 ? this.Theme.Text : this.Theme.Soft), date.Day.ToString(CultureInfo.InvariantCulture));
        if (today) dl.AddRect(at + gap, at + cell - gap, ImGui.GetColorU32(this.Theme.Accent), 10 * scale, ImDrawFlags.None, 2 * scale);
    }

    private void DrawComingUp()
    {
        using var list = ImRaii.Child("coming up");
        if (!list.Success) return;

        var next = this.config.Cards.Select(c => (Card: c, Date: c.NextBirthday(DateTime.Today))).Where(b => b.Date != null).OrderBy(b => b.Date).ThenBy(b => b.Card.Name).ToList();
        ImGui.TextDisabled(next.Count == 0 ? "No birthdays yet. Add them with Edit on a card." : "Coming up");
        foreach (var (card, date) in next.Take(10))
        {
            var days = (date!.Value - DateTime.Today).Days;
            var when = days switch { 0 => "today!", 1 => "tomorrow", _ => $"in {days} days" };
            if (ImGui.Selectable($"{date.Value.ToString("MMM d", CultureInfo.InvariantCulture)}   {card.Name}, {when}##{card.Id}")) this.showCard(card);
        }
    }

    private static DateTime FirstOfMonth(DateTime day) => new(day.Year, day.Month, 1);
}
