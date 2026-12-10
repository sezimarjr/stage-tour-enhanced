# Stage Tour Enhanced

Play Clone Hero custom songs in **Stage Tour**, and play Tour as a band.

## Custom songs
- Loads `.sng` files and Clone Hero song folders (`notes.mid` / `notes.chart`) into Quickplay and Tour, with album art
- Guitar, groove (rhythm/bass), drums and lead vocals with lyrics
- Full stage show for every song: camera cuts, lighting, band moods, crowd sing-alongs
- The drummer plays the actual drum chart and the singer lip-syncs to the lyrics

## Local co-op Tour (2–4 players)
- Before the Tour starts, each player picks their instrument and difficulty with their own controller
- Every player gets their own crowd goals that suit their instrument; goals anyone completes count toward rewards
- The band plays on if one player fails out
- Tour won't offer a custom song that's missing a part someone in the band plays

## Mod settings tab
A **Mod** tab in the game's Settings menu:
- Rebind guitar, drum and menu controls (keyboard, controllers and MIDI kits)
- Audio mix sliders, plus toggles for muting the track on a miss and whammy pitch bend
- Window mode and size, frame rate limit, pause when the game loses focus
- Per-controller calibration, Tour HUD icon size and opacity, pause if a controller disconnects

## Launcher
- One-click install, a mod on/off switch and an update check
- The game stays online; custom songs never post to the official leaderboards

## Install

1. Download the [latest release](https://github.com/tonka4rly/stage-tour-enhanced/releases/latest) and unzip it anywhere.
2. Run `StageTourEnhancedLauncher.exe` and choose **Install / Repair** (also how you update).
3. Add songs under **Songs**, then **Play**.

Requires a copy of Stage Tour owned on Steam. The first modded launch takes a minute or two.

Not yet supported: harmonies on custom songs. Online co-op Tour (with modded party members) is experimental.

## Building

- Mod: `dotnet build src/Plugin -c Release` (needs the mod installed and the game launched once, so `BepInEx/interop` exists).
- Launcher: `src/Launcher/build.sh` (Mono `mcs` with the .NET Framework 4.8 reference assemblies).

## Notes

Fan-made, not affiliated with RedOctane Games. Only use songs you have the right to use.
Built on [BepInEx](https://github.com/BepInEx/BepInEx). The launcher uses the Bebas Neue and Saira fonts (SIL OFL 1.1).
