# PlateUp mods

Small quality-of-life mods for [PlateUp!](https://store.steampowered.com/app/1599600/PlateUp/) (tested against game version 1.6.1).

| Mod | What it does |
|---|---|
| **Menu Prices** | Set how many coins each menu item pays, per item or with one multiplier. Edit `prices.txt` or use the in-game Menu Prices board: food pictures with their prices, search, and reset. Only the host's prices count online. |
| **Grabber Lock** | Rotating grabbers keep their direction during the day. Change it in practice mode (interact) or at prep (ping). |
| **Theme Bonuses** | The prep panel lists all 3 bonuses of your theme as soon as you pick it, not only after you buy decor. Click **Hide bonuses** or press **F2** to hide or show the list. |
| **Quick Practice** | **F3** at prep starts practice straight away; **F3** in practice ends it. Works for every player who has the mod (a friend's F3 is sent to the host). |
| **Mod Manager** | Esc → Options → PreferenceSystem → Mod Manager: turn mods on or off (applies after a restart). |
| **Restart Day** | Esc menu → Restart Day, to replay the current day. Not mine: by [Zambie223](https://github.com/Zambie223/PlateUp-RestartDay) (MIT), included in the download for convenience. |

## Install or update (players)

1. Download the newest `PlateUp-Mods-vX.Y.Z.zip` from [Releases](../../releases/latest) and extract it anywhere (for example your Desktop).
2. Close PlateUp.
3. Double-click **`Install or Update PlateUp Mods.bat`**. It finds your PlateUp folder, downloads the newest release and installs it into `PlateUp\Mods`.
4. Start PlateUp.

To update later, close PlateUp and double-click the same `.bat` again. Mods you turned off in Mod Manager stay off.

**Optional:** subscribe to [PreferenceSystem](https://steamcommunity.com/sharedfiles/filedetails/?id=2949018507) on the Steam Workshop for the in-game menus (Menu Prices board, Mod Manager). Everything else works without it.

**Playing online:** the host's game decides prices, restarts, grabber locks and practice, so whoever hosts needs the mods. Friends need Quick Practice too for their F3 to work. Theme Bonuses only changes your own screen.

## Building (developers)

Needs the .NET SDK (6 or newer), PlateUp installed through Steam, and a `Mods\PreferenceSystem\content\` folder (PreferenceSystem and its `0Harmony.dll`) in the game folder.

```powershell
.\tools\build-release.ps1 -Version 1.0.1           # build everything and make dist\PlateUp-Mods-v1.0.1.zip
.\tools\build-release.ps1 -Version 1.0.1 -Publish  # ...and publish it as a GitHub release
```

Each mod's `dotnet build -c Release` also copies its DLL into the game's `Mods` folder.

## License

[MIT](LICENSE) for the mods in this repository. Restart Day and the bundled Harmony libraries (HarmonyX, MonoMod, Mono.Cecil) keep their own MIT licenses, included in the download.
