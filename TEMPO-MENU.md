# RDR2 Co-op TempoMenu Preview

TempoMenu is an unofficial fork preview based on [RDR2 Co-op 0.9.3-beta.8](https://github.com/BigCheeseThe3st/rdr2-coop/releases/tag/v0.9.3-beta.8), protocol 14. This candidate keeps native Story Mode tempo while alone, and requests real-time abilities when at least one other client running this candidate confirms its presence. Upstream credit goes to BigCheeseThe3st and the RDR2 Co-op contributors.

## Easy install on Windows

1. Install the upstream **full 0.9.3-beta.8 Windows .NET 9 build** and its ScriptHookRDR2 dependency. Close RDR2 and Lenny before continuing. If you used Easy Install for the earlier preview, run its **Restore Previous.cmd** before upgrading.
2. Extract the candidate ZIP and run **Easy Install.cmd**. Select the folder containing `RDR2.exe`. The installer backs up the old files and removes a recognized earlier `playerspecialabilities.ymt` override from the active Lenny path. If it finds unknown ability data, review the named file in Lenny first. **Restore Previous.cmd** restores the original DLL, INI and any removed override.
3. Start Story Mode and create or join a room. Both players need the same candidate. A relay or simulated player cannot activate it. Look for `real-time ability mode active: verified game client connected`, and a separate `native eye data set to real-time` line. The first line alone does not confirm the eye override. Easy Install leaves the native pause controls available (`LiveSessionMenu=No`).

## Manual install

Back up the original files first. Put the supplied DLL over `<RDR2>\RDR2Coop\RDR2Coop.dll`. Move any active `playerspecialabilities.ymt` override out of the Lenny profile before launching so the game starts with its native ability data. Check `vfs.log` for a replacement from any other mod.

In `scripts\RDR2Coop.ini`, set `RealtimeAbilities=Yes`, `LiveSessionMenu=No`, and `HostPauseForAll=No` in `[Gameplay]`. Keep the stock update channel separate from this preview. In particular, switching channels in-game can replace the preview DLL.

## Tested and open

The earlier preview ran in real time even when the host was alone. A local-host test on this build confirmed native slowdown both offline and while waiting alone, with no VFS replacement of `playerspecialabilities.ymt`. This candidate uses a runtime lookup for the two eye scales on game build 1.0.1491.50. If the lookup cannot identify both records, it leaves their data alone. Two real players on the same build still need to verify real-time behavior, eye effects, marks, the firing sequence, and the return to native tempo after the last partner leaves. The optional live-session menu guard still uses a notice on the Xbox Menu button. The controller replacement menu and Quit option are pending.

One first Story Mode load exited with `0xc0000005`. The retry passed the solo and empty-room checks. The faulting module is unknown, and the same startup symptom was seen in DUET 4.

Source corresponds to the preview release tag. The upstream GPL-3.0 license is retained in [LICENSE](LICENSE) and the original project documentation remains in [README.md](README.md). Build the mod with `dotnet build src/RDR2Coop.csproj -c Release -f net9.0` using the .NET 9 SDK. See [BUILDING.md](BUILDING.md) for the rest of the upstream tooling.
