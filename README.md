# Stage Tour Enhanced

Play Clone Hero custom songs in **Stage Tour**.

- Loads `.sng` files and Clone Hero song folders (`notes.mid` / `notes.chart`) into Quickplay, with album art
- Guitar, groove (rhythm/bass) and drums
- Full stage show for every song: camera cuts, lighting, band moods, crowd sing-alongs
- The drummer plays the actual drum chart and the singer lip-syncs to the lyrics
- Autoplay (F8) for recording clean gameplay; autoplayed scores are never submitted
- One-click launcher with a mod on/off switch and update check
- The game stays online; custom songs never post to the official leaderboards

## Install

1. Download the [latest release](https://github.com/tonka4rly/stage-tour-enhanced/releases/latest) and unzip it anywhere.
2. Run `StageTourEnhancedLauncher.exe` and choose **Install / Repair**.
3. Add songs under **Songs**, then **Play**.

Requires a copy of Stage Tour owned on Steam. The first modded launch takes a minute or two.

## Building

- Mod: `dotnet build src/Plugin -c Release` (needs the mod installed and the game launched once, so `BepInEx/interop` exists).
- Launcher: `src/Launcher/build.sh` (Mono `mcs` with the .NET Framework 4.8 reference assemblies).

## Notes

Fan-made, not affiliated with RedOctane Games. Only use songs you have the right to use.
Built on [BepInEx](https://github.com/BepInEx/BepInEx). The launcher uses the Bebas Neue and Saira fonts (SIL OFL 1.1).
