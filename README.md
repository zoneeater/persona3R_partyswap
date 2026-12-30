![Party Swap for Persona 3 Reload](docs/banner.png)

# Persona 3 Reload Party Swap

A mod for the PC (Steam) version of Persona 3 Reload. Swap party members in the middle of a battle, and change your party on any floor of Tartarus, much like in Persona 5 Royal.

**Also on [Nexus Mods](https://www.nexusmods.com/persona3reload/mods/136).**

## What it does

**In battle: Tactics, then CHANGE**

![CHANGE in the Tactics menu](docs/tactics.png)

![Picking who steps in](docs/change.png)

- On the main character's turn, swap out anyone else in the party.
- On a party member's own turn, they can swap themselves out.
- A swap uses up that turn. The one who asked for it guards.
- You can't swap out someone who is knocked out, knocked down or has an ailment, and you can't bring in someone who is knocked out.
- The person who stepped in and the person who stepped out each get half of that battle's EXP.
- The new party stays after the battle, and the right people walk behind you.

**In Tartarus: pause menu, Stats, Party**

![The Party button on a Tartarus floor](docs/party.png)

- The game only switches its Party button on at the entrance. This mod switches it on for every floor.
- Take someone out before you add someone. The game lets you pick a fifth person, but not leave the screen with one.
- It stays off while someone is out scouting or the party is split up, and the game's own story limits still apply.

## Settings

Press left or right on the CHANGE screen, or use **Configure Mod** in Reloaded-II.

![The settings page](docs/settings.png)

| Setting | On (default) | Off |
| --- | --- | --- |
| Keep party after battle | Your new party stays | Your original party comes back |
| Members swap themselves | Party members can swap on their own turn | Only the main character can swap |
| Swap uses the turn | The turn ends after a swap | The main character can still act |
| Swapped people earn half | Both sides of a swap get half EXP | Both get a full share |
| Change party on any floor | The Party button works everywhere in Tartarus | Only at the entrance |

## What you need

- Persona 3 Reload on Steam, running in DirectX 12
- [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II), the mod loader
- The mod **Reloaded II Shared Lib: Reloaded.Hooks** (`reloaded.sharedlib.hooks`), which Reloaded-II can download for you

### Which versions of the game?

| Version | Works? |
| --- | --- |
| Steam, build of 2 April 2026 | Yes, tested |
| Later Steam updates | Should work. The mod looks for the game's functions by their code, and stays off if it can't find them all or the game's data has moved |
| Deluxe editions and extra costumes | Should work, not tested |
| Episode Aigis | Not tested |
| Xbox and Game Pass | Unknown |

If the mod can't run on your version, it says so in its log and the game plays as normal.

## Install

1. **Back up your save files.**
2. Download [`p3rpc.partyswap.zip`](download/p3rpc.partyswap.zip) from here, or get it from [Nexus Mods](https://www.nexusmods.com/persona3reload/mods/136?tab=files).
3. Unzip it into the `Mods` folder inside your Reloaded-II folder. You should end up with `Mods/p3rpc.partyswap/ModConfig.json`.
4. Open Reloaded-II, pick Persona 3 Reload, and tick **Party Swap** and **Reloaded.Hooks**.
5. Start the game from Reloaded-II.

## With other mods

- Works with [Insta-Kill](https://github.com/zoneeater/persona3R_instakill), tested in the game.
- Checked against the source code of P3RFix, Costume Framework, Unreal Essentials and the FeMC project, and found no conflicts. It has not been played with them installed.
- The CHANGE screen may sit in the wrong place in ultrawide, and it doesn't pick up colours from mods that restyle the menus.

## Good to know

- An empty party slot can't be filled in battle. Use the Party button for that.
- In Persona 5, party members have to unlock swapping themselves. Here everyone can do it from the start.
- Tested on one PC, with the base game only.

## If something goes wrong

Look in `Mods/p3rpc.partyswap/` for `partyswap-log.txt`, which covers the latest run. The run before that is in `partyswap-log-previous.txt`. Include the log if you report a problem.

The mod does not go online. It only writes its settings, its logs and one small check file.

## Building it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer. Point the build at the `x64` folder of the hooks mod:

```
cd src/p3rpc.partyswap
dotnet build -c Release -p:ReloadedRefs=C:\Reloaded-II\Mods\reloaded.sharedlib.hooks\x64
```

The addresses the mod uses in the game are in `Engine.cs`. On any other build, `Signatures.cs` finds them again using the code patterns in `signatures.txt`.

## Changes

- **1.1.0:** Can find its way after a game update instead of only working on one version.
- **1.0.0:** First version.

## Licence and credits

Released under the [GNU General Public License v3.0](LICENSE). The lettering is made from the Inter typeface, under the [SIL Open Font License](src/p3rpc.partyswap/FONT-LICENSE.txt).

This is an unofficial fan project, not connected to or endorsed by Atlus or Sega. It contains no game files.
