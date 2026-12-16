# RDR2 Co-op TempoMenu Preview

TempoMenu is an unofficial fork preview based on [RDR2 Co-op 0.9.3-beta.8](https://github.com/BigCheeseThe3st/rdr2-coop/releases/tag/v0.9.3-beta.8), protocol 14. It adds a real-time room option and an optional guard against entering menus that pause Story Mode. Upstream credit goes to BigCheeseThe3st and the RDR2 Co-op contributors.

## Easy install on Windows

1. Install the upstream **full 0.9.3-beta.8 Windows .NET 9 build** and its ScriptHookRDR2 dependency. Install Lenny Mod Loader. Close RDR2 and Lenny before continuing.
2. Download the optional **Non Slow Motion Dead Eye** file from [Ability Cards](https://www.nexusmods.com/reddeadredemption2/mods/2054?tab=files) and unpack it to a temporary folder. Keep the unpacked `playerspecialabilities.ymt` handy. You only need the optional data file.
3. Extract the TempoMenu release ZIP. Run **Easy Install.cmd**, select the folder containing `RDR2.exe`, then select the extracted `playerspecialabilities.ymt` when asked. **Restore Previous.cmd** restores the original DLL, INI and data file or removes a data file added by this installer.
4. Start Story Mode and create or join a Co-op room. In `scripts\RDR2Coop.log`, confirm `real-time ability mode active`. Use identical versions and settings for two-player testing. Easy Install leaves the native pause controls available (`LiveSessionMenu=No`). Turn the guard on only if you want to test it.

## Manual install

Back up the original files first. Put the supplied DLL over `<RDR2>\RDR2Coop\RDR2Coop.dll`. Generate the data file locally using the included `New-EagleEyeRealtimeData.ps1` and put it at `<RDR2>\lml\replace\data_0\data\playerspecialabilities.ymt`. The generator checks the input SHA-256 and normalizes one Eagle Eye time scale from the optional data file. This LML data override applies in Story Mode before a room is joined, too.

In `scripts\RDR2Coop.ini`, set `RealtimeAbilities=Yes`, `LiveSessionMenu=Yes`, and `HostPauseForAll=No` in `[Gameplay]`. Keep the stock update channel separate from this preview. In particular, switching channels in-game can replace the preview DLL.

## Tested and open

One local-host session measured normal world speed during Dead Eye, Eagle Eye, and both wheels. Full Dead Eye effects and target marking still need a recorded pass on this build. With the optional live-session menu guard on, the Xbox Menu button blocks native pause and shows a notice. A controller-only replacement menu and Quit option are pending. To retain native pause controls, set `LiveSessionMenu=No`. The Co-op menu remains available via the keyboard shortcut. One first launch exited with `0xc0000005`; the repeat reached the game and passed the local speed checks. A two-player validation remains open.

Source corresponds to the preview release tag. The upstream GPL-3.0 license is retained in [LICENSE](LICENSE) and the original project documentation remains in [README.md](README.md). Build the mod with `dotnet build src/RDR2Coop.csproj -c Release -f net9.0` using the .NET 9 SDK. See [BUILDING.md](BUILDING.md) for the rest of the upstream tooling.
