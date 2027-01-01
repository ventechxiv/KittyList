using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Lumina.Excel;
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
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private static readonly string[] CommandNames = ["/kitty", "/kl", "/kittylist"];

    // Leaving and coming back within this time is still the same visit.
    private static readonly TimeSpan SameVisit = TimeSpan.FromMinutes(30);

    private readonly WindowSystem windows = new("KittyList");
    private readonly BookWindow book;
    private readonly WhatsNewWindow whatsNew;
    private readonly BirthdayWindow birthdays;
    private readonly CalendarWindow calendar;
    private readonly Random random = new();
    private DateTime nextCheckUtc;
    private DateTime travelStartedUtc;
    private KittyCard? standingAt;

    // Whose place we last pounced to, so the right friend gets the stamp when several share an FC house.
    private Guid? headingTo;

    // A friend to visit once we reach their world, and whether to go there through the ward.
    private KittyCard? friendAfterWorldTrip;
    private bool thenThroughWard;

    // The friend we're looking up on the friend list before teleporting.
    private KittyCard? findingFriend;
    private DateTime findingSinceUtc;
    private DateTime friendsChangedUtc;
    private DateTime nextFindUtc;
    private int friendsSeen;

    // The friend we're teleporting to right now.
    private KittyCard? teleportingToFriend;
    private DateTime idleSinceUtc;
    private bool sawLoadingScreen;

    public Configuration Config { get; }
    public Lifestream Lifestream { get; }
    public FriendHouses FriendHouses { get; }
    public List<WorldInfo> Worlds { get; }

    /// <summary>Where we're travelling right now, for the footer. Null when idle.</summary>
    public string? TravellingTo { get; private set; }

    /// <summary>A trip waiting for a yes: to another data center, or any trip if the setting is on.</summary>
    public PendingTrip? AwaitingConfirm { get; set; }

    public sealed record PendingTrip(string Title, string Question, string Detail, System.Action Go);

    public Plugin()
    {
        this.Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.Config.Cards.ForEach(c => c.Tidy());
        this.Lifestream = new Lifestream(PluginInterface, Log);
        this.FriendHouses = new FriendHouses(GameGui, Log);
        this.Worlds = DataManager.GetExcelSheet<World>()
            .Where(w => w.IsPublic && w.DataCenter.RowId != 0)
            .Select(w => new WorldInfo(w.RowId, w.Name.ToString(), w.DataCenter.RowId, DataCenterName(w)))
            .OrderBy(w => w.DataCenter).ThenBy(w => w.Name).ToList();

        this.book = new BookWindow(this);
        this.windows.AddWindow(this.book);
        this.birthdays = new BirthdayWindow(this);
        this.windows.AddWindow(this.birthdays);
        this.calendar = new CalendarWindow(this.Config, this.book.Find);
        this.windows.AddWindow(this.calendar);
        this.whatsNew = new WhatsNewWindow(this.Config);
        this.windows.AddWindow(this.whatsNew);
        this.whatsNew.ShowIfUpdated(typeof(Plugin).Assembly.GetName().Version ?? new Version(1, 0));

        foreach (var name in CommandNames)
        {
            CommandManager.AddHandler(name, new CommandInfo(this.OnCommand)
            {
                HelpMessage = "Open KittyList (or type /kl). Add a friend's name to pounce there, or: home, fc, apartment, shared, zoomies, add (your targeted friend), save <name>, stop, calendar, birthdays, changelog.",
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
        this.LeavePlace();
        foreach (var name in CommandNames) CommandManager.RemoveHandler(name);
    }

    /// <summary>
    /// The name players use, like Crystal. The game's main column now says Aether for all of North America, because those
    /// worlds can be visited without logging out. Lumina hasn't named the column with the old names yet, so look for both.
    /// </summary>
    private static string DataCenterName(World world)
    {
        var column = typeof(World).GetProperty("LogicalDataCenter") ?? typeof(World).GetProperty("Unknown0");
        var id = column?.GetValue(world) switch { byte number => number, RowRef<WorldDCGroupType> link => link.RowId, _ => 0u };
        var name = DataManager.GetExcelSheet<WorldDCGroupType>().GetRowOrDefault(id)?.Name.ToString();
        return id != 0 && !string.IsNullOrEmpty(name) ? name : world.DataCenter.ValueNullable?.Name.ToString() ?? "?";
    }

    public string WorldName(uint id) => this.Worlds.FirstOrDefault(w => w.Id == id)?.Name ?? "Unknown world";

    // ---- travelling --------------------------------------------------------------------------------

    public void Pounce(KittyCard card)
    {
        if (!this.ReadyToTravel()) return;
        if (this.Lifestream.CanVisit(this.WorldName(card.World)) == false)
        {
            this.Say($"{card.Name} lives on {this.WorldName(card.World)}, and your character can't visit that world.");
            return;
        }

        card = card.Clone(); // So changing the card on the way doesn't change where we're going.
        if (!this.IsSameDataCenter(card) || (this.Config.ConfirmPounce && !this.IsAtAddress(card)))
        {
            this.Ask(this.IsSameDataCenter(card)
                ? new PendingTrip("Ready to pounce?", $"Pounce to {card.Name}?", card.IsDenAGuess() ? "Goes to their own house if they have one. Pick a Den under Edit to choose." : Labels.Address(card, this.WorldName(card.World)), () => this.PounceNow(card))
                : new PendingTrip("Long trip!", $"{card.Name} lives on another data center.", $"Going to {this.WorldName(card.World)} logs you out and back in.", () => this.PounceNow(card)));
            return;
        }

        this.PounceNow(card);
    }

    /// <summary>Shows the "are you sure?" box in the book.</summary>
    private void Ask(PendingTrip trip)
    {
        this.AwaitingConfirm = trip;
        this.book.Show();
    }

    private void PounceNow(KittyCard card)
    {
        if (!this.ReadyToTravel()) return;
        this.headingTo = card.Id;
        if (this.IsAtAddress(card))
        {
            this.Say($"You're already at {card.Name}'s place!");

            // FC mates can share a house, so this can be a visit to somebody new.
            if (!this.IsStandingAt(card) && this.Config.Cards.Find(c => c.Id == card.Id) is { } saved)
            {
                this.standingAt = card.Clone();
                this.StampVisit(saved, DateTime.UtcNow);
            }

            return;
        }

        var mystery = card.FriendEstate == EstateKind.Shared && card.DenOwner.Length == 0;
        if (card.Kind is CardKind.Friend or CardKind.FreeCompany && !mystery && this.IsSameDataCenter(card)) this.FindFriend(card);
        else this.GoThroughWard(card);
    }

    /// <summary>True even when we came to see somebody else who lives there.</summary>
    private bool IsAtAddress(KittyCard card) => this.standingAt?.SameAddress(card) == true;

    private bool IsStandingAt(KittyCard card) => this.standingAt is { } here && here.Id == card.Id && here.SameAddress(card);

    /// <summary>First step of an estate teleport. The game may still have to load the friend list, so this takes a moment.</summary>
    private void FindFriend(KittyCard card)
    {
        this.FriendHouses.Reset();
        this.BeginTrip(card.Name);
        this.findingFriend = card;
        this.findingSinceUtc = this.friendsChangedUtc = DateTime.UtcNow;
        this.friendsSeen = this.FriendHouses.FriendsLoaded;
        if (this.FriendHouses.TeleportCommand(card) == null) this.FriendHouses.LoadFriendList();
    }

    private void KeepFindingFriend(DateTime now)
    {
        if (this.findingFriend is not { } card || now < this.nextFindUtc) return;
        this.nextFindUtc = now.AddSeconds(0.1);

        // Wait until the list stops growing, so we never mix up two friends with similar names.
        var loaded = this.FriendHouses.FriendsLoaded;
        if (loaded != this.friendsSeen)
        {
            this.friendsSeen = loaded;
            this.friendsChangedUtc = now;
        }

        if (now - this.friendsChangedUtc < TimeSpan.FromSeconds(0.5)) return;
        if (this.FriendHouses.TeleportCommand(card) is { } command)
        {
            this.TeleportToFriend(card, command);
        }
        else if (now - this.findingSinceUtc > TimeSpan.FromSeconds(6))
        {
            Log.Information($"No estate teleport: {loaded} friends loaded, friend list usable: {this.FriendHouses.FriendListWorks}, card kind: {card.Kind}");
            this.EndTrip();
            if (card.FriendEstate == EstateKind.Shared || (card.Kind == CardKind.FreeCompany && loaded > 0))
            {
                // The owner isn't a friend, or the card is named after the FC.
                this.GoThroughWard(card);
                return;
            }

            if (this.FriendHouses.FriendListWorks && loaded > 0)
            {
                // Probably a house from Lifestream or a paw code. Never walk there without asking.
                this.Say($"I can't find {card.Name} on your friend list. If they are your friend, check their character name and world under Edit.");
                this.Ask(new PendingTrip("Go on foot?", $"{card.Name} isn't on your friend list. Go through the ward instead?", Labels.Address(card, this.WorldName(card.World)), () => this.GoThroughWard(card)));
                return;
            }

            this.Say(this.FriendHouses.FriendListWorks ? "Your friend list hasn't loaded. Open it once, then pounce again." : "The friend list can't be used right now, so I can't teleport to friends.");
            this.Say($"To go there on foot instead, right-click their card and pick \"{Labels.WardOption(card)}\".");
        }
    }

    /// <summary>Travels to the saved address: teleport to the ward, then walk to the plot.</summary>
    private void GoThroughWard(KittyCard card)
    {
        if (!this.ReadyToTravel()) return;
        this.headingTo = card.Id;
        if (card.World != PlayerState.CurrentWorld.RowId)
        {
            // If Lifestream can't change worlds, it would walk to the same plot on this world. So make sure we get there first.
            this.BeginTrip(card.Name);
            this.ChangeWorldFor(card, throughWard: true);
            return;
        }

        if (this.Lifestream.GoTo(card)) this.BeginTrip(card.Name);
        else this.CouldNotStart(card.Name);
    }

    /// <summary>The right-click option. Asks first if the setting is on.</summary>
    public void WalkThroughWard(KittyCard card)
    {
        if (!this.ReadyToTravel()) return;
        card = card.Clone();
        if (this.Config.ConfirmPounce) this.Ask(new PendingTrip("Ready to go?", $"Go to {card.Name} through the ward?", Labels.Address(card, this.WorldName(card.World)), () => this.GoThroughWard(card)));
        else this.GoThroughWard(card);
    }

    /// <summary>Straight to the house, like Estate Teleportation on the friend list.</summary>
    private void TeleportToFriend(KittyCard card, string command)
    {
        this.BeginTrip(card.Name);
        if (card.World != PlayerState.CurrentWorld.RowId)
        {
            // Estate teleports only work on the friend's own world, so go there first.
            this.ChangeWorldFor(card, throughWard: false);
            return;
        }

        Log.Information("Asking Lifestream for an estate teleport");
        if (this.Lifestream.Command(command))
        {
            this.teleportingToFriend = card;
            return;
        }

        this.EndTrip();
        this.CouldNotStart(card.Name);
    }

    /// <summary>First half of a trip to another world. <see cref="FollowTrip"/> does the rest once we arrive.</summary>
    private void ChangeWorldFor(KittyCard card, bool throughWard)
    {
        if (this.Lifestream.ChangeWorld(card.World))
        {
            this.friendAfterWorldTrip = card;
            this.thenThroughWard = throughWard;
            return;
        }

        this.EndTrip();
        this.CouldNotStart(this.WorldName(card.World));
    }

    private void CouldNotStart(string label) => this.Say($"Lifestream couldn't start the trip to {label}. Please try again in a moment.");

    public void GoHome() => this.Shortcut(this.Lifestream.GoHome, "your home");

    public void GoToFreeCompany() => this.Shortcut(this.Lifestream.GoToFreeCompany, "the FC house");

    public void GoToApartment() => this.Shortcut(this.Lifestream.GoToApartment, "your apartment");

    /// <summary>A house you're a tenant of.</summary>
    public void GoToShared()
    {
        if (this.Lifestream.HasShared() == false) this.Say("You aren't a tenant in anybody's house yet.");
        else this.Shortcut(this.Lifestream.GoToShared, "your shared estate");
    }

    /// <summary>A random friend's house, but only ones you can reach without logging out.</summary>
    public void Zoomies()
    {
        var dc = this.DataCenterOf(PlayerState.CurrentWorld.RowId);
        var options = this.Config.Cards.Where(c => c.Kind == CardKind.Friend && c.Id != this.standingAt?.Id && !this.IsAtAddress(c) && this.DataCenterOf(c.World) == dc).ToList();
        if (options.Count == 0) this.Say("No other friends near enough to zoom to yet.");
        else this.Pounce(options[this.random.Next(options.Count)]);
    }

    public void StopTravel()
    {
        this.Lifestream.Stop();
        this.EndTrip();
    }

    private void Shortcut(Func<bool> go, string label)
    {
        if (!this.ReadyToTravel()) return;

        // Your own places are on your home world, so Lifestream goes back there first.
        var home = PlayerState.HomeWorld.RowId;
        if (this.DataCenterOf(home) != this.DataCenterOf(PlayerState.CurrentWorld.RowId)) this.Ask(new PendingTrip("Long trip!", $"Travel back to {label}?", $"Going to {this.WorldName(home)} logs you out and back in.", Go));
        else if (this.Config.ConfirmPounce) this.Ask(new PendingTrip("Ready to go?", $"Teleport to {label}?", "", Go));
        else Go();

        void Go()
        {
            if (!this.ReadyToTravel()) return;
            if (go()) this.BeginTrip(label);
            else this.CouldNotStart(label);
        }
    }

    private void BeginTrip(string label)
    {
        this.TravellingTo = label;
        this.travelStartedUtc = this.idleSinceUtc = DateTime.UtcNow;
        this.findingFriend = null;
        this.friendAfterWorldTrip = null;
        this.teleportingToFriend = null;
        this.sawLoadingScreen = false;
    }

    private void EndTrip()
    {
        this.TravellingTo = null;
        this.findingFriend = null;
        this.friendAfterWorldTrip = null;
        this.teleportingToFriend = null;
    }

    /// <summary>Notices when a trip is over, and starts the second half of trips to a friend on another world.</summary>
    private void FollowTrip(DateTime now)
    {
        // Give Lifestream a few seconds to start before deciding the trip is over.
        if (this.TravellingTo == null || this.findingFriend != null || now - this.travelStartedUtc < TimeSpan.FromSeconds(4)) return;
        if (this.Lifestream.IsBusy())
        {
            this.idleSinceUtc = now;
            return;
        }

        if (this.friendAfterWorldTrip is { } friend)
        {
            if (PlayerState.IsLoaded && PlayerState.CurrentWorld.RowId == friend.World && !IsLoading())
            {
                this.EndTrip();
                if (this.thenThroughWard) this.GoThroughWard(friend);
                else this.FindFriend(friend);
            }
            else if (now - this.idleSinceUtc > TimeSpan.FromSeconds(20))
            {
                this.EndTrip();
                this.Say($"I didn't make it to {this.WorldName(friend.World)}, so I stopped the trip to {friend.Name}.");
            }

            return;
        }

        if (this.teleportingToFriend is { } missed && !this.sawLoadingScreen)
            this.Say($"I couldn't teleport straight to {missed.Name}'s house. Right-click their card and pick \"{Labels.WardOption(missed)}\" to try it that way.");
        this.EndTrip();
    }

    private static bool IsLoading() => Condition[ConditionFlag.BetweenAreas] || Condition[ConditionFlag.BetweenAreas51];

    private bool ReadyToTravel()
    {
        if (!this.Lifestream.Available) this.Say("I need the Lifestream plugin to travel. Please install or enable it.");
        else if (!PlayerState.IsLoaded) this.Say("Log in to a character first.");
        else if (this.Lifestream.IsBusy()) this.Say("Already on the move! Use /kitty stop to cancel.");
        else return true;
        return false;
    }

    public bool IsSameDataCenter(KittyCard card) => PlayerState.IsLoaded && this.DataCenterOf(card.World) == this.DataCenterOf(PlayerState.CurrentWorld.RowId);

    private uint DataCenterOf(uint world) => this.Worlds.FirstOrDefault(w => w.Id == world)?.DataCenterId ?? 0;

    // ---- saving places -----------------------------------------------------------------------------

    /// <summary>A new card for the plot you're standing on, or explains why it can't.</summary>
    public KittyCard? CardForHere(out string problem)
    {
        problem = this.Lifestream.Available
            ? "Stand on the house's plot first, then try again."
            : "KittyList needs the Lifestream plugin to see which plot you're on.";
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
        if (this.Config.Cards.Any(c => c.World == world && (c.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || c.FriendName.Equals(name, StringComparison.OrdinalIgnoreCase))))
        {
            problem = $"{name} is already in your book.";
            return null;
        }

        return new KittyCard { Name = name, FriendName = name, World = world, Coat = this.RandomLook(Labels.LooksForRace(target.Customize[(int)CustomizeIndex.Race])) };
    }

    /// <summary>Asks the game where the targeted friend lives, and fills in the card when it answers.</summary>
    public unsafe void FindHouseOfTarget(KittyCard card)
    {
        var id = Targets.Target is IPlayerCharacter target ? ((Character*)target.Address)->ContentId : 0;
        this.FriendHouses.Look(card, id);
    }

    /// <summary>Always a kitty. Add target gives Viera a bunny and Au Ra a lizard instead.</summary>
    public Coat RandomCoat() => this.RandomLook(Labels.Kitties);

    private Coat RandomLook(Coat[] looks) => looks[this.random.Next(looks.Length)];

    /// <summary>Everybody in the book who has a den at this address. FC mates can share one.</summary>
    public List<KittyCard> LivingAt(KittyCard address) => this.Config.Cards.Where(c => Dens.Places(c).Any(p => p.SameAddress(address))).ToList();

    /// <summary>Brings in houses from Lifestream's own address book, skipping any already here.</summary>
    public int ImportFromLifestream()
    {
        var added = 0;
        foreach (var entry in this.Lifestream.AddressBook())
        {
            var card = KittyCard.FromLifestream(entry);
            if (this.LivingAt(card).Count > 0) continue;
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
        if (this.teleportingToFriend != null && IsLoading()) this.sawLoadingScreen = true;

        var now = DateTime.UtcNow;
        this.KeepFindingFriend(now);
        if (now < this.nextCheckUtc) return;
        this.nextCheckUtc = now.AddSeconds(2);

        this.FollowTrip(now);

        // Don't keep asking about a trip after logging out. It could start from somewhere else entirely.
        if (!PlayerState.IsLoaded)
        {
            this.AwaitingConfirm = null;
            this.LeavePlace();
        }

        this.CheckBirthdays();
        if (!PlayerState.IsLoaded || !this.Lifestream.Available) return;

        var world = PlayerState.CurrentWorld.RowId;
        var places = this.Config.Cards.Where(c => c.World == world).SelectMany(Dens.Places).Where(this.IsHere).ToList();
        var here = places.Find(this.IsStandingAt) ?? places.Find(p => p.Id == this.headingTo) ?? places.FirstOrDefault();
        var arrived = here != null && !this.IsStandingAt(here);
        if (here == null)
        {
            this.LeavePlace();
            return;
        }

        this.standingAt = here.Clone();
        var card = this.Config.Cards.First(c => c.Id == here.Id);
        if (arrived) this.StampVisit(card, now);
        else card.LastVisitUtc = now; // Still here, so a long stay counts as one visit. Saved when we leave.
    }

    private void LeavePlace()
    {
        if (this.standingAt == null) return;
        this.standingAt = null;
        this.Config.Save();
    }

    /// <summary>Lifestream mixes up FC rooms and apartments with the same number, so check we're really in an apartment.</summary>
    private unsafe bool IsHere(KittyCard place)
    {
        if (!this.Lifestream.IsHere(place)) return false;
        if (!place.IsApartment) return true;
        var housing = HousingManager.Instance();
        return housing != null && housing->GetCurrentPlot() < 0;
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

    // ---- birthdays ---------------------------------------------------------------------------------

    /// <summary>Throws the party once a day, as soon as you're logged in and out of the loading screen.</summary>
    private void CheckBirthdays()
    {
        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!this.Config.BirthdayAlerts || this.Config.LastBirthdayAlert == today || !PlayerState.IsLoaded) return;
        if (IsLoading() || Condition[ConditionFlag.InCombat] || Condition[ConditionFlag.BoundByDuty]) return;

        var kitties = this.BirthdaysToday();
        if (kitties.Count == 0) return;
        this.Config.LastBirthdayAlert = today;
        this.Config.Save();
        this.birthdays.Celebrate(kitties);
        if (this.Config.ChatMeows) this.Say($"Mrrp! It's {string.Join(" and ", kitties.Select(c => c.Name))}'s birthday today. Happy birthday!");
    }

    public void ToggleCalendar() => this.calendar.Toggle();

    private void ShowBirthdays()
    {
        var kitties = this.BirthdaysToday();
        if (kitties.Count == 0) this.Say("No birthdays today. You can add them under Edit.");
        this.birthdays.Celebrate(kitties);
    }

    private List<KittyCard> BirthdaysToday() => this.Config.Cards.Where(c => c.IsBirthday(DateTime.Today)).ToList();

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
            case "apartment" or "appartment": this.GoToApartment(); return;
            case "shared": this.GoToShared(); return;
            case "zoomies" or "zoomie": this.Zoomies(); return;
            case "stop": this.StopTravel(); return;
            case "add": this.AddTarget(); return;
            case "birthdays" or "birthday": this.ShowBirthdays(); return;
            case "calendar" or "calender" or "calander": this.ToggleCalendar(); return;
            case "changelog": this.whatsNew.ShowAll(); return;
        }

        if (args.Equals("save", StringComparison.OrdinalIgnoreCase))
        {
            this.Say("Add a name, like /kitty save Miso.");
            return;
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
        if (this.CardForHere(out var problem) is not { } card)
        {
            this.Say(problem);
            return;
        }

        if (name.Length > KittyCard.NameLetters)
        {
            this.Say($"That name is too long. It can have up to {KittyCard.NameLetters} letters.");
            return;
        }

        card.Name = name;
        card.Tidy();
        var neighbours = this.LivingAt(card);
        if (neighbours.Find(c => FriendTeleport.SamePerson(c, card)) is { } known)
        {
            this.Say($"That house is already saved for {known.Name}.");
            return;
        }

        this.Config.Cards.Add(card);
        this.Config.Save();
        this.Say($"Saved {card.Name}: {Labels.Address(card, this.WorldName(card.World))}.");
        if (neighbours.Count > 0) this.Say($"{string.Join(" and ", neighbours.Select(c => c.Name))} {(neighbours.Count == 1 ? "is" : "are")} saved there too.");
    }

    /// <summary>Exact name wins, then names that start with the text, then names that contain it, then character names.</summary>
    public static List<KittyCard> FindByName(List<KittyCard> cards, string text)
    {
        Func<KittyCard, bool>[] tests =
        [
            c => c.Name.Equals(text, StringComparison.OrdinalIgnoreCase),
            c => c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase),
            c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase),
            c => c.FriendName.Contains(text, StringComparison.OrdinalIgnoreCase),
        ];
        return tests.Select(t => cards.Where(t).ToList()).FirstOrDefault(m => m.Count > 0) ?? [];
    }
}
