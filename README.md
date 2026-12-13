# Race Imperialis

A .NET 10 racing game using SDL3 and SDL GPU. Capital Highway is a generated route through an imperial city with two to four lanes. The game builds bends, straightaways, and changing road widths from boulevard, tunnel, and industrial sections. Civilian cars cruise around 80 km/h and share the road with occasional barricades and crates. Highway lanes are 3.6 m wide at the engine scale of 3 m per block. At interchanges, one-lane ramps split from the highway and merge back into it. Take a ramp to change which road is generated after the merge. The opposing carriageway has its own traffic and ramps, with double solid yellow center markings and physical dividers where the carriageways split.

## Play a run

**Start Run** begins a daytime drive with 75 seconds of fuel. Survive until the fuel gauge reaches 0%. Fuel is shown as a percentage beside the speedometer in both views. You can drive either way and turn around. Parking or rocking in place for 15 seconds ends the run. A **KEEP MOVING** warning appears with five seconds left. Moving 20 metres along the highway in either direction resets the inactivity timer.

In cockpit view, the dashboard log keeps the four latest run events. New entries appear at the top and push older entries down.

Pass a civilian going your way to absolve them. Once your rear bumper clears their front bumper, you earn 5 reputation plus 1 per 10 km/h of speed difference. Each civilian can pay out once, with a 25% chance of donating 5–15 money. A collision during a pass counts separately. Impacts above 10 km/h damage the car and hitting a civilian costs reputation. Damage appears in both cameras and weakens steering. At zero durability the hood folds back against the windshield and the game holds on the wreck in the selected camera for three seconds before showing results. V changes camera during the preview.

Finishing earns all net reputation. **End Run Early** in the pause menu keeps half, rounded down. Wrecking or inactivity forfeits the run's reputation. All three outcomes keep donations. **Run Again** starts with a repaired car. R or Restart during a drive discards unbanked rewards and restarts the same layout. Use `--seed=42` to select a repeatable layout.

The game saves reputation, money, successful run count and total absolutions to `RaceImperialis/profile.json` under your local application-data directory. If the profile is unreadable or from an unsupported version, the game warns you and keeps new progress in memory to preserve the file.

**Free Drive** keeps the highway open indefinitely with the full day cycle. Your car stays at full durability. Only timed runs contribute to your profile.

## Highway and settings

Capital Highway runs through residential blocks behind iron fences, Gothic foundry yards, and open grain fields. The route has a separate road layout and civilian car mix for each district. The district skyline follows the time of day, and covered connectors hide panorama swaps when crossing between districts.

You can make a three-point turn where the median is painted, including at the starting stretch. The generator keeps nearby road intact and connects fresh sections once you drive back beyond the retained stretch.

Free Drive starts in bright noon sunlight, then passes through evening and dusk into night. The sun casts short shadows at noon and long shadows at dusk, when cars turn on their headlights and rear position lights. Brake lights work in every phase. At night, streetlights and tunnel fixtures turn on under dim ambient light. The generator reserves a long tunnel ahead when each transition is due and swaps the skybox while the player and camera are deep inside it.

In Free Drive the default timers are 75 seconds for noon, 75 for evening, and 55 for dusk. Set `dayCycle.daySeconds`, `dayCycle.eveningSeconds`, and `dayCycle.duskSeconds` in [gameplay-settings.json](RaceImperialis/Content/gameplay-settings.json) to adjust them. `dayCycle.timeScale` multiplies active driving time. Use `2` to halve the timers or `0` to stay at noon. Each new phase starts its timer after the tunnel swap. Pausing stops the clock and restarting returns to noon.

For timed runs, adjust `run.durationSeconds`, `inactivity`, `absolution`, `durability` and `settlement` in the same file. The run clock uses active simulation time independently of `dayCycle.timeScale`. Settlement values are the fractions retained.

The `traffic` section of the same file controls the vehicle cap per direction, the cruise speed range in km/h, and the minimum spawn spacing in blocks. `traffic.hornInfluence` scales how far from the player drivers react to the horn. `traffic.wreckImpactKph` and `traffic.wallWreckImpactKph` set the closing speeds that disable a moving civilian car in vehicle and roadside collisions. The [Capital Highway map asset](RaceImperialis/Content/maps/capital-highway.json) defines its object palette and music playlist.

See the [game design document](GAME_DESIGN.md) for the setting, intended gameplay loop, and ideas under consideration.

## Run on Windows or Linux

```sh
git clone --recurse-submodules https://github.com/Lminta/RaceImperialis.git
cd RaceImperialis
dotnet run --project RaceImperialis/RaceImperialis.csproj
```

The game uses SDL3 and requires the .NET 10 SDK and a compatible GPU and driver. The project defaults to `win-x64` on Windows and `linux-x64` on Linux. Windows can use D3D12 or Vulkan. Linux uses Vulkan.

The game launches to the main menu (Start Run, Free Drive, Options, Exit). W accelerates; S brakes then reverses; A/D or arrows steer; Space brakes; F sounds the horn and flashes the high beams; V changes camera; mouse movement orbits the chase camera; R restarts. Esc opens the pause menu (Continue, Restart, Options, End Run Early or Exit) and releases the mouse; losing window focus also opens the pause menu. Menus also support Tab, arrow keys, and Enter.

Options (available from both the main menu and the pause menu) contain Graphics and Music & Sound submenus. Graphics provides resolution presets, FPS cap, filtering, field of view, column rendering, render distance, and fog, saved to `RaceImperialis/graphics.json` under the user's local application-data directory (defaults from `Content/graphics-settings.json`). Music & Sound provides master, music, and sound effects volume sliders, saved to `RaceImperialis/audio.json` (defaults from `Content/audio-settings.json`). Cancel preserves active settings.

Column modes 2 and 3 update alternating columns in a persistent world target. Compute rays and expensive world shading skip other columns; the HUD is composited every frame. Fast motion can show trails. The native implementation uses a full-size retained target; performance depends on the GPU and UI workload.

## Publish the Windows build

```sh
dotnet publish RaceImperialis/RaceImperialis.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish/win-x64
```

Distribute the complete output directory, including `Content` and native libraries.

## Projects

- `RaceImperialis/Native/` owns SDL startup, window input, game presentation, and GPU smoke scenarios.
- `RaceImperialis/Core/` builds the portable game library from `Game/` and `Audio/`. The highway, gameplay, menu, presentation, and settings modules live under `Game/`.
- `RaceImperialis/Content/` holds the game's assets and default settings.
- `Engine/`: WolfSlop submodule with a portable core and native SDL provider.
- `Tests/`: game, asset, preferences, native UI, and shader-consistency checks.

The engine owns simulation and provider contracts. `WolfSlop.Engine.Sdl` owns SDL GPU, native input, SDL_mixer playback, image decoding, and SkiaSharp UI rasterization. HLSL sources and precompiled SPIR-V/DXIL live in the provider; shader compilers are build tools only.

## Checks

```sh
dotnet build RaceImperialis.slnx
dotnet run --project Tests/RaceImperialis.Tests.csproj
dotnet run --project Engine/Tests/EngineTests/WolfSlop.EngineTests.csproj
dotnet run --project Engine/Tests/EngineConsumer/WolfSlop.EngineConsumer.csproj
dotnet run --project RaceImperialis/RaceImperialis.csproj -- --smoke-test
dotnet run --project RaceImperialis/RaceImperialis.csproj -- --smoke-test --gpu=vulkan
dotnet run --project RaceImperialis/RaceImperialis.csproj -- --gameplay-smoke-test --gpu=vulkan
dotnet run --project RaceImperialis/RaceImperialis.csproj -- --highway-smoke-test
dotnet run --project RaceImperialis/RaceImperialis.csproj -- --day-cycle-smoke-test --gpu=vulkan
```

The GPU smoke test opens a real window and exercises highway driving, cameras, column modes, resolution changes, menu pause, same-seed restart, and GPU readback. The extended highway smoke test also checks streaming, traffic, junctions, and all three districts. It exits automatically and saves screenshots in `artifacts/native-<driver>/`. Smoke tests request the first non-primary monitor and use non-focusable windows with synthetic input. Run GPU tests sequentially to avoid competing GPU load. Use `--display=2` to request the second monitor or `--list-displays` to list display names and bounds. On Wayland, the compositor controls window placement. Use `--gpu-debug` to enable SDL GPU validation and `--gpu=direct3d12` or `--gpu=vulkan` to select a backend.

The gameplay smoke test drives an eight-second run with a guaranteed donation on a pass, checks settlement, retries and leaves early. It also checks the damage stages and wreck preview before entering Free Drive. Use the default seed for this scenario. All smoke scenarios use an in-memory profile.

The day-cycle smoke test uses short phase timers, drives through all three transition tunnels, and saves exterior screenshots for all four phases and an interior screenshot at each swap.

After modifying HLSL, rebuild both shader formats:

```sh
dotnet run --project Engine/Tools/ShaderCompiler/ShaderCompiler.csproj
```

Commit the updated sources, binaries, and source hash manifest together. The shader compiler tool requires Windows SDL_shadercross binaries supplied by its NuGet packages.
