using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Lumina.Excel.Sheets;
using KittyList.Core;
using KittyList.Windows;

namespace KittyList;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private static readonly string[] CommandNames = ["/kitty", "/kittylist"];

    // Leaving and coming back within this time is still the same visit.
    private static readonly TimeSpan SameVisit = TimeSpan.FromMinutes(30);

    private readonly WindowSystem windows = new("KittyList");
    private readonly BookWindow book;
    private readonly WhatsNewWindow whatsNew;
    private readonly Random random = new();
    private DateTime nextCheckUtc;
    private DateTime travelStartedUtc;
    private Guid? standingAt;

    public Configuration Config { get; }
    public Lifestream Lifestream { get; }
    public FriendHouses FriendHouses { get; }
    public List<WorldInfo> Worlds { get; }

    /// <summary>Where we're travelling right now, for the footer. Null when idle.</summary>
    public string? TravellingTo { get; private set; }

    /// <summary>A trip to another data center, waiting for a yes because it logs you out.</summary>
    public KittyCard? AwaitingConfirm { get; set; }

    public Plugin()
    {
        this.Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Config.Cards.ForEach(c => c.Tidy());
        this.Lifestream = new Lifestream(PluginInterface, Log);
        this.FriendHouses = new FriendHouses(GameGui, Log);
        this.Worlds = DataManager.GetExcelSheet<World>()
            .Where(w => w.IsPublic && w.DataCenter.RowId != 0)
            .Select(w => new WorldInfo(w.RowId, w.Name.ToString(), w.DataCenter.RowId, w.DataCenter.ValueNullable?.Name.ToString() ?? "?"))
            .OrderBy(w => w.DataCenter).ThenBy(w => w.Name).ToList();

        this.book = new BookWindow(this);
        this.windows.AddWindow(this.book);
        this.whatsNew = new WhatsNewWindow(this.Config);
        this.windows.AddWindow(this.whatsNew);
        this.whatsNew.ShowIfUpdated(typeof(Plugin).Assembly.GetName().Version ?? new Version(1, 0));

        foreach (var name in CommandNames)
        {
            CommandManager.AddHandler(name, new CommandInfo(this.OnCommand)
            {
                HelpMessage = "Open KittyList. Add a friend's name to pounce there, or: home, fc, apartment, zoomies, add (your targeted friend), save <name>, stop, changelog.",
                ShowInHelp = name == CommandNames[0],
            });
        }

        PluginInterface.UiBuilder.Draw += this.windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.book.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += this.book.Toggle;
        Framework.Update += this.OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= this.OnUpdate;
        PluginInterface.UiBuilder.Draw -= this.windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= this.book.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= this.book.Toggle;
        this.windows.RemoveAllWindows();
        foreach (var name in CommandNames) CommandManager.RemoveHandler(name);
    }

    public string WorldName(uint id) => this.Worlds.FirstOrDefault(w => w.Id == id)?.Name ?? "Unknown world";

    // ---- travelling --------------------------------------------------------------------------------

    public void Pounce(KittyCard card)
    {
        if (!this.ReadyToTravel()) return;
        if (this.DataCenterOf(card.World) != this.DataCenterOf(PlayerState.CurrentWorld.RowId))
        {
            this.AwaitingConfirm = card;
            this.book.IsOpen = true;
            return;
        }

        this.PounceNow(card);
    }

    public void PounceNow(KittyCard card)
    {
        this.AwaitingConfirm = null;
        if (this.ReadyToTravel() && this.Lifestream.GoTo(card)) this.BeginTrip(card.Name);
    }

    public void GoHome() => this.Shortcut(this.Lifestream.GoHome, "home");

    public void GoToFreeCompany() => this.Shortcut(this.Lifestream.GoToFreeCompany, "the FC house");

    public void GoToApartment() => this.Shortcut(this.Lifestream.GoToApartment, "your apartment");

    /// <summary>A random friend's house, but only ones that don't need a data center trip.</summary>
    public void Zoomies()
    {
        var dc = this.DataCenterOf(PlayerState.CurrentWorld.RowId);
        var options = this.Config.Cards.Where(c => c.Kind == CardKind.Friend && c.Id != this.standingAt && this.DataCenterOf(c.World) == dc).ToList();
        if (options.Count == 0) this.Say("No other friends on this data center to zoom to yet.");
        else this.Pounce(options[this.random.Next(options.Count)]);
    }

    public void StopTravel()
    {
        this.Lifestream.Stop();
        this.TravellingTo = null;
    }

    private void Shortcut(Func<bool> go, string label)
    {
        if (this.ReadyToTravel() && go()) this.BeginTrip(label);
    }

    private void BeginTrip(string label)
    {
        this.TravellingTo = label;
        this.travelStartedUtc = DateTime.UtcNow;
    }

    private bool ReadyToTravel()
    {
        if (!this.Lifestream.Available) this.Say("I need the Lifestream plugin to travel. Please install or enable it.");
        else if (!PlayerState.IsLoaded) this.Say("Log in to a character first.");
        else if (this.Lifestream.IsBusy()) this.Say("Already on the move! Use /kitty stop to cancel.");
        else return true;
        return false;
    }

    private uint DataCenterOf(uint world) => this.Worlds.FirstOrDefault(w => w.Id == world)?.DataCenterId ?? 0;

    // ---- saving places -----------------------------------------------------------------------------

    /// <summary>A new card for the plot you're standing on, or null if you aren't on one.</summary>
    public KittyCard? CardForHere()
    {
        if (!PlayerState.IsLoaded || this.Lifestream.CurrentPlot() is not { } here) return null;
        return new KittyCard
        {
            World = PlayerState.CurrentWorld.RowId, District = here.District, Ward = here.Ward, Plot = here.Plot,
            Coat = this.RandomCoat(),
        };
    }

    /// <summary>
    /// Starts a card for the friend you're targeting, or explains why it can't.
    /// This part fills in the name and home world. <see cref="FindHouseOfTarget"/> fills in the address.
    /// </summary>
    public KittyCard? CardForTarget(out string problem)
    {
        problem = "";
        if (!PlayerState.IsLoaded || Targets.Target is not IPlayerCharacter target)
        {
            problem = "Target a friend first, then try again.";
            return null;
        }

        var name = target.Name.TextValue;
        if (!target.StatusFlags.HasFlag(StatusFlags.Friend))
        {
            problem = $"{name} isn't on your friend list.";
            return null;
        }

        var world = target.HomeWorld.RowId;
        if (this.Config.Cards.Any(c => c.World == world && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            problem = $"{name} is already in your book.";
            return null;
        }

        return new KittyCard { Name = name, World = world, Coat = this.RandomCoat() };
    }

    /// <summary>Asks the game where the targeted friend lives, and fills in the card when it answers.</summary>
    public unsafe void FindHouseOfTarget(KittyCard card)
    {
        var id = Targets.Target is IPlayerCharacter target ? ((Character*)target.Address)->ContentId : 0;
        this.FriendHouses.Look(card, id);
    }

    public Coat RandomCoat() => Enum.GetValues<Coat>()[this.random.Next(Enum.GetValues<Coat>().Length)];

    /// <summary>Brings in houses from Lifestream's own address book, skipping any already here.</summary>
    public int ImportFromLifestream()
    {
        var added = 0;
        foreach (var entry in this.Lifestream.AddressBook())
        {
            var card = KittyCard.FromLifestream(entry);
            if (this.Config.Cards.Any(c => c.SameAddress(card))) continue;
            if (card.Name.Length == 0) card.Name = "Mystery kitty";
            card.Coat = this.RandomCoat();
            this.Config.Cards.Add(card);
            added++;
        }

        if (added > 0) this.Config.Save();
        return added;
    }

    // ---- paw stamps --------------------------------------------------------------------------------

    private void OnUpdate(IFramework framework)
    {
        this.FriendHouses.Update();

        var now = DateTime.UtcNow;
        if (now < this.nextCheckUtc) return;
        this.nextCheckUtc = now.AddSeconds(2);

        // Give Lifestream a few seconds to start before deciding the trip is over.
        if (this.TravellingTo != null && now - this.travelStartedUtc > TimeSpan.FromSeconds(4) && !this.Lifestream.IsBusy())
            this.TravellingTo = null;

        if (!PlayerState.IsLoaded || !this.Lifestream.Available) return;

        var world = PlayerState.CurrentWorld.RowId;
        var here = this.Config.Cards.FirstOrDefault(c => c.World == world && this.Lifestream.IsHere(c));
        var arrived = here != null && here.Id != this.standingAt;
        this.standingAt = here?.Id;
        if (arrived) this.StampVisit(here!, now);
    }

    private void StampVisit(KittyCard card, DateTime now)
    {
        var isNew = card.LastVisitUtc is not { } last || now - last > SameVisit;
        card.LastVisitUtc = now;
        if (isNew)
        {
            var before = Labels.PurrLevel(card.Visits);
            card.Visits++;
            var after = Labels.PurrLevel(card.Visits);
            if (this.Config.ChatMeows)
            {
                this.Say(before != after
                    ? $"Mrrp! You reached {card.Name}. Purr level up: {after}! Unlocked: {Labels.Of(Labels.UnlockedAt(card.Visits)).ToLowerInvariant()}."
                    : $"Mrrp! You reached {card.Name}. That's paw stamp number {card.Visits}.");
            }
        }

        this.Config.Save();
    }

    // ---- chat --------------------------------------------------------------------------------------

    public void Say(string message) => Chat.Print(message, "KittyList");

    private void OnCommand(string command, string args)
    {
        args = args.Trim();
        switch (args.ToLowerInvariant())
        {
            case "": this.book.Toggle(); return;
            case "home": this.GoHome(); return;
            case "fc": this.GoToFreeCompany(); return;
            case "apartment": this.GoToApartment(); return;
            case "zoomies": this.Zoomies(); return;
            case "stop": this.StopTravel(); return;
            case "add": this.AddTarget(); return;
            case "changelog": this.whatsNew.ShowAll(); return;
        }

        if (args.StartsWith("save ", StringComparison.OrdinalIgnoreCase))
        {
            this.SaveHere(args[5..].Trim());
            return;
        }

        var matches = FindByName(this.Config.Cards, args);
        if (matches.Count == 1) this.Pounce(matches[0]);
        else if (matches.Count == 0) this.Say($"No kitty called \"{args}\" in your book.");
        else this.Say($"Which one? {string.Join(", ", matches.Take(6).Select(c => c.Name))}");
    }

    private void AddTarget()
    {
        if (this.CardForTarget(out var problem) is not { } card) this.Say(problem);
        else if (!this.book.TryStartCard(card)) this.Say("Finish the card you're editing first.");
    }

    private void SaveHere(string name)
    {
        if (this.CardForHere() is not { } card)
        {
            this.Say("Stand on the house's plot first, then try again.");
            return;
        }

        if (this.Config.Cards.FirstOrDefault(c => c.SameAddress(card)) is { } known)
        {
            this.Say($"That house is already saved as {known.Name}.");
            return;
        }

        card.Name = name;
        card.Tidy();
        this.Config.Cards.Add(card);
        this.Config.Save();
        this.Say($"Saved {card.Name}: {Labels.Address(card, this.WorldName(card.World))}.");
    }

    /// <summary>Exact name wins, then names that start with the text, then names that contain it.</summary>
    public static List<KittyCard> FindByName(List<KittyCard> cards, string text)
    {
        Func<KittyCard, bool>[] tests =
        [
            c => c.Name.Equals(text, StringComparison.OrdinalIgnoreCase),
            c => c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase),
            c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase),
        ];
        return tests.Select(t => cards.Where(t).ToList()).FirstOrDefault(m => m.Count > 0) ?? [];
    }
}
