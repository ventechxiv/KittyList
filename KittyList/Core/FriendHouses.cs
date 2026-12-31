using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace KittyList.Core;

/// <summary>
/// Finds a friend's address by opening the game's own Estate Teleportation window (the one on the friend list),
/// reading what it shows, and closing it again. It only looks: it never presses anything in that window.
/// </summary>
public sealed unsafe class FriendHouses(IGameGui gui, IPluginLog log)
{
    private const string WindowName = "TeleportHousingFriend";
    private const uint FriendListCommand = 13;
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(8);

    // The list has to stay the same this long, so we don't read it while it's still filling in.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(0.5);

    private KittyCard? card;
    private bool keepFavourite;
    private DateTime startedUtc;
    private DateTime nextLookUtc;
    private DateTime sameSinceUtc;
    private List<Estate> lastSeen = [];

    public bool Searching { get; private set; }

    /// <summary>What to show in the editor. Empty when there's nothing to say.</summary>
    public string Status { get; private set; } = "";

    public List<Estate> Found { get; private set; } = [];

    /// <summary>The Lifestream command that teleports to this friend's house, or null if that isn't possible right now.</summary>
    public string? TeleportCommand(KittyCard friendCard)
    {
        var list = InfoProxyFriendList.Instance();
        if (list == null || !this.FriendListWorks) return null;
        var friends = new List<FriendEntry>();
        foreach (ref readonly var f in list->CharDataSpan) friends.Add(new FriendEntry(f.NameString, f.HomeWorld));
        return FriendTeleport.CommandFor(friendCard, friends);
    }

    /// <summary>The game switches the friend list off at times, for example while visiting another data center.</summary>
    public bool FriendListWorks => ActionManager.Instance()->GetActionStatus(ActionType.MainCommand, FriendListCommand) == 0;

    /// <summary>How many friends the game has loaded so far.</summary>
    public int FriendsLoaded => InfoProxyFriendList.Instance() is var list && list != null ? (int)list->EntryCount : 0;

    /// <summary>Asks the game to load the friend list, the same as opening it does. It can be empty until then.</summary>
    public void LoadFriendList()
    {
        var list = InfoProxyFriendList.Instance();
        if (list != null) list->RequestData();
    }

    /// <summary>Looks up the friend's houses and fills in <paramref name="newCard"/> when the game answers.</summary>
    /// <param name="keep">True for a card that already had an address, so its favourite doesn't change.</param>
    public void Look(KittyCard newCard, ulong contentId, bool keep = false)
    {
        this.Reset();
        var agent = AgentFriendlist.Instance();
        if (contentId == 0 || agent == null || !this.FriendListWorks)
        {
            this.Status = "Can't look up their house right now, so please fill it in below.";
            return;
        }

        // An open window could still show somebody else's house.
        if (gui.GetAddonByName(WindowName).IsVisible)
        {
            this.Status = "Close the Estate Teleportation window, then add them again to fill in their house.";
            return;
        }

        this.card = newCard;
        this.keepFavourite = keep;
        this.startedUtc = this.sameSinceUtc = DateTime.UtcNow;
        this.Searching = true;
        this.Status = "Sniffing out their house...";
        agent->OpenFriendEstateTeleportation(contentId);
    }

    /// <summary>Looks up the places of a friend who's already in the book.</summary>
    public void LookAgain(KittyCard friendCard)
    {
        ulong id = 0;
        var list = InfoProxyFriendList.Instance();
        foreach (var name in FriendTeleport.NamesOf(friendCard))
        {
            if (list == null || id != 0) break;
            foreach (ref readonly var f in list->CharDataSpan)
                if (f.HomeWorld == friendCard.World && f.NameString.Equals(name, StringComparison.OrdinalIgnoreCase)) id = f.ContentId;
        }

        if (id != 0)
        {
            this.Look(friendCard, id, keep: true);
            return;
        }

        this.Reset();
        this.LoadFriendList();
        this.Status = "I can't see them on your friend list yet. Check their character name and world, or try again in a moment.";
    }

    /// <summary>Forgets the current search, for example when the editor closes.</summary>
    public void Reset()
    {
        if (this.Searching)
        {
            // We opened the game's window for this search, so tidy it away.
            var window = (AtkUnitBase*)gui.GetAddonByName(WindowName).Address;
            if (window != null && window->IsVisible) window->Close(true);
        }

        this.card = null;
        this.Searching = false;
        this.Status = "";
        this.Found = [];
        this.lastSeen = [];
    }

    public void Update()
    {
        var now = DateTime.UtcNow;
        if (!this.Searching || this.card == null || now < this.nextLookUtc) return;
        this.nextLookUtc = now.AddSeconds(0.1);

        try
        {
            var window = (AtkUnitBase*)gui.GetAddonByName(WindowName).Address;
            var seen = window != null && window->IsVisible && window->IsReady ? ReadWindow(window) : [];
            if (!seen.SequenceEqual(this.lastSeen))
            {
                this.lastSeen = seen;
                this.sameSinceUtc = now;
            }

            if (seen.Count > 0 && now - this.sameSinceUtc >= SettleTime)
            {
                this.Found = seen;
                var changed = Dens.Fill(this.card, seen, this.keepFavourite);
                this.Searching = false;
                this.Status = seen.Count == 1 ? "Found their den!" : $"Found {seen.Count} dens!";
                if (changed && this.keepFavourite) this.Status += $" The card now says {Labels.Place(this.card)}.";
                window->Close(true);
            }
            else if (now - this.startedUtc > GiveUpAfter)
            {
                this.Fail();
            }
        }
        catch (Exception e)
        {
            log.Warning(e, "Couldn't read the friend's houses");
            this.Fail();
        }
    }

    private void Fail()
    {
        this.Searching = false;
        this.Status = gui.GetAddonByName(WindowName).IsVisible
            ? "I couldn't read the address in the game's window, so I left it open. Copy it in below, then close that window."
            : "No house found, so please fill it in below. (It works best on their home world.)";
    }

    private static List<Estate> ReadWindow(AtkUnitBase* window)
    {
        var values = new List<string>();
        foreach (ref var value in window->AtkValuesSpan)
        {
            if (value.Type is AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString && value.String.HasValue)
                values.Add(value.String.AsReadOnlySeString().ExtractText());
        }

        var estates = EstateText.Read(values);
        if (estates.Count > 0) return estates;

        // Some windows keep their text only in the labels on screen.
        var labels = new List<string>();
        ReadLabels(&window->UldManager, labels, 0);
        return EstateText.Read(labels);
    }

    private static void ReadLabels(AtkUldManager* manager, List<string> into, int depth)
    {
        if (depth > 8) return;
        for (var i = 0; i < manager->NodeListCount; i++)
        {
            var node = manager->NodeList[i];
            if (node == null || !node->IsVisible()) continue;
            if (node->Type == NodeType.Text)
            {
                into.Add(((AtkTextNode*)node)->NodeText.StringPtr.AsReadOnlySeString().ExtractText());
            }
            else if ((ushort)node->Type >= 1000)
            {
                var component = ((AtkComponentNode*)node)->Component;
                if (component != null) ReadLabels(&component->UldManager, into, depth + 1);
            }
        }
    }
}
