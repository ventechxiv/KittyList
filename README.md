# KittyList

A kitty address book for FINAL FANTASY XIV. Every house gets its own cat, and clicking **Pounce!** takes you there.

## Installing

1. Start the game with [XIVLauncher](https://goatcorp.github.io/). Dalamud, the plugin system, comes with it.
2. In game, type `/xlsettings` and open **Experimental**. Under **Custom Plugin Repositories**, add both of these.
   Press **+** after each one, then save:
   - KittyList: `https://raw.githubusercontent.com/ventechxiv/KittyList/main/repo.json`
   - Lifestream, which does the travelling: `https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json`
3. Type `/xlplugins`, then search for and install **Lifestream** and **KittyList**.
4. Type `/kitty`.

## Commands

| Command | What it does |
|---|---|
| `/kitty` | Open or close the book |
| `/kitty miso` | Pounce to a friend (part of the name is enough) |
| `/kitty home`, `fc`, `apartment`, `shared` | Your own places |
| `/kitty zoomies` | A random friend's house you can reach without logging out |
| `/kitty add` | Add the friend you're targeting, with their address if the game shares it |
| `/kitty save Miso` | Save the plot you're standing on |
| `/kitty stop` | Cancel the trip |
| `/kitty calendar` | Birthday calendar |
| `/kitty birthdays` | Today's birthdays |
| `/kitty changelog` | What's new |

Short on time? `/kl` does everything `/kitty` does, like `/kl home`. `/kittylist` works too.

## Adding a friend

Target someone on your friend list and click **Add target**. KittyList opens the game's own Estate Teleportation window
for a moment, reads the address, and closes it. It works best when you're both on their home world, and only with the
English game client. Otherwise, fill in the address yourself.

## How Pounce travels

For someone on your friend list, Pounce uses the friend list's Estate Teleportation, so you arrive right at their house.
The game charges the usual teleport fee, and your friend has to allow estate teleports. It finds them by the name on the
card, or by **Character** under **Edit**, so you can give any card a nickname.

If it can't find them on your friend list, it asks before going through the ward instead.

Everything else, and any trip that logs you out, goes to the ward and walks to the plot. To do that for a friend too,
right-click their card and pick **Go through the ward**. Friends with several dens get one option for each.

### Custom colors

Under **Edit**, set **Look** to a custom kitty, bunny or lizard. Click a color to open the color wheel, or type RGB or hex
numbers there. **Surprise me!** rolls a random mix, and **Rainbow shimmer** makes the fur drift through the rainbow.

### More than one den

Friends with several places get a paw button next to **Pounce!** Click it to pick one, or click a heart to choose where
**Pounce!** goes. **Add target** finds a friend's house, apartment and FC house. For friends already in your book, use
**Sniff out their dens** under **Edit**.

The game doesn't list houses a friend is a tenant of, so add those with **+ Shared estate**. If you fill in the owner and
they're on your friend list too, Pounce teleports right there. Otherwise it goes through the ward. It can't take you
inside to an FC room, but you can note the number.

Want a chance to change your mind first? Pick **Turn on asking before a teleport** under **More**. Trips that log you out always ask.

## Accessories

Visit a house to raise its purr level. Each level unlocks one accessory, which you pick under **Edit**.

| Visits | Purr level | Accessory |
|---|---|---|
| 1 | Curious sniff | Bow |
| 5 | Head boops | Bell collar |
| 15 | Lap cat | Scarf |
| 30 | Cuddle buddy | Flower crown |
| 50 | Purrfect bestie | Tiny crown |

On a kitty's birthday, the party hat replaces whatever is on its head.

## Birthdays

Set a birthday under **Edit**. The first time you log in that day, a little party pops up with a button to go visit.
You can turn it off under **More**.

The **Birthdays** button opens a calendar with every kitty on their day. Click one to find their card.

## Privacy

Your book stays on your PC. A paw code contains only the name, character name, kind, look and address of that one
card, never your note, their birthday, your visit count or their other dens. Please ask before sharing someone else's address.

## Please note

Third-party tools are against the FINAL FANTASY XIV terms of service. Use this at your own risk.

## Building it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), and to have started the game once with XIVLauncher.
Double-click `build.bat`, then add the path it prints under **Dev Plugin Locations** in `/xlsettings` > **Experimental**.
To run the tests: `dotnet test --project tests/KittyList.Tests`

- Cat colours, faces and accessories: `Windows/CatPainter.cs`
- Window colours: `Windows/Theme.cs`
- Purr levels and what they unlock: `Core/Models.cs`
- Greetings: top of `Windows/BookWindow.cs`

Licence: MIT.
