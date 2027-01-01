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

public sealed class BookWindow : Window
{
    private const string ConfirmPopup = "###kittylistconfirm"; // The title in front of ### can change.
    private static readonly string[] Months = ["No birthday", "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] Greetings = ["Who are we visiting?", "Every house has a warm spot.", "If it fits, I sits.", "Mrrp?", "Tail up, let's go!"];

    private readonly Plugin plugin;
    private readonly DenPicker denPicker = new();
    private readonly Dictionary<Guid, double> lovedUntil = [];
    private readonly string greeting = Greetings[Random.Shared.Next(Greetings.Length)];
    private double mascotLovedUntil;
    private string search = "";
    private CardKind? filter;
    private string status = "";
    private double statusUntil;

    // The card being edited is a copy, so Cancel really cancels.
    private KittyCard? editing;
    private string pasted = "";
    private string worldSearch = "";
    private bool unfold;

    private ImRaii.ColorDisposable? colours;
    private ImRaii.StyleDisposable? shapes;

    public BookWindow(Plugin plugin) : base("KittyList###KittyList", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        this.Size = new Vector2(500, 640);
        this.SizeCondition = ImGuiCond.FirstUseEver;
        this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(470, 420), MaximumSize = new Vector2(1600, 1600) };
    }

    private Configuration Config => this.plugin.Config;

    private Theme Theme => Theme.Of(this.Config.Theme);

    private static float Scale => ImGuiHelpers.GlobalScale;

    /// <summary>Opens the book, and unfolds it if it's collapsed to its title bar.</summary>
    public void Show()
    {
        this.IsOpen = true;
        this.unfold = true;
    }

    /// <summary>Closing the book means no, so the question doesn't come back later.</summary>
    public override void OnClose() => this.plugin.AwaitingConfirm = null;

    public override void PreDraw()
    {
        if (this.unfold) ImGui.SetNextWindowCollapsed(false);
        this.unfold = false;
        this.colours = this.Theme.PushColors();
        this.shapes = Theme.PushShapes(Scale);
    }

    public override void PostDraw()
    {
        this.shapes?.Dispose();
        this.colours?.Dispose();
    }

    public override void Draw()
    {
        this.DrawHeader();
        if (!this.plugin.Lifestream.Available) this.DrawLifestreamHelp();

        if (this.editing != null) this.DrawEditor(this.editing);
        else this.DrawBook();

        this.DrawConfirm();
    }

    // ---- header and footer -------------------------------------------------------------------------

    private void DrawHeader()
    {
        var size = 74 * Scale;
        var start = ImGui.GetCursorScreenPos();
        var time = ImGui.GetTime();

        if (ImGui.InvisibleButton("mascot", new Vector2(size)))
        {
            this.mascotLovedUntil = time + 2;
            this.CountPet();
        }

        var birthday = this.Config.Cards.FirstOrDefault(c => c.IsBirthday(DateTime.Today));
        var mood = time < this.mascotLovedUntil || ImGui.IsItemHovered() ? Mood.Happy : Mood.Awake;
        var dl = ImGui.GetWindowDrawList();
        var centre = start + new Vector2(size / 2, (size / 2) + (4 * Scale));
        CatPainter.Head(dl, centre, size * 0.86f, Coat.OrangeTabby, mood, time, partyHat: birthday != null, lookAt: ImGui.GetMousePos());
        this.FloatingHearts(dl, centre, size, this.mascotLovedUntil - time);

        ImGui.SameLine();
        using (ImRaii.Group())
        {
            ImGuiHelpers.ScaledDummy(new Vector2(1, 8));
            ImGui.Text("KittyList");
            this.SoftText(birthday != null ? $"It's {birthday.Name}'s birthday today!" : this.Config.TotalPets > 0 ? $"{this.greeting}  ({this.Config.TotalPets} pets given)" : this.greeting);
        }

        // The calendar button sits at the top right, next to the title.
        var below = ImGui.GetCursorScreenPos();
        var calendar = new Vector2(92, 28) * Scale;
        ImGui.SetCursorScreenPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - calendar.X, start.Y));
        if (ImGui.Button("Birthdays", calendar)) this.plugin.ToggleCalendar();
        Tip("Open the birthday calendar");
        ImGui.SetCursorScreenPos(below);

        this.DrawShortcuts();
        ImGui.Spacing();
    }

    private void DrawShortcuts()
    {
        var width = (ImGui.GetContentRegionAvail().X - (ImGui.GetStyle().ItemSpacing.X * 4)) / 5;
        using var snug = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(2, 5) * Scale);
        var button = new Vector2(width, 30 * Scale);
        if (ImGui.Button("My home", button)) this.plugin.GoHome();
        ImGui.SameLine();
        if (ImGui.Button("FC house", button)) this.plugin.GoToFreeCompany();
        ImGui.SameLine();
        if (ImGui.Button("Apartment", button)) this.plugin.GoToApartment();
        ImGui.SameLine();
        if (ImGui.Button("Shared", button)) this.plugin.GoToShared();
        Tip("A house you're a tenant of");
        ImGui.SameLine();
        if (this.AccentButton("Zoomies!", button)) this.plugin.Zoomies();
        Tip("Pounce to a random friend on this data center");
    }

    private void DrawLifestreamHelp()
    {
        ImGui.TextWrapped("I need the Lifestream plugin to do the travelling. Install or enable it, and this message goes away. You can still add kitties without it.");
        ImGui.Spacing();
    }

    private void DrawFooter()
    {
        var time = ImGui.GetTime();
        if (this.plugin.TravellingTo is { } target)
        {
            var width = ImGui.GetContentRegionAvail().X;
            var stop = new Vector2(70, 34) * Scale;
            var start = ImGui.GetCursorScreenPos();
            var track = width - stop.X - (70 * Scale);
            var x = (30 * Scale) + ((float)((time * 0.22) % 1.0) * Math.Max(0, track));
            CatPainter.Trotting(ImGui.GetWindowDrawList(), start + new Vector2(x, 36 * Scale), 34 * Scale, Coat.OrangeTabby, time);
            ImGui.SetCursorScreenPos(start + new Vector2(width - stop.X, 0));
            if (ImGui.Button("Stop", stop)) this.plugin.StopTravel();
            this.SoftText(this.Fit($"Trotting over to {target}...", width));
            return;
        }

        if (this.AccentButton("+ Add a kitty", new Vector2(0, 34 * Scale))) this.StartEditing(new KittyCard { World = this.CurrentOrFirstWorld(), Coat = this.plugin.RandomCoat() });
        ImGui.SameLine();
        if (ImGui.Button("Add target", new Vector2(0, 34 * Scale))) this.AddTarget();
        Tip("Target someone on your friend list, then click to fill in their name and address");
        ImGui.SameLine();
        if (ImGui.Button("Save this house", new Vector2(0, 34 * Scale))) this.SaveHere();
        Tip("Stand on a plot, then click to fill in its address");
        ImGui.SameLine();
        if (ImGui.Button("More", new Vector2(0, 34 * Scale))) ImGui.OpenPopup("more");
        this.DrawMoreMenu();
        this.SoftText(time < this.statusUntil ? this.Fit(this.status, ImGui.GetContentRegionAvail().X) : $"{this.Config.Cards.Count} {(this.Config.Cards.Count == 1 ? "kitty" : "kitties")} in your book");
    }

    private void DrawMoreMenu()
    {
        using var popup = ImRaii.Popup("more");
        if (!popup.Success) return;

        if (ImGui.Selectable("Paste a paw code"))
        {
            if (!AddressText.TryReadCode(ImGui.GetClipboardText(), out var card)) this.Tell("No paw code on your clipboard.");
            else if (this.plugin.LivingAt(card).Find(c => FriendTeleport.SamePerson(c, card)) is { } known) this.Tell($"Already saved as {known.Name}.");
            else this.StartEditing(card);
        }

        Tip("Adds a house a friend shared with you. They right-click a card and pick \"Copy paw code\", then send it to you.\nCopy the code they sent, then click this.");

        using (ImRaii.Disabled(!this.plugin.Lifestream.Available))
        {
            if (ImGui.Selectable("Copy houses from Lifestream"))
            {
                var added = this.plugin.ImportFromLifestream();
                this.Tell(added == 0 ? "Nothing new in Lifestream's address book." : $"Adopted {added} new {(added == 1 ? "kitty" : "kitties")}!");
            }
        }

        ImGui.Separator();
        foreach (var name in Enum.GetValues<ThemeName>())
        {
            if (!ImGui.Selectable($"{Theme.Of(name).Label}{(name == this.Config.Theme ? "  (on)" : "")}")) continue;
            this.Config.Theme = name;
            this.Config.Save();
        }

        ImGui.Separator();
        if (ImGui.Selectable(this.Config.ConfirmPounce ? "Turn off asking before a teleport" : "Turn on asking before a teleport"))
        {
            this.Config.ConfirmPounce = !this.Config.ConfirmPounce;
            this.Config.Save();
        }

        Tip("Shows a quick \"are you sure?\" before every trip, even to your own places.");

        if (ImGui.Selectable(this.Config.ChatMeows ? "Turn off chat meows" : "Turn on chat meows"))
        {
            this.Config.ChatMeows = !this.Config.ChatMeows;
            this.Config.Save();
        }

        Tip("The \"Mrrp!\" messages in chat when you reach a house or it's somebody's birthday. Only you see them.");

        if (ImGui.Selectable(this.Config.BirthdayAlerts ? "Turn off birthday pop-ups" : "Turn on birthday pop-ups"))
        {
            this.Config.BirthdayAlerts = !this.Config.BirthdayAlerts;
            this.Config.Save();
        }
    }

    // ---- the list of kitties -----------------------------------------------------------------------

    private void DrawBook()
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (138 * Scale));
        TextBox("##search", "Sniff out a name, world or note", ref this.search, KittyCard.NameLetters);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        using (var combo = ImRaii.Combo("##kind", this.filter is { } f ? Labels.Of(f) : "Everyone"))
        {
            if (combo.Success)
            {
                if (ImGui.Selectable("Everyone", this.filter == null)) this.filter = null;
                foreach (var kind in Enum.GetValues<CardKind>())
                    if (ImGui.Selectable(Labels.Of(kind), this.filter == kind)) this.filter = kind;
            }
        }

        var footer = (34 * Scale) + ImGui.GetTextLineHeight() + (ImGui.GetStyle().ItemSpacing.Y * 2);
        using (var list = ImRaii.Child("cards", new Vector2(0, -footer)))
        {
            if (list.Success) this.DrawCards();
        }

        this.DrawFooter();
    }

    private void DrawCards()
    {
        var cards = this.Config.Cards.Where(this.Matches)
            .OrderByDescending(c => c.IsBirthday(DateTime.Today)).ThenByDescending(c => c.Favourite).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (cards.Count == 0)
        {
            this.DrawEmpty();
            return;
        }

        var gap = 9 * Scale;
        var available = ImGui.GetContentRegionAvail().X - (4 * Scale);
        var columns = Math.Max(1, (int)(available / (400 * Scale)));
        var size = new Vector2((available - (gap * (columns - 1))) / columns, 98 * Scale);
        var origin = ImGui.GetCursorScreenPos();

        for (var i = 0; i < cards.Count; i++)
        {
            var at = origin + new Vector2((i % columns) * (size.X + gap), (i / columns) * (size.Y + gap));
            if (ImGui.IsRectVisible(at, at + size)) this.DrawCard(cards[i], at, size);
        }

        // Tells the scroll area how tall the whole grid is.
        var rows = ((cards.Count - 1) / columns) + 1;
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(available, (rows * (size.Y + gap)) - gap));
    }

    private void DrawEmpty()
    {
        var width = ImGui.GetContentRegionAvail().X;
        var start = ImGui.GetCursorScreenPos();
        CatPainter.Head(ImGui.GetWindowDrawList(), start + new Vector2(width / 2, 90 * Scale), 100 * Scale, Coat.Cream, Mood.Asleep, ImGui.GetTime());
        ImGuiHelpers.ScaledDummy(new Vector2(1, 155));
        var text = this.Config.Cards.Count == 0 ? "No kitties yet. Add a friend to get started!" : "No kitty matches that.";
        ImGui.SetCursorPosX(Math.Max(0, (width - ImGui.CalcTextSize(text).X) / 2));
        this.SoftText(text);
    }

    private void DrawCard(KittyCard card, Vector2 at, Vector2 size)
    {
        using var id = ImRaii.PushId(card.Id.ToString());
        var dl = ImGui.GetWindowDrawList();
        var time = ImGui.GetTime();
        var birthday = card.IsBirthday(DateTime.Today);
        var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows) && ImGui.IsMouseHoveringRect(at, at + size);

        dl.AddRectFilled(at, at + size, ImGui.GetColorU32(this.Theme.Card), 14 * Scale);
        dl.AddRect(at + new Vector2(Scale), at + size - new Vector2(Scale), ImGui.GetColorU32(hovered || birthday ? this.Theme.Accent : this.Theme.Field), 14 * Scale, ImDrawFlags.None, 1.5f * Scale);

        // Portrait: click to pet.
        var portrait = 66 * Scale;
        var portraitAt = at + new Vector2(12 * Scale, (size.Y - portrait) / 2);
        ImGui.SetCursorScreenPos(portraitAt);
        if (ImGui.InvisibleButton("pet", new Vector2(portrait)))
        {
            this.lovedUntil[card.Id] = time + 2;
            this.CountPet();
        }

        var petting = ImGui.IsItemHovered();
        var loved = this.lovedUntil.GetValueOrDefault(card.Id) - time;
        var lonely = Labels.DaysSinceVisit(card, DateTime.UtcNow) >= 14;
        var mood = petting || loved > 0 || birthday ? Mood.Happy : lonely ? Mood.Asleep : Mood.Awake;
        var centre = portraitAt + new Vector2(portrait / 2, (portrait / 2) + (4 * Scale));
        CatPainter.Head(dl, centre, portrait * 0.88f, card, mood, time, card.Id.GetHashCode() & 0xFF, birthday, hovered ? ImGui.GetMousePos() : null);
        this.FloatingHearts(dl, centre, portrait, loved);
        if (petting) ImGui.SetTooltip(card.Note.Length > 0 ? card.Note : "Click to pet");

        // Text.
        var hasDens = card.Dens.Count > 0;
        var buttonWidth = (hasDens ? 120 : 86) * Scale;
        var textX = portraitAt.X + portrait + (12 * Scale);
        var textWidth = at.X + size.X - buttonWidth - (22 * Scale) - textX;
        var lineHeight = ImGui.GetTextLineHeight() + (3 * Scale);
        var y = at.Y + (9 * Scale);
        Line(this.Fit(card.Name, textWidth), this.Theme.Text);
        Line(this.Fit($"{this.plugin.WorldName(card.World)}, {Labels.Of(card.District)}", textWidth), this.Theme.Soft);
        Line(this.Fit(card.IsApartment ? $"Ward {card.Ward}{(card.Subdivision ? " sub" : "")}, apartment {card.Apartment}" : $"Ward {card.Ward}, plot {card.Plot}", textWidth), this.Theme.Soft);
        this.DrawStamps(dl, card, new Vector2(textX, y + (2 * Scale)), textWidth, lineHeight);

        // Buttons.
        var right = at.X + size.X - buttonWidth - (12 * Scale);
        var small = 26 * Scale;
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y + (12 * Scale)));
        if (ImGui.InvisibleButton("heart", new Vector2(small)))
        {
            card.Favourite = !card.Favourite;
            this.Config.Save();
        }

        var heart = card.Favourite ? Theme.Hex(0xF2607D) : ImGui.IsItemHovered() ? this.Theme.AccentHover : this.Theme.Field;
        CatPainter.Heart(dl, ImGui.GetItemRectMin() + new Vector2(small / 2), 20 * Scale, ImGui.GetColorU32(heart));
        Tip(card.Favourite ? "Favourite. Click to unpin" : "Pin to the top");

        ImGui.SetCursorScreenPos(new Vector2(right + small + (6 * Scale), at.Y + (12 * Scale)));
        if (ImGui.Button("Edit", new Vector2(buttonWidth - small - (6 * Scale), small))) this.StartEditing(card.Clone());
        ImGui.SetCursorScreenPos(new Vector2(right, at.Y + size.Y - (46 * Scale)));
        if (this.AccentButton("Pounce!", new Vector2(86, 34) * Scale)) this.plugin.Pounce(card);
        if (hasDens)
        {
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Goes to: {Labels.Hideout(Dens.KindOf(card)).ToLowerInvariant()}");
            ImGui.SetCursorScreenPos(new Vector2(right + (90 * Scale), at.Y + size.Y - (46 * Scale)));
            if (ImGui.Button("##dens", new Vector2(30, 34) * Scale))
            {
                this.denPicker.Forget();
                ImGui.OpenPopup("dens");
            }

            CatPainter.Paw(dl, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2, 20 * Scale, ImGui.GetColorU32(this.Theme.Text));
            Tip("Pick a den");
            this.DrawDenPicker(card);
        }

        if (hovered && ImGui.IsMouseReleased(ImGuiMouseButton.Right)) ImGui.OpenPopup("menu");
        this.DrawCardMenu(card);

        void Line(string text, Vector4 colour)
        {
            dl.AddText(new Vector2(textX, y), ImGui.GetColorU32(colour), text);
            y += lineHeight;
        }
    }

    private void DrawDenPicker(KittyCard card)
    {
        using var popup = ImRaii.Popup("dens");
        if (!popup.Success) return;
        var picked = this.denPicker.Draw(card, this.Theme, Scale, out var favouriteChanged);
        if (favouriteChanged) this.Config.Save();
        if (picked == null) return;
        ImGui.CloseCurrentPopup();
        this.plugin.Pounce(picked);
    }

    /// <summary>Ten paws like a loyalty card. Hover for the full story.</summary>
    private void DrawStamps(ImDrawListPtr dl, KittyCard card, Vector2 at, float width, float height)
    {
        var filled = card.Visits == 0 ? 0 : ((card.Visits - 1) % 10) + 1;
        var step = Math.Min(15 * Scale, width / 10);
        for (var i = 0; i < 10; i++)
            CatPainter.Paw(dl, at + new Vector2((i + 0.5f) * step, height / 2), step * 0.82f, ImGui.GetColorU32(i < filled ? this.Theme.Accent : this.Theme.Field));
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton("stamps", new Vector2(step * 10, height));
        Tip($"{Labels.PurrLevel(card.Visits)}\n{card.Visits} {(card.Visits == 1 ? "visit" : "visits")}\n{Labels.LastSeen(card, DateTime.UtcNow)}");
    }

    private void DrawCardMenu(KittyCard card)
    {
        using var popup = ImRaii.Popup("menu");
        if (!popup.Success) return;
        if (card.Kind is CardKind.Friend or CardKind.FreeCompany && this.plugin.IsSameDataCenter(card))
        {
            // One option for every den, with the favourite first.
            var i = 0;
            foreach (var place in Dens.Places(card))
            {
                if (ImGui.Selectable($"{Labels.WardOption(place)}##ward{i++}")) this.plugin.WalkThroughWard(place);
                Tip(Labels.Place(place));
            }
        }

        if (ImGui.Selectable("Copy paw code"))
        {
            ImGui.SetClipboardText(AddressText.ToCode(card));
            this.Tell("Paw code copied, with their name and address. Paste it under More.");
        }

        if (ImGui.Selectable("Copy address"))
        {
            ImGui.SetClipboardText(Labels.Address(card, this.plugin.WorldName(card.World)));
            this.Tell("Address copied.");
        }
    }

    private bool Matches(KittyCard c)
    {
        if (this.filter is { } kind && c.Kind != kind) return false;
        var s = this.search.Trim();
        return s.Length == 0 || new[] { c.Name, c.FriendName, c.Note, this.plugin.WorldName(c.World), Labels.Of(c.District) }.Any(t => t.Contains(s, StringComparison.OrdinalIgnoreCase));
    }

    // ---- adding and editing ------------------------------------------------------------------------

    private void StartEditing(KittyCard card)
    {
        this.plugin.FriendHouses.Reset();
        this.editing = card;
        this.pasted = "";
        this.worldSearch = "";
    }

    /// <summary>Opens the book on a card for the targeted friend, unless another card is still being edited.</summary>
    public bool TryStartCard(KittyCard card)
    {
        this.Show();
        if (this.editing != null) return false;
        this.StartEditing(card);
        this.plugin.FindHouseOfTarget(card);
        return true;
    }

    /// <summary>Opens the book with only this kitty showing. Leaves the editor alone if it's open.</summary>
    public void Find(KittyCard card)
    {
        this.Show();
        this.filter = null;
        this.search = card.Name;
    }

    private void AddTarget()
    {
        if (this.plugin.CardForTarget(out var problem) is { } card) this.TryStartCard(card);
        else this.Tell(problem);
    }

    private void SaveHere()
    {
        if (this.plugin.CardForHere() is not { } card) this.Tell("Stand on the house's plot first, then try again.");
        else this.StartEditing(card);
    }

    private void DrawEditor(KittyCard card)
    {
        var isNew = this.Config.Cards.All(c => c.Id != card.Id);
        using (var form = ImRaii.Child("editor", new Vector2(0, -46 * Scale)))
        {
            if (form.Success) this.DrawEditorFields(card);
        }

        var button = new Vector2(100, 34) * Scale;
        using (ImRaii.Disabled(this.plugin.FriendHouses.Searching || string.IsNullOrWhiteSpace(card.Name) || card.HasTooLongText() || this.plugin.Worlds.All(w => w.Id != card.World)))
        {
            if (this.AccentButton(isNew ? "Adopt!" : "Save", button))
            {
                card.Tidy();
                var index = this.Config.Cards.FindIndex(c => c.Id == card.Id);
                if (index < 0)
                {
                    this.Config.Cards.Add(card);
                }
                else
                {
                    // Keep any stamp earned while the editor was open.
                    card.Visits = this.Config.Cards[index].Visits;
                    card.LastVisitUtc = this.Config.Cards[index].LastVisitUtc;
                    this.Config.Cards[index] = card;
                }

                this.Config.Save();
                this.Tell($"{card.Name} is all tucked in.");
                this.editing = null;
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel", button)) this.editing = null;
        if (isNew) return;

        ImGui.SameLine(ImGui.GetContentRegionMax().X - button.X);
        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
        {
            if (ImGui.Button("Remove", button))
            {
                this.Config.Cards.RemoveAll(c => c.Id == card.Id);
                this.Config.Save();
                this.Tell($"{card.Name} was removed.");
                this.editing = null;
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("Hold Ctrl and click to remove");
    }

    private void DrawEditorFields(KittyCard card)
    {
        var field = 250 * Scale;
        var start = ImGui.GetCursorScreenPos();
        var preview = 92 * Scale;
        if (ImGui.GetContentRegionAvail().X > field + (180 * Scale))
        {
            var centre = start + new Vector2(ImGui.GetContentRegionAvail().X - (preview * 0.62f), preview * 0.62f);
            CatPainter.Head(ImGui.GetWindowDrawList(), centre, preview, card, Mood.Awake, ImGui.GetTime(), partyHat: card.IsBirthday(DateTime.Today), lookAt: ImGui.GetMousePos());
        }

        ImGui.SetNextItemWidth(field);
        var name = card.Name;
        if (TextBox("Name", "Who lives here?", ref name, KittyCard.NameLetters)) card.Name = name;
        this.WarnIfTooLong(name, KittyCard.NameLetters);
        ImGui.SetNextItemWidth(field);
        if (card.Kind is CardKind.Friend or CardKind.FreeCompany)
        {
            var character = card.FriendName;
            if (TextBox("Character", "Full name, if the card has a nickname", ref character, KittyCard.NameLetters)) card.FriendName = character;
            Tip("Their full character name, the way it looks on your friend list.\nChange it here if they renamed their character.");
            this.WarnIfTooLong(character, KittyCard.NameLetters);
            ImGui.SetNextItemWidth(field);
        }

        this.EnumCombo("Kind", card.Kind, Enum.GetValues<CardKind>(), Labels.Of, v => card.Kind = v);
        ImGui.SetNextItemWidth(field);
        this.EnumCombo("Look", card.Coat, Labels.Looks, Labels.Of, v => card.Coat = v);
        ImGui.SetNextItemWidth(field);
        this.DrawAccessoryCombo(card);
        if (Labels.IsCustom(card.Coat)) this.DrawColourPickers(card);

        ImGui.Separator();
        this.DrawFriendHouses(card);
        this.DrawNeighbours(card);
        ImGui.SetNextItemWidth(field);
        if (TextBox("Quick fill", "Gilgamesh LB w5 p32", ref this.pasted, 200) && this.pasted.Trim().Length > 0)
            AddressText.ReadInto(card, this.pasted, this.plugin.Worlds);
        if (this.pasted.Trim().Length > 0)
        {
            var missing = AddressText.ReadInto(card.Clone(), this.pasted, this.plugin.Worlds);
            this.SoftText(missing.Count == 0 ? "Got it all!" : $"Couldn't find: {string.Join(", ", missing)}");
        }

        ImGui.SetNextItemWidth(field);
        this.DrawWorldCombo(card);
        ImGui.SetNextItemWidth(field);
        this.EnumCombo("District", card.District, Labels.Districts, Labels.Of, v => card.District = v);
        card.Ward = NumberField("Ward", card.Ward, 1, 30, field);

        var apartment = card.IsApartment;
        if (ImGui.Checkbox("It's an apartment", ref apartment))
        {
            card.IsApartment = apartment;
            card.MatchKindToAddress();
        }

        if (card.IsApartment)
        {
            card.Apartment = NumberField("Apartment", card.Apartment, 1, 90, field);
            var sub = card.Subdivision;
            if (ImGui.Checkbox("In the subdivision", ref sub)) card.Subdivision = sub;
        }
        else
        {
            card.Plot = NumberField("Plot", card.Plot, 1, 60, field);
            Tip("Plots 31 to 60 are the subdivision");
        }

        if (card.Kind is CardKind.Friend or CardKind.FreeCompany) this.DrawDenFields(card, field);

        ImGui.Separator();
        ImGui.SetNextItemWidth(field);
        this.EnumCombo("Birthday", card.BirthMonth, Enumerable.Range(0, 13), m => Months[m], m =>
        {
            card.BirthMonth = m;
            card.BirthDay = m == 0 ? 0 : Math.Clamp(card.BirthDay, 1, DateTime.DaysInMonth(2024, m));
        });
        if (card.BirthMonth > 0) card.BirthDay = NumberField("Day", card.BirthDay, 1, DateTime.DaysInMonth(2024, card.BirthMonth), field);
        ImGui.SetNextItemWidth(field);
        var note = card.Note;
        if (TextBox("Note", "Garden, gift ideas, secret room...", ref note, KittyCard.NoteLetters)) card.Note = note;
        this.WarnIfTooLong(note, KittyCard.NoteLetters);
    }

    /// <summary>What sort of den the address is, and their other places.</summary>
    private void DrawDenFields(KittyCard card, float field)
    {
        ImGui.SetNextItemWidth(field);
        this.EnumCombo("Den", card.FriendEstate, Enum.GetValues<EstateKind>(), Labels.Of, v =>
        {
            card.FriendEstate = v;
            if (v != EstateKind.Unknown) card.IsApartment = v == EstateKind.Apartment;
        });
        var guessing = card.FriendEstate == EstateKind.Unknown && !card.IsApartment && card.Kind == CardKind.Friend;
        Tip("What sort of place this address is" + (guessing ? ".\nWhile it's \"Not sure\", Pounce tries their own house first, then an apartment, then the FC house." : ""));
        if (card.FriendEstate == EstateKind.Shared) card.DenOwner = OwnerField(card.DenOwner, field);
        if (card.FriendEstate == EstateKind.FreeCompany || card.Dens.Any(d => d.Kind == EstateKind.FreeCompany))
        {
            card.FcRoom = NumberField("FC room", card.FcRoom, 0, 512, field);
            Tip("Just a reminder for you. Leave it at 0 if they don't have one");
        }

        ImGui.Spacing();
        using (ImRaii.Disabled(this.plugin.FriendHouses.Searching || !Plugin.PlayerState.IsLoaded))
        {
            if (ImGui.Button("Sniff out their dens")) this.plugin.FriendHouses.LookAgain(card);
        }

        Tip("Looks up their house, apartment and FC house on your friend list");
        ImGui.SameLine();
        using (ImRaii.Disabled(card.Dens.Count >= Dens.Most))
        {
            if (ImGui.Button("+ Shared estate")) card.Dens.Add(new Den { Kind = EstateKind.Shared });
        }

        Tip("Add a house they're a tenant of");

        Den? remove = null, favourite = null;
        for (var i = 0; i < card.Dens.Count; i++)
        {
            var den = card.Dens[i];
            using var id = ImRaii.PushId($"den{i}");
            ImGui.Separator();
            ImGui.AlignTextToFramePadding();
            ImGui.Text($"{Labels.Hideout(den.Kind)}: {Labels.Place(Dens.At(card, den))}");
            if (den.Kind == EstateKind.Shared)
            {
                ImGui.SetNextItemWidth(field);
                this.EnumCombo("District", den.District, Labels.Districts, Labels.Of, v => den.District = v);
                den.Ward = NumberField("Ward", den.Ward, 1, 30, field);
                den.Plot = NumberField("Plot", den.Plot, 1, 60, field);
                den.Owner = OwnerField(den.Owner, field);
            }

            if (ImGui.Button("Make favourite")) favourite = den;
            Tip("Pounce! goes to the favourite");
            ImGui.SameLine();
            if (ImGui.Button("Forget this den")) remove = den;
        }

        if (remove != null) card.Dens.Remove(remove);
        if (favourite != null) Dens.MakeFavourite(card, favourite);
    }

    /// <summary>
    /// Text boxes count bytes, and a Japanese letter takes three. Keep this the same every frame and big enough for any
    /// saved text, otherwise ImGui cuts it. Undo is off because ImGui's undo can crash the game. Escape still puts
    /// the old text back.
    /// </summary>
    private static bool TextBox(string label, string hint, ref string text, int letters) =>
        ImGui.InputTextWithHint(label, hint, ref text, (letters * 3) + 1, ImGuiInputTextFlags.NoUndoRedo);

    /// <summary>Plain letters fit past the limit, so say so here. Save waits until it's short enough.</summary>
    private void WarnIfTooLong(string text, int letters)
    {
        var length = text.Trim().Length;
        if (length <= letters) return;
        using var colour = ImRaii.PushColor(ImGuiCol.Text, this.Theme.Soft);
        ImGui.TextUnformatted($"Too long to save: {length} of {letters} letters.");
    }

    private string OwnerField(string owner, float width)
    {
        ImGui.SetNextItemWidth(width);
        TextBox("Owner", "Full name, if they're your friend too", ref owner, KittyCard.NameLetters);
        Tip("If the owner is on your friend list, Pounce teleports right to the house.\nOtherwise it goes through the ward.");
        this.WarnIfTooLong(owner, KittyCard.NameLetters);
        return owner;
    }

    /// <summary>How the search for a friend's house went, and a choice when they have more than one.</summary>
    private void DrawFriendHouses(KittyCard card)
    {
        var houses = this.plugin.FriendHouses;
        if (houses.Status.Length > 0)
        {
            using var colour = ImRaii.PushColor(ImGuiCol.Text, this.Theme.Soft);
            ImGui.TextWrapped(houses.Status);
        }

        // Usually they're all sorted into dens. This is only for when the game didn't say which is which.
        if (houses.Found.Count < 2 || houses.Found.All(h => h.Kind != EstateKind.Unknown)) return;
        for (var i = 0; i < houses.Found.Count; i++)
        {
            if (i > 0) ImGui.SameLine();
            if (ImGui.Button($"{houses.Found[i].Label}##house{i}")) houses.Found[i].ApplyTo(card);
        }
    }

    /// <summary>Says who else is saved at this address, because FC mates can share a house.</summary>
    private void DrawNeighbours(KittyCard card)
    {
        var others = this.plugin.LivingAt(card).Where(c => c.Id != card.Id).Select(c => c.Name).ToList();
        if (others.Count > 0) this.SoftText(this.Fit($"Also saved here: {string.Join(", ", others)}", ImGui.GetContentRegionAvail().X));
    }

    /// <summary>Click a colour to open the colour wheel, or type RGB or hex numbers there.</summary>
    private void DrawColourPickers(KittyCard card)
    {
        var c = card.Colours;
        var left = ImGui.GetCursorPosX();
        var lizard = Labels.IsLizard(card.Coat);
        c.Fur = Colour(lizard ? "Scales" : "Fur", c.Fur);
        ImGui.SameLine(left + (150 * Scale));
        c.Markings = Colour(lizard ? "Spots" : "Markings", c.Markings);
        ImGui.SameLine(left + (275 * Scale));
        c.Muzzle = Colour(lizard ? "Chin" : "Muzzle", c.Muzzle);
        c.Ears = Colour(lizard ? "Horns" : "Ears and nose", c.Ears);
        ImGui.SameLine(left + (150 * Scale));
        c.Eyes = Colour("Eyes", c.Eyes);

        if (ImGui.Button("Surprise me!")) c.Surprise(Random.Shared);
        Tip("Roll a random mix of colours");
        ImGui.SameLine();
        var shimmer = c.Shimmer;
        if (ImGui.Checkbox("Rainbow shimmer", ref shimmer)) c.Shimmer = shimmer;
        Tip("The main colour slowly drifts through the rainbow");
    }

    private static uint Colour(string label, uint rgb)
    {
        var picked = Theme.Hex(rgb).AsVector3();
        if (!ImGui.ColorEdit3(label, ref picked, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.PickerHueWheel)) return rgb;
        picked = Vector3.Clamp(picked, Vector3.Zero, Vector3.One) * 255;
        return ((uint)MathF.Round(picked.X) << 16) | ((uint)MathF.Round(picked.Y) << 8) | (uint)MathF.Round(picked.Z);
    }

    /// <summary>Unlocked accessories can be picked. Locked ones show the purr level they need.</summary>
    private void DrawAccessoryCombo(KittyCard card)
    {
        using var combo = ImRaii.Combo("Accessory", Labels.Of(card.Accessory));
        if (!combo.Success) return;
        foreach (var accessory in Enum.GetValues<Accessory>())
        {
            var unlocked = Labels.IsUnlocked(accessory, card.Visits);
            var label = unlocked ? Labels.Of(accessory) : $"{Labels.Of(accessory)} (needs {Labels.Needs(accessory)})";
            using var locked = ImRaii.Disabled(!unlocked);
            if (ImGui.Selectable(label, accessory == card.Accessory)) card.Accessory = accessory;
        }
    }

    private void DrawWorldCombo(KittyCard card)
    {
        using var combo = ImRaii.Combo("World", this.plugin.WorldName(card.World), ImGuiComboFlags.HeightLarge);
        if (!combo.Success) return;
        if (ImGui.IsWindowAppearing())
        {
            this.worldSearch = "";
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(-1);
        TextBox("##world", "Type to search", ref this.worldSearch, 30);
        var dc = "";
        foreach (var world in this.plugin.Worlds)
        {
            var s = this.worldSearch.Trim();
            if (s.Length > 0 && !world.Name.Contains(s, StringComparison.OrdinalIgnoreCase) && !world.DataCenter.Contains(s, StringComparison.OrdinalIgnoreCase)) continue;
            if (dc != world.DataCenter) this.SoftText(dc = world.DataCenter);
            if (ImGui.Selectable($"   {world.Name}##{world.Id}", world.Id == card.World)) card.World = world.Id;
        }
    }

    // ---- trips to another data center --------------------------------------------------------------

    private void DrawConfirm()
    {
        if (this.plugin.AwaitingConfirm is not { } trip) return;
        if (!ImGui.IsPopupOpen(ConfirmPopup)) ImGui.OpenPopup(ConfirmPopup);

        var centre = ImGui.GetWindowPos() + (ImGui.GetWindowSize() / 2);
        ImGui.SetNextWindowPos(centre, ImGuiCond.Appearing, new Vector2(0.5f));
        using var popup = ImRaii.PopupModal(trip.Title + ConfirmPopup, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove);
        if (!popup.Success) return;

        ImGui.Text(trip.Question);
        if (trip.Detail.Length > 0) this.SoftText(trip.Detail);

        ImGui.Spacing();
        var button = new Vector2(120, 34) * Scale;
        if (this.AccentButton("Let's go!", button))
        {
            this.plugin.AwaitingConfirm = null;
            trip.Go();
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button("Stay here", button))
        {
            this.plugin.AwaitingConfirm = null;
            ImGui.CloseCurrentPopup();
        }
    }

    // ---- small helpers -----------------------------------------------------------------------------

    private uint CurrentOrFirstWorld() =>
        Plugin.PlayerState.IsLoaded ? Plugin.PlayerState.CurrentWorld.RowId : this.plugin.Worlds.FirstOrDefault()?.Id ?? 0;

    private void Tell(string message)
    {
        this.status = message;
        this.statusUntil = ImGui.GetTime() + 5;
    }

    private void CountPet()
    {
        this.Config.TotalPets++;
        this.Config.Save();
    }

    private void FloatingHearts(ImDrawListPtr dl, Vector2 centre, float size, double secondsLeft)
    {
        if (secondsLeft <= 0) return;
        var progress = 1f - (float)(secondsLeft / 2);
        for (var i = 0; i < 3; i++)
        {
            var p = Math.Clamp((progress * 1.4f) - (i * 0.2f), 0f, 1f);
            if (p is <= 0f or >= 1f) continue;
            var x = ((i - 1) * 0.28f) + (MathF.Sin((p * 7) + i) * 0.06f);
            CatPainter.Heart(dl, centre + (new Vector2(x, -0.12f - (p * 0.45f)) * size), size * 0.17f, ImGui.GetColorU32(Theme.Hex(0xF2607D, 1f - p)));
        }
    }

    private void SoftText(string text)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Text, this.Theme.Soft);
        ImGui.Text(text);
    }

    private bool AccentButton(string label, Vector2 size)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Button, this.Theme.Accent).Push(ImGuiCol.ButtonHovered, this.Theme.AccentHover).Push(ImGuiCol.Text, this.Theme.OnAccent);
        return ImGui.Button(label, size);
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    private string Fit(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        while (text.Length > 1 && ImGui.CalcTextSize(text + "...").X > width) text = text[..^1];
        return text.TrimEnd() + "...";
    }

    private static int NumberField(string label, int value, int min, int max, float width)
    {
        ImGui.SetNextItemWidth(width);
        ImGui.InputInt(label, ref value, 1, 5);
        return Math.Clamp(value, min, max);
    }

    private void EnumCombo<T>(string label, T value, IEnumerable<T> options, Func<T, string> name, Action<T> pick)
    {
        using var combo = ImRaii.Combo(label, name(value));
        if (!combo.Success) return;
        foreach (var option in options)
            if (ImGui.Selectable(name(option), EqualityComparer<T>.Default.Equals(option, value))) pick(option);
    }
}
