# NeonTASPlus — a TAS tool for Neon White

NeonTASPlus is a [MelonLoader](https://github.com/LavaGang/MelonLoader) mod for making tool-assisted speedruns (TASes) of Neon White. You write inputs in a plain text file, and the mod plays them back frame by frame, the same way every time. Saving the file restarts the level and jumps to the part you changed.

**Features**
- A locked, fixed timestep (60 frames per second of game time by default), so every replay comes out the same.
- Slowdown: 1x, 0.5x, 0.25x and 0.1x.
- Pause and frame advance. Hold the frame-advance key to keep stepping.
- Re-recording. Edit the script in any text editor and save, and the level restarts, fast-forwards to the first change (or the last breakpoint) and pauses there.
- Record your own play straight into the script. Recordings are always saved, and a backup is kept.
- An importer for old [Neon-TAS](https://github.com/PandorasFox/Neon-TAS) `.TAS` files.
- A HUD with position, velocity, horizontal and total speed, yaw/pitch, card/ammo, level timer and movement flags.
- Fixes for things that would otherwise change between replays: balloon bobbing, sine-wave movers, hit-stop and the random seed.
- Leaderboard safety through NeonLite's anticheat. While NeonTASPlus is installed, times and ghosts are never uploaded.

---

## Requirements

| What | Version |
|---|---|
| Neon White (Steam, PC) | Tested on 1.0.2148.3946 |
| [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) | **0.6.1**, the version modern Neon White mods use |
| NeonLite | Required. NeonTASPlus refuses to run without it |

NeonTASPlus registers with NeonLite's anticheat when the game starts. If NeonLite is missing or that registration fails, NeonTASPlus turns itself off. It never runs with leaderboard uploads enabled.

---

## Install

### Option A: prebuilt DLLs

1. Install MelonLoader 0.6.1 into Neon White, start the game once, and close it.
2. Install NeonLite: `NeonLite.dll` goes in `Neon White\Mods\`.
3. Copy the NeonTASPlus files:
   - `NeonTASPlus.dll` to `Neon White\Mods\`
   - `NeonTASPlus.Core.dll` to `Neon White\UserLibs\`
   - Coming from the old **NwTas** name: delete `NwTas.dll` from `Mods\` and `NwTas.Core.dll` from `UserLibs\`, or the old mod loads next to the new one. On first start NeonTASPlus moves `UserData\NwTas` to `UserData\NeonTASPlus` and copies your old settings and hotkeys over (the old `[NwTas]` section stays in the cfg file, unused).
4. Start the game. A red **TAS** watermark appears in the top-right corner. `MelonLoader\Latest.log` should contain:
   ```
   NeonLite anticheat registered: leaderboard and ghost uploads are blocked while NeonTASPlus is loaded.
   ```

### Option B: build from source

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 9.0.200 or newer, because the solution is a `.slnx`. You also need the .NET Framework 4.7.2 targeting pack, which Visual Studio installs, and the .NET 8 runtime to run the tests. Neon White must already have MelonLoader and NeonLite installed, because the mod compiles against the game's own DLLs.

1. Tell the build where the game is. Copy the template:
   ```powershell
   Copy-Item src\NeonTASPlus.local.props.example src\NeonTASPlus.local.props
   ```
   Then open `src\NeonTASPlus.local.props` and set `NeonWhiteDir` to the folder that contains `Neon White.exe`, for example `C:\Program Files (x86)\Steam\steamapps\common\Neon White`. This file is gitignored, so your path stays on your machine.
2. Build and test:
   ```powershell
   scripts\verify.bat
   ```
   Expected output ends with `Passed! ...` and `[verify] OK`.

   With `NeonTASPlusDeploy` set to `true`, which is the default, the build copies `NeonTASPlus.dll` to `Mods\` and `NeonTASPlus.Core.dll` to `UserLibs\` for you. Close the game first: a running game locks the DLL and the copy is skipped with an `MSB3026` warning.

---

## Quick start

1. Start a level.
2. Press **F5**. The first time, this creates `Neon White\UserData\NeonTASPlus\main.nwtas` from a template.
3. Open `main.nwtas` in any text editor and write some inputs:
   ```
   level TUT_MOVEMENT
   timestep 60
   seed 0
   60 W            # hold forward for 1 second
   1 W,J           # jump on this frame
   59 W
   ```
4. Save the file. While you're in a level, saving restarts it and replays the script. Press **F5** at any time to replay from the start.
5. When the script runs out, the game pauses with a big **PAUSED** banner and then hands control back to you.

---

## Hotkeys

| Key | Action |
|---|---|
| **F1** | Pause / unpause |
| **F2** | Frame advance. Pauses first if the game is running. **Hold** for half a second to keep advancing at the current speed until you let go |
| **F3** | Slower: 1x, 0.5x, 0.25x, 0.1x |
| **F4** | Faster |
| **F5** | Reload the script, restart the level and play it. Fast-forwards to the last `***` breakpoint if there is one |
| **F6** | Start / stop recording. See [Recording](#recording) |
| **F7** | Show / hide the HUD panel |

F5 and F6 also work on the game's **Esc pause menu** and on a level's **staging screen** ("Press Space to start"). You can turn this off; see [Settings](#settings).

Slowdown never changes the physics. Every frame still advances exactly one timestep of game time; the mod just shows fewer frames per real second. A run at 0.1x plays out exactly like the same run at 1x.

---

## Script format (`.nwtas`)

One statement per line. `#` starts a comment, either on its own line or after any statement.

### Header (optional)

```
level     TUT_MOVEMENT   # level ID; F5 loads this level if you're in a different one
timestep  60             # simulated frames per second of game time (10-1000)
seed      12345          # random seed used for every replay
resolution 1920x1080     # screen shape the run is simulated at (default 1920x1080), see below
fov       80             # field of view the run is simulated at (default 80), see below
rerecords 0              # counted and updated by the mod
```

### Field of view

The game's fire spread and target rays also depend on your FOV setting (default 80), so a script made at FOV 60 got stuck at FOV 80. The `fov` header works like `resolution`: while a script runs, the aim math uses the `fov` from the file instead of your setting. What you *see* is unchanged. A file without the line is simulated at 80.

- Recording from frame 0 into a file with no `fov` line writes your current FOV setting into it. Recording from the middle of a file that has none writes `fov 80`, because the earlier frames were made that way.
- To replay an older script that was recorded at another FOV, add the line yourself, for example `fov 60`.

### Level

`F5` writes `level <id>` into a script that has none, using the level you pressed it in, and F6 does the same when it saves. A file that already has a `level` line is never changed; F5 loads that level as before.

### Resolution

The game's lock-on and card-fire aim depend on the window's aspect ratio, so a script recorded at 1920x1200 used to miss on 1920x1080. While a script runs (play, record, rerecord), the mod now makes the game use the shape in the `resolution` header, whatever your real window is, so one script replays the same on 1920x1080, 2560x1440 and so on. Only the **ratio** matters (`2560x1440` and `1920x1080` are the same). The picture on screen is not stretched.

- New recordings get `resolution 1920x1080` written into the header.
- A file without the line is simulated as 16:9. If a script was recorded on another shape (say 1920x1200), add `resolution 1920x1200` to it and it will replay as it was recorded, even on a 16:9 monitor.

### Input lines

```
<frame>> [keys] [mv=x,y | dir=deg[,mag]] [yaw pitch]
```

The number before `>` is the frame the line **starts on** (the first frame is `0`). The line lasts until the next line starts, so the numbers you read in the file are the frame numbers you see on the HUD.

| Part | Meaning |
|---|---|
| `frame>` | The frame this line starts on. Lines must go up: `0>` first, then larger numbers. `+5>` means 5 frames after the previous line started. Spaces around the `>` don't matter |
| `keys` | Comma-separated, no spaces: `W A S D` move, `J` jump, `F` fire card, `Q` discard, `E` swap card, `R` restart |
| `mv=x,y` | Analog movement instead of WASD. `x` is strafe and `y` is forward, each from -1 to 1. Relative to where you look |
| `dir=deg[,mag]` | Move toward a **world** heading, whatever the camera does. `deg` uses the same degrees as yaw, so `dir=90` with yaw 90 is straight ahead and with yaw 0 is a strafe to the right. `mag` (0 to 1, default 1) scales the speed. Can't be combined with `mv=` or `W A S D` |
| `yaw pitch` | Absolute aim in degrees. It snaps the camera on the first frame of this line. The mouse is ignored during playback, so the aim then stays until the next line with a yaw/pitch, or until the game itself turns you (some discard abilities, teleports) |

A line with no keys (`79>`) means nothing is held. The last line lasts until the `end` line (`304> end`); without one it lasts a single frame. Older files that start lines with a frame **count** (`30 W`) still load: the mod converts them once to the new style when it loads them and keeps the old text as `<name>.nwtas.counts.bak`.

A button held across two lines stays held. To press it again, release it for at least one frame in between.

```
0> W                 # from frame 0, hold forward
30> W,J              # frame 30: jump
31> W                # frame 31: just forward again
60> W,D  95.5 -10    # forward + right, and snap aim to yaw 95.5, pitch -10
72> W,F              # fire card
73> mv=0.7,1         # analog: mostly forward, some right
***                  # breakpoint (sits where the next line starts, frame 81)
81> dir=135 J        # walk toward world heading 135, however the camera is turned
+10> W,Q             # 10 frames after the previous line: discard while holding forward
pause                # stop here on every replay (frame 100)
100> end             # the script ends at frame 100
```

Two movement keys at once (`W,D`) give the same 0.7071-per-axis move a keyboard gives, and F6 writes keyboard diagonals as `W,D`, not `mv=0.707107,0.707107`. Hand-written `W,D` lines and imported Neon-TAS files that used `W,D` now play that diagonal too; if an old script drifts, replay it and check the `End of script` log line.

### Breakpoints: `***`

When the mod replays a script after you save it, or when you press F5, it fast-forwards at full speed to the **last** `***` and pauses there. Put one just before the part you're working on, so you don't have to watch the whole run every time.

### Pause markers: `pause`

`***` and `pause` lines take effect at the frame where the **next** line starts (or at the `end` frame if nothing follows). A line that just says `pause` stops **every** replay at that point, including the full-speed fast-forward to a `***`, so you can have as many stops as you like. Press **F1** to continue. By default it then keeps fast-forwarding to the next `pause` or the last `***`; set `resumeAfterPause` to `speed` to continue at your chosen speed (1x, 0.5x, ...) instead. A `pause` as the last thing in the file is just the end of the script. Adding or moving a `pause`/`***` doesn't restart the level by itself; press **F5** to apply it.

If the file has a mistake, the mod keeps the last good version loaded. The HUD shows the error with its line number.

---

## Re-recording workflow

1. Get to the part you're working on, put a `***` just before it, and save.
2. Change a line and save again. The mod then:
   - adds 1 to the re-record count and writes it back to the `rerecords` line,
   - restarts the level and fast-forwards to the last breakpoint, or to the first changed frame if there's no breakpoint,
   - pauses there.
3. Step through with **F2**, or play it at slowdown with **F1**.
4. Repeat.

Every replay resets the random seed and the mod's level clock, so the same file always produces the same run. At the end of a script, `MelonLoader\Latest.log` gets an `End of script at frame N: pos (...) vel (...)` line. Comparing it between two replays is a quick way to check for desyncs.

---

## Recording

Press **F6** to turn your own play into script lines:

| When you press F6 | What happens |
|---|---|
| Playing normally (no TAS running), or on the Esc / staging menu | The level restarts and records from frame 0, using the script's `seed` / `timestep` / `level` |
| A script is replaying (running or fast-forwarding) | Recording starts at the current frame with live control, no F1 needed. The script is cut there and your recording is added after it |
| Paused anywhere, including in the middle of a script | Recording starts at the current frame. The script is cut there and your recording is added after it, so you can take over a run from any point |
| While recording | Stops and saves |

- Finishing the level, dying, or pressing F5 while recording also saves, so a recording is never lost.
- If a recording replaces existing inputs, the previous file is saved first as `main.nwtas.bak`.
- While paused you can hold keys and press F2 to record exactly one frame at a time. In that state the **mouse aims** too, so you can set the camera and press F2 to record that frame's aim. The script is cut at that frame, like any recording that starts mid-script (the old file is kept as `.bak`). A plain pause (no recording) still freezes the aim, because the aim is part of the simulation.
- While recording, the game gets the same one-value-per-frame buttons that are written to the file. Tapping fire/discard again inside a single slow-motion frame therefore counts as one hold in both the game and the replay, so the recording replays as played. Look and card swapping stay live. When a recording stops the log gets a `Recording ended at frame N: pos ... vel ...` line to compare with the replay's `End of script` line.
- Quick taps at slowdown are still recorded: a key that was down at any point during a frame counts for that frame.
- The HUD shows `REC <n>f` while recording.

---

## Importing Neon-TAS files

1. Put `.TAS` files from PandorasFox/Neon-TAS into `Neon White\UserData\NeonTASPlus\import\`.
2. Start the game. Each file is converted to `<name>.nwtas` (as `frame>` lines, like the old Neon-TAS numbering) in `UserData\NeonTASPlus\`. An existing `.nwtas` is never overwritten, and the log says how many frames were converted.
3. To play one, set `scriptPath` to it (see [Settings](#settings)), or copy its contents into `main.nwtas`.

---

## Settings

Settings live in `Neon White\UserData\MelonPreferences.cfg`, in two sections: `[NeonTASPlus]` for general settings and `[NeonTASPlus/Keybinds]` for hotkeys. The file is created the first time the game runs with the mod. Edit it while the game is closed, or use the Melon preferences window if you have MelonPreferencesManager installed. There the same two sections show up as the `NeonTASPlus` and `NeonTASPlus/Keybinds` tabs, recolored to match the mod.

**Keybinds** (`[NeonTASPlus/Keybinds]`)

| Setting | Default | What it does |
|---|---|---|
| `pauseKey`, `frameAdvanceKey`, `slowerKey`, `fasterKey`, `playKey`, `recordKey`, `hudKey` | F1-F7 | Hotkeys, using Unity Input System key names such as `F8`, `Backquote`, `Numpad0` |
| `frameAdvanceHoldDelay` | `0.5` | Seconds to hold frame advance before it starts repeating |

**General** (`[NeonTASPlus]`)

| Setting | Default | What it does |
|---|---|---|
| `scriptPath` | `NeonTASPlus/main.nwtas` | Script file, relative to `UserData\` (an absolute path also works) |
| `resumeAfterPause` | `fastforward` | After a `pause` marker stopped a fast-forward: `fastforward` keeps fast-forwarding, `speed` continues at the chosen speed |
| `pausedAimSpeed` | `1` | Multiplier on mouse speed while aiming in a paused recording; raise it if the camera feels slow |
| `pauseAtScriptEnd` | `true` | `false` keeps the game running when the script ends instead of pausing |
| `showPausedBanner` | `true` | The big PAUSED text while the TAS is paused |
| `keepScriptLookOnEnd` | `true` | `false` puts your aim back where it was at level start when the script ends |
| `writeRerecordsToFile` | `true` | Update the script's `rerecords` line after each re-record |
| `replayFromMenus` | `true` | Allow F5 on the Esc pause menu and staging screen |
| `recordFromMenus` | `true` | Allow F6 on the Esc pause menu and staging screen. Turn this off if you're worried about overwriting a run by accident |

---

## HUD

The top-left panel shows:

- **TAS state:** mode, frame number since level start, script length and current line, speed and timestep, re-records and seed.
- **Movement:** position XYZ (Y is up), velocity XYZ, horizontal (XZ) speed, total speed, yaw and pitch. The velocity is the player's real velocity, the same value NeonLite's speedometer uses.
- **Combat:** current card and ammo, fireball/boost state, level timer.
- **Flags:** grounded, coyote time (with its timer), dashing, stomping, movement mode.

---

## Leaderboards

Never submit TAS runs. NeonTASPlus uses NeonLite's anticheat for this: while NeonTASPlus is loaded, leaderboard and ghost uploads are blocked, and the bottom-left corner shows `ANTICHEAT ACTIVE`. To play for real times again, remove `NeonTASPlus.dll` from `Mods\` and restart the game.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| No TAS watermark, and the log says NeonTASPlus is **DISABLED** | NeonLite is missing or failed to load. Install it in `Mods\` |
| Build error `NeonWhiteDir is not set or wrong` | Create `src\NeonTASPlus.local.props` as described in [Build from source](#option-b-build-from-source) |
| Build warning `MSB3026 ... Could not copy` | The game is running and has the DLL open. Close it and build again |
| HUD shows a parse error | Fix the line it names. The previous version of the script keeps playing until you do |
| Replays drift apart | Check that both replays started with F5 or a save, not by entering the level by hand, and compare the `End of script` lines in the log. Report the level and the script if they differ |

---

## Project layout (for contributors)

- `src/NeonTASPlus.Core/` holds the game-independent logic: script parser and writer, timeline, playback state machine, importer. It has no Unity dependency.
- `src/NeonTASPlus.Core.Tests/` has the xUnit tests for the core (`dotnet test`).
- `src/NeonTASPlus.Mod/` is the MelonLoader mod, a thin layer of Harmony patches, HUD, timing and file handling.
- `scripts/verify.bat` builds everything and runs the tests. It exits with code 0 when the build and all tests pass.

See [ARCHITECTURE.md](ARCHITECTURE.md) for a one-line description of every file.
