# SuperliminalTools-lua

A BepInEx plugin for Superliminal with speedrun practice tools and a TAS (tool-assisted speedrun) system. It's a fork of [SuperliminalTools](https://github.com/Micrologist/SuperliminalTools) that adds Lua scripting for TAS runs.

## Installation

Download the [release](https://github.com/arikscofield/SuperliminalTools/releases/latest) that matches your game version and extract it into your game folder.

Launch with one of the included `.bat` files: practice mod, TAS mod, or no mods. If you launch the game yourself, practice mod loads by default; add `--tas` for TAS mod.

## Writing a TAS

Create a `.lua` file in `demos/` that starts with:

```lua
local tas = require("tas").new()
tas.level("TestChamber_Live")
tas.forward(50)
```

- See `Lua/examples/` for a real script, and `Lua/tas/commands.lua` for every command.
- Press **F11** to open the script and **F5** to play it. Every time you save the file it reloads and replays automatically.
- While a script plays, the HUD shows which line of the script produced the current frame.
- **Fast-forward to your edit:** `tas.ff_to_edit(5)` at the top of a script makes each save's replay run at full speed until the script is 5 lines above the first line you changed, then drop to normal speed (`tas.ff_to_edit(5, 10)` uses 10x instead). To use it for every script, run the console command `ff_edit 5` (put it in the autoexec file to keep it).
- Scripts can load their own helper files: `require("helpers")` loads `helpers.lua` next to the script, and `require("lib.moves")` loads `lib/moves.lua`.
- `.csv` demos (recorded with F6 or written by `tas.record("file.csv")`) also play.

### Sections

Long scripts can be split into sections so you can start from a checkpoint without replaying everything before it:

```lua
local s = require("tas.sections").new(tas, 3)  -- skip sections 0-2 (sections count from 0)

s.section("Hallway", 2, function()  -- 2 = checkpoint index + 1 (0 = level start)
    tas.forward(1)
end)
```

A skipped-to section starts through the game's own checkpoint reset, so it plays the same as a full run that reset there. Each section starts with nothing held. Section times are saved next to the script. In game they show in a splits panel at the top right (frames, time, and the difference from your last and best run, green when faster, red when slower, gold for a new best, plus a total). Toggle it with the console command `splits` or F2 then F11. Each finished section is also logged:

```
[section 2] Hallway: 412 frames (8.24s) | vs last: -3 | vs best: +1 | run total: 1290
```

## Hotkeys (TAS mode)

| Key | Action |
|---|---|
| F5 | Play / stop (also unfreezes after `tas.freeze()`) |
| F6 / F7 | Record / record from the current checkpoint |
| F11 / F12 | Open / save demo |
| `-` `=` (or `[` `]`) | Slower / faster playback |
| P | Pause / resume playback |
| F1 | More / less HUD |
| F2 | Tools menu (see below) |
| F3 | Free camera |
| F4 | Noclip (while stopped) |
| F9 | Flashlight |
| `` ` `` | Console |

**Tools menu (F2)** toggles visual aids. It stays open until F1, Backspace or `` ` ``. Entries: real triggers, player capsule, mantle check, mantle space, path prediction, view distance, trace, clear trace, checkpoint reset spots.

## Tools

- **Trace:** the player's path during a run, coloured by speed relative to normal walking speed (red = slower, white = normal, green = faster). Aim at it to see that frame's number, speed and script line.
- **Free camera (F3):** fly around without affecting the run (WASD, Space/C, Shift, scroll for speed). Not available in levels with `VisionTrap`, whose gameplay depends on what the camera sees. While it's on, the HUD shows the camera's own position and facing (`CamPos`, `CamDir`), and console `freecam_pos` prints them.
- **Pause (P):** freezes a run mid-way so you can inspect it with the free camera, then resume.
- **Triggers:** shows the game's real trigger colliders. Aim at one to see what it fires on the HUD.
- **Checkpoint reset spots:** shows where a checkpoint reset puts the player.

None of these change the simulation.

## Console

Press `` ` `` to open the console. `help` lists every command, and `help <command>` explains one. A few useful ones:

- `speed <x>`: set any playback speed.
- `bind <key> <command>`: run a command on a key press, e.g. `bind T triggers` or `bind 1 speed 2`. Keys are Unity `KeyCode` names (`LeftShift`, `Alpha1`, `Keypad3`) or short aliases: digits are the number row, `kp1`/`num1` the numpad, `shift`/`lshift`/`rshift`, `ctrl`, `alt`, `esc`, `enter`, `del`, `pgup`/`pgdn`, `up`/`down`/`left`/`right`, `lmb`/`rmb`/`mmb`, the mouse side buttons as `mb4`/`back` and `mb5`/`forward` (Unity counts mouse buttons from 0, so its own `Mouse3` is the back button and `Mouse4` the forward one; `Mouse5` is a 6th button most mice don't have), and punctuation like `-` `=` `[` `]` (plain `shift`/`ctrl`/`alt` mean the left key). Binds are saved to `SuperliminalTools_binds.txt` in the game folder. To bind several commands to one key, put them in quotes: `bind K "stop; speed 1"`. Without quotes `;` still separates commands as usual, so `bind K stop; trace` binds `stop` and then runs `trace` right away.
- Commands in `SuperliminalTools_autoexec.txt` (one per line) run at startup, e.g. `trace_width 0.03`.

## Fast-forward

- Up to 2×: normal rendering.
- 2× to 10×: only some frames are drawn, getting choppier as speed rises.
- Above 10×: nothing is drawn (fastest).

Levels with `VisionTrap` always render fully, because their gameplay depends on what is drawn.

## Launch options

| Option | Effect |
|---|---|
| `--tas` | Load TAS mod instead of practice mod |
| `--no-cpu-determinism` | Turn off the fix for float differences between CPUs (see [`CPUDeterminism/README.md`](CPUDeterminism/README.md)) |
| `--ff-threshold=X` | Speed above which fast-forward starts (default `2`) |
| `--ff-blank-above=X` | Speed above which nothing is drawn (default `10`) |
| `--ff-preview-hz=N` | Preview frames per second at the choppy end (default `10`; `0` = blank) |
| `--ff-preview-hz-max=N` | Preview frames per second just above the threshold (default `50`) |
| `--ff-ignore-visibility` | Allow reduced rendering in `VisionTrap` levels too |
| `--bench=N` | Benchmark: replay the opened demo N times (see below) |
| `--bench-scripts` | With `--bench`, also time every game script (Mono versions only) |

## Benchmarking

Launch with `--tas --bench=N`, open a demo (F11) and press F5. The demo is replayed N times, and each run's wall time, per-frame cost and end state go to the BepInEx log, followed by a summary. The first run is a warmup. Runs that end in a different state or frame count desynced and aren't comparable.

`--bench-scripts` adds its own overhead, so only compare runs that both had it on or both off.

## Building

You need the .NET 8 SDK. Put the game's libraries in `GameLibs/<GameVersion>/`: for Mono versions (2020.12.10, 2023.2.17) copy them from `Superliminal_Data/Managed/`, and for IL2CPP versions (2019.11.12, 2020.7.6) use the ones BepInEx generates in `BepInEx/interop/`.

### Testing changes

1. Install a release into the game folder once (this provides BepInEx and MoonSharp).
2. Create `Deploy.props` in the repo root (it's gitignored) with the game folder for each version you test:

   ```xml
   <Project><PropertyGroup>
     <GameDir Condition="'$(GameVersion)' == '1.10.2023.2.17'">C:\Games\Superliminal 2023</GameDir>
   </PropertyGroup></Project>
   ```

3. Close the game, then build just that version:

   ```
   dotnet build SuperliminalToolsModern.csproj -p:GameVersion=1.10.2023.2.17 -p:SingleVersion=true
   ```

   This copies the plugin DLL, its `.pdb` and `Lua/tas/` into the game folder. Use `SuperliminalToolsLegacy.csproj` for the IL2CPP versions. Windows paths in `Deploy.props` also work when you build from WSL. Building from Windows is faster, though, because WSL reads the repo slowly across the `/mnt/d` mount.
4. Launch the game and check `BepInEx/LogOutput.log`.

Changes to `Lua/tas/` take effect with no restart: deploy (or copy the files), then save your script to replay it.

Without `SingleVersion`, a build compiles all four versions, which is useful for checking that a change compiles everywhere. `-c DebugProbes` adds F8 (dump determinism trap counts), F10 (physics determinism probe) and per-frame desync logs during playback.

### Releases

Set `<Version>` in `Directory.Build.props`, then run `dotnet build SuperliminalTools.sln -c Release`. Zips for every version are written to `Releases/`.

Each zip is built on top of `PackageBase/<GameVersion>/`, a BepInEx install for that version (BepInEx 5.4.23.4 for Mono, BepInEx 6.0.0-be.697 IL2CPP for IL2CPP). Only the launchers and config files in it are tracked in git. Put the BepInEx files themselves in place before building a release; the build stops with an error if the folder is missing.

`CPUDeterminism/SuperliminalDeterminism.dll` is committed prebuilt. Rebuild it only if you change `determinism.cpp` (see [`CPUDeterminism/README.md`](CPUDeterminism/README.md)).
