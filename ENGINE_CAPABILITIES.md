# WolfSlop Engine Capabilities & Compatibility Reference

> **Mandatory reading for all agents before implementing gameplay, visuals, worldbuilding, lighting, physics, audio, or UI.**
> Always prefer existing engine capabilities documented here over custom workarounds, flat hacks, or reimplemented systems.

Race Imperialis runs on the **WolfSlop** engine submodule ([Engine/README.md](Engine/README.md)), split into:
- **Portable core** (`Engine/WolfSlop.Engine`): `.NET 10` (`net10.0`), zero platform or NuGet dependencies. Owns maps, scenes, actors, physics, navigation, lighting contracts, audio policy, input state, and retained UI.
- **Native SDL provider** (`Engine/WolfSlop.Engine.Sdl`): `SDL3` + `SDL GPU` (compute raycaster + walls/floors/ceilings/upper-structures pass + sorted sprite pass + UI composition), `SDL_mixer`, `SkiaSharp`, and `Svg.Skia`.

---

## 1. Platform, Runtime & Shader Compatibility

| Aspect | Specification | Source |
| --- | --- | --- |
| Runtime / SDK | `.NET 10` (`net10.0`), nullable enabled | [RaceImperialis.csproj](RaceImperialis/RaceImperialis.csproj), [WolfSlop.Engine.csproj](Engine/WolfSlop.Engine/WolfSlop.Engine.csproj) |
| Supported OS / RIDs | Windows (`win-x64`, D3D12 or Vulkan) and Linux (`linux-x64`, Vulkan) | [RaceImperialis.csproj](RaceImperialis/RaceImperialis.csproj), [GpuDevice.cs](Engine/WolfSlop.Engine.Sdl/Graphics/GpuDevice.cs) |
| GPU backends | `SDL.GPUShaderFormat.DXIL` (D3D12) and `SPIRV` (Vulkan); selectable via `--gpu=direct3d12` / `--gpu=vulkan`; validation via `--gpu-debug` | [GpuDevice.cs](Engine/WolfSlop.Engine.Sdl/Graphics/GpuDevice.cs), [NativeGame.cs](RaceImperialis/Native/NativeGame.cs) |
| Shader workflow | Precompiled `.spv` + `.dxil` embedded in `WolfSlop.Engine.Sdl`. After editing `Engine/WolfSlop.Engine.Sdl/Shaders/*.hlsl`, rebuild both formats + `sources.json` via `Engine/Tools/ShaderCompiler` (requires Windows `SDL_shadercross` binaries). | [ShaderCompiler/Program.cs](Engine/Tools/ShaderCompiler/Program.cs) |
| Threading | File/JSON loading may run async; all SDL/GPU creation, uploads, rendering, and UI rasterization must run on the window thread. | [PLATFORMS.md](Engine/WolfSlop.Engine/PLATFORMS.md) |
| Coordinate system | World `X` = east, `Y` = south, `Z` = up. Ground layer is `z ∈ [0, 1]`; camera sits at `z = 0.5 + Elevation`. Engine scale: `CarSettings.MetersPerBlock = 3` m/block. Positive angles turn clockwise in XY. | [CarSettings.cs](Engine/WolfSlop.Engine/Actors/CarSettings.cs), [Sprite.cs](Engine/WolfSlop.Engine/World/Sprite.cs) |
| Image formats | Raster formats supported by `SkiaSharp` (PNG, JPG, WebP, etc.) **and vector `.svg`** via `Svg.Skia`. | [AssetImage.cs](Engine/WolfSlop.Engine.Sdl/Graphics/AssetImage.cs) |

---

## 2. World Geometry, Tile Maps & Upper Architecture

Defined in [MapDefinition.cs](Engine/WolfSlop.Engine/World/MapDefinition.cs), [MapObjects.cs](Engine/WolfSlop.Engine/World/MapObjects.cs), [MapCompiler.cs](Engine/WolfSlop.Engine/World/MapCompiler.cs), [TileMap.cs](Engine/WolfSlop.Engine/World/TileMap.cs), [RenderMap.cs](Engine/WolfSlop.Engine/Graphics/RenderMap.cs), and [walls.hlsl](Engine/WolfSlop.Engine.Sdl/Shaders/walls.hlsl).

### 2.1 Map Object Types (Polymorphic JSON `"type"`)
Every cell ID in `worldMap[x][y]` maps to one of five object definitions:
- `"passage"` (`PassageDefinition`): open cell with `floorTexture`, `ceilingMode` (`"texture"` or `"sky"`), optional `ceilingTexture`, `surface` name (driving traction profile, independent of texture), and optional `upper` structure.
- `"wall"` (`WallDefinition`): solid/ray-blocking ground block (`z ∈ [0, 1]`) with **independent per-face textures** (`north`, `east`, `south`, `west`), backing `passageId`, and optional `upper` structure.
- `"door"` (`DoorDefinition`): animated sliding plane along `"x"` or `"y"` axis at cell center (`openSeconds`, `autoCloseSeconds`, `raycastTransparent`, `collides`, `passageId`).
- `"sprite"` (`SpriteDefinition`): cell-anchored sprite over a `passageId` (see Section 3).
- `"spriteGroup"` (`SpriteGroupDefinition`): composes multiple child sprites in a single cell, each with arbitrary 3D `offset` (`x`, `y`, `z`) and 2D `scale` (`x`, `y`).

All object types also support:
- `collides`, `raycastTransparent`, `jumpable`, `crouchable`
- `impactMaterial` (default `"hard"`, queried via `TileMap.GetImpactMaterial(x, y)`)
- `ambientSound` (cue string automatically collected into `TileMap.AmbientEmitters`)

### 2.2 Multi-Story Stacked Upper Architecture (`UpperCell` / `UpperStructureDefinition`)
WolfSlop natively renders true multi-story solid geometry above `z = 1.0`, on **both walls and open passages**:
- Configured in JSON via `UpperStructureDefinition` (`bottomZ >= 1.0`, `topZ > bottomZ`, `verticalTileScale`, optional per-face `textures`) or procedurally via `RenderMap.UpperCells` (`UpperCell[]` of length `Width * Height`).
- **Floating spans, bridges, arches, overpasses, and raised tunnels**: placing an `UpperCell` with `BottomZ > 1.0` on a `"sky"` passage creates an elevated mass you can drive underneath.
- **Automatic soffits (undersides)**: when looking up at the underside of an `UpperCell`, `walls.hlsl` automatically renders a lit soffit at `z = BottomZ` textured with that cell's `CeilingTexture` — `MapCompiler` intentionally resolves `CeilingTexture` even when `CeilingMode == "sky"` for this exact purpose.
- **Vertical texture mapping**: `VerticalTileScale > 0` tiles the wall texture vertically every `N` blocks (e.g., repeating building stories); `VerticalTileScale <= 0` stretches the texture once across `[BottomZ, TopZ]` (e.g., lintels, bridge decks).
- **Full shadows & occlusion**: `UpperCells` cast directional sun shadows, cast local light shadows, mark cells as covered (`RenderMap.IsCellCovered`), and properly occlude sprites behind them (`isOccludedByUpper`).
- **Used in Race Imperialis**: highway tunnels, bridges, arches, mountains, and district roadside buildings ([HighwayStructures.cs](RaceImperialis/Game/Highway/HighwayStructures.cs)).

### 2.3 Translucent / Cutout Ceilings (`walls.hlsl` lines 832–838)
- When a passage uses `ceilingMode: "texture"` and its `ceilingTexture` contains alpha `< 1.0`, `walls.hlsl` **lights the opaque pixels and blends them over the live skybox**.
- **Enables**: overhead ironwork/gantries, open-roof Gothic arcades, skylights, rafters, trellises, or damaged/broken roofs without extra sprites.
- **Status in Race Imperialis**: *Unused — ready to use.*

### 2.4 Procedural GPU Highway Markings (`walls.hlsl` lines 464–568)
- `RenderMap` supports four per-row edge bands (`Width` unused; length must be `Height + 1`, each entry `Vector2(centerX, nominalHalfWidth)`):
  - `RoadMarkings`, `RampMarkings`, `OpposingRoadMarkings`, `OpposingRampMarkings`, plus `RoadLaneWidth`.
- Rendered analytically per floor pixel with screen-space derivative anti-aliasing:
  - Dashed lane dividers (4-tile period), solid road edge lines that automatically fade across ramp merge openings, diagonal hatched paved shoulders, and automatic double solid yellow centerlines (undivided) vs yellow median edge lines (divided).
- **Used in Race Imperialis**: active on Capital Highway ([HighwayWindowRenderer.cs](RaceImperialis/Game/Highway/HighwayWindowRenderer.cs)).

### 2.5 Interactive Sliding Doors (`DoorSystem`)
- `DoorSystem` (`TileMap.Interact`, `TileMap.UpdateDoors`) animates sliding doors in the GPU raycaster, wall pass, sprite pass, and navigation grid:
  - Real ray gap opens progressively as `Openness` transitions `0 → 1`.
  - Supports **transparent/grated doors** (`raycastTransparent: true` renders through the sprite pass so you see behind bars/mesh while closed) and **opaque doors** (sealed in both wall and sprite passes).
  - Auto-closes after `AutoCloseSeconds` once the actor's circle clears the doorway, and automatically reopens if an actor enters a closing doorway.
  - Casts dynamic shadows that open and close with the door in both `traceDirectionalShadow` and `traceLocalShadow`.
- **Status in Race Imperialis**: *Unused — usable for toll gates, fortress portcullises, roadblock gates, or garage/depot doors.*

### 2.6 Live Map Mutation
- `TileMap.SetCell(x, y, objectId)` and `TileMap.ReplaceMap(int[][] objectIds)` atomically recompile cells, upper cells, doors, navigation, and ambient emitters, incrementing `Revision` (preserving the prior map on error).

---

## 3. Sprites, Geometry Modes, Atlases & Visual Effects

Defined in [Sprite.cs](Engine/WolfSlop.Engine/World/Sprite.cs), [MapObjects.cs](Engine/WolfSlop.Engine/World/MapObjects.cs), [SdlSceneRenderer.cs](Engine/WolfSlop.Engine.Sdl/Graphics/SdlSceneRenderer.cs), [sprites-vertex.hlsl](Engine/WolfSlop.Engine.Sdl/Shaders/sprites-vertex.hlsl), and [sprites-fragment.hlsl](Engine/WolfSlop.Engine.Sdl/Shaders/sprites-fragment.hlsl).

### 3.1 Sprite Geometry Modes (`SpriteKind`)

| Mode | Configuration | Behavior & Best Uses | Status in Race Imperialis |
| --- | --- | --- | --- |
| **Billboard** | `Kind = Billboard`, `FacingCamera = true` | Camera-facing quad with angled normal for soft curved shading. Props, pedestrians, trees, lamps, smoke, effects. | Used |
| **Fixed Axis-Aligned Plane** | `PlaneAxis = "x"` or `"y"` (`FixedPlane \| PlaneNormalX/Y`) | World-aligned vertical quad using full `[0..1]` UV and exact homogeneous clip-space clipping (safe even when camera passes beside/through the plane). Fences, grates, signs, banners, walls with alpha cutouts. | Used (fences, signs, banners, barriers) |
| **Fixed Rotated Plane** | Explicit `Kind = SpriteKind.DirectionalPlane` with `RotationDegrees` | World-aligned vertical quad with a fixed horizontal normal angle. Supports a single texture for joined panels at any angle. | Used on roadside fences, field walls and the buckled cockpit hood |
| **World-Anchored Directional Plane** | `FacingCamera = false` + `Atlas` (`Directions > 1`) (`FixedPlane \| DirectionalPlane`) | Quad normal locks to the selected azimuth sector's world angle instead of spinning toward the camera. Vehicles, **fixed-orientation roadside houses/buildings with multi-angle depth**. | Used for cars; *unused for roadside buildings* |
| **Ground Plane / Horizontal Quad** | `Kind = SpriteKind.GroundPlane`, `RotationDegrees`, `Elevation` | Lies flat in XY at `z = 0.5 + Elevation`, rotated by arbitrary `RotationDegrees`, normal `(0,0,1)`, specular disabled. When `Elevation <= -0.49f`, sorted beneath all other sprites (**floor decals**: shadows, skidmarks, puddles, finish lines, emblems). When `Elevation > -0.49f`, depth-sorted normally (**elevated surfaces**: car hood, canopies, platforms). | Used only for player contact shadow & cockpit hood; *unused for traffic shadows, skidmarks, road decals* |
| **Sliding Door Panel** | `DoorNormalX/Y` (+ optional `Opaque`) | Cropped sliding panel synced to `DoorSystem.Openness`. | *Unused* |

### 3.2 Directional Multi-Angle Atlases, `AtlasOrigin` & `Footprint`
- `SpriteAtlas` supports up to **256 frames** cropped from a single source image (`Frames[]` with pixel rects `X, Y, Width, Height`).
- **Directional views** (`Directions > 1`): `Sprite.ViewFrame(observer)` selects the azimuth frame relative to `RotationDegrees`.
- **`AtlasOrigin`**: overrides the reference point used to choose the directional view (lets layered/multi-part sprites like lamp overlays or roof attachments stay locked to the parent chassis's view angle).
- **`SpriteFootprint(Length, Width)`**: projects a directional sprite's physical rectangular footprint into exact per-angle quad width (`Width * |cos| + Length * |sin|`), keeping oblong props/vehicles proportionally accurate from every angle. (*Currently unused in Race Imperialis.*)

### 3.3 Deterministic Sprite-Sheet Animation (`SpriteAnimation`)
- Single-direction `SpriteAtlas` (`Directions = 1`, multiple `Frames`) + `SpriteAnimation(FramesPerSecond, PhaseSeconds)`.
- Automatically cycled by `SdlSceneRenderer` using its monotonic clock; per-instance `PhaseSeconds` desynchronizes identical sprites so they do not animate in lockstep.
- **Used in Race Imperialis**: only `sprite-foundry-chimney.json`. *Great fit for spinning wind pumps, flickering braziers/torches, flashing police lightbars, billowing banners, and walking pedestrians.*

### 3.4 Self-Illumination (`Emissive`)
- `Sprite.Emissive` (`0.0` to `1.0`, packed into 4 bits = 16 levels in `ViewKind`).
- Applied in `sprites-fragment.hlsl` as `lit = max(lit, albedo * emissive)`, keeping glowing parts legible in full shadow or night without blowing out bright daylight areas.
- **Used in Race Imperialis**: vehicle lamp overlays, lanterns, sconces, shrines, braziers, gantry signs, chevrons.

### 3.5 Zero-Cost GPU RGB Channel Swapping (`SwapRedBlue`, `SwapRedGreen`)
- `Sprite.SwapRedBlue` (bit 5) and `Sprite.SwapRedGreen` (bit 6) swizzle `color.bgra` / `color.grba` directly in `sprites-fragment.hlsl`.
- Produces free color variations (e.g., civilian car paint colors, rival/police liveries, banner colors, glowing effects) using **zero additional texture layers**.
- **Status in Race Imperialis**: *Completely unused!*

### 3.6 Dynamic Per-Frame Sprites (`RenderFrame.DynamicSprites`)
- Arbitrary runtime `Sprite` instances merged with static `RenderMap.Sprites`, frustum/distance-culled, and sorted back-to-front (with low ground-plane decals rendered first).
- Use for cars, police, rivals, lamp overlays, contact shadows, moving pedestrians, debris/particles, and world-space markers.

---

## 4. 3D Lighting, Shadows, Skyboxes & Atmosphere

Defined in [Lighting.cs](Engine/WolfSlop.Engine/Graphics/Lighting.cs), [RenderMap.cs](Engine/WolfSlop.Engine/Graphics/RenderMap.cs), [RenderFrame.cs](Engine/WolfSlop.Engine/Graphics/RenderFrame.cs), [SdlSceneRenderer.cs](Engine/WolfSlop.Engine.Sdl/Graphics/SdlSceneRenderer.cs), [walls.hlsl](Engine/WolfSlop.Engine.Sdl/Shaders/walls.hlsl), and [sprites-fragment.hlsl](Engine/WolfSlop.Engine.Sdl/Shaders/sprites-fragment.hlsl).

### 4.1 Environment Lighting (`SceneLighting`)
- **Dual Ambient (`AmbientLight`)**: independent outdoor (`Color`, `Intensity`) and indoor/under-roof (`IndoorColor`, `IndoorIntensity`) fill light, automatically switched per pixel via `isPointSkyOpen` (checks both `SkyCeiling` and overhead `UpperCells`), with hemisphere modulation (`0.86 + 0.14 * normal.z`).
- **Directional Light (`DirectionalLight`)**: infinite sun/moon with travel `Direction`, `Color`, `Intensity`, **`CastShadows`** (3D DDA shadow rays against walls, doors, and `UpperCells`), and **`SkyVisibleOnly`** (blocks sunlight under solid ceilings and upper spans).
- **Blinn-Phong Specular**: `SpecularIntensity` and `SpecularPower` across surfaces (`specMask`: floor `1.0`, wall `0.45`, upper wall `0.35`, ceiling/soffit `0.30`, opaque sprite `0.45`, alpha sprite `0.55`, ground plane `0.0`).
- **Soft Highlight Shoulder**: automatic tone-mapping (`min(lit, 0.85) + 0.15 * tanh((lit - 0.85) / 0.15)`) prevents harsh color clipping when multiple lights overlap.
- **Per-Frame Lighting Override**: `RenderFrame.Lighting` overrides `RenderMap.Lighting` each frame without rebuilding map buffers (ideal for lightning, boost flashes, sirens, tunnel transitions, or smooth continuous time-of-day interpolation).
- **Legacy Mode**: `SceneLighting.LegacySideShading` enables classic Y-face `0.5x` darkening (`SceneLighting.Unlit` bypasses lighting when 0 lights are active).

### 4.2 Local 3D World Lights (`Light`: Point, Spot, Area)
Combined from `RenderMap.Lights` (static) and `RenderFrame.DynamicLights` (per-frame). Up to **64 visible lights per frame** are frustum-culled and distance-sorted on CPU before GPU upload.

| Light Kind | Factory | Capabilities |
| --- | --- | --- |
| **Point** | `Light.Point(pos, color, intensity, range, castShadows, falloffRadius)` | Omnidirectional 3D light with softened inverse-square attenuation + smooth range cutoff + optional 3D DDA shadows (walls, doors, upper cells). |
| **Spot** | `Light.Spot(pos, dir, color, intensity, range, innerConeDeg, outerConeDeg, castShadows, falloffRadius)` | 3D cone light with smoothstep inner/outer falloff + optional 3D DDA shadows. Used for headlights, taillights, streetlamps; great for police searchlights/sirens. |
| **Area** | `Light.Area(pos, normal, size, color, intensity, range, right, twoSided, castShadows, falloffRadius)` | Oriented rectangular emitter with closest-point diffuse, reflected-ray specular approximation, `TwoSided` emission, and optional shadows. Used for tunnel strips/arches; great for glowing route boards, furnace doors, cathedral stained glass. |

### 4.3 Equirectangular Skyboxes, Fog & Column Interlacing
- **Skyboxes (`SkyDefinition`)**: 360°×180° equirectangular panorama with `RotationDegrees`, analytic seam-free mip gradients, dynamic **`SkyTint`** and **`SkyBrightness`** grading (no texture swap required to re-grade a panorama across times of day), and automatic horizon haze blending into `FogColor`.
- **Zero-Stall Sky Preloading**: pass all needed sky paths in `SceneResources.SkyTextures` during `PrepareSceneAsync` so runtime `RenderMap.Sky` swaps hit the GPU cache immediately.
- **Distance Fog & Sprite Dissolve**: `RendererSettings.FogStartDistance` → `RenderDistance` smoothstep fog into `RenderMap.FogColor`, plus automatic sprite alpha fade-out across `[0.9 * RenderDistance, RenderDistance]`.
- **Column Interlacing**: `RendererSettings.ColumnInterlaceFactor` (`1`, `2`, or `3`) updates `1/N` world columns per frame in a persistent world target while compositing UI at full frame rate every frame.

---

## 5. Physics, Collisions, Actors, Cameras & Navigation

Defined in `Engine/WolfSlop.Engine/Physics/`, `Engine/WolfSlop.Engine/Actors/`, `Engine/WolfSlop.Engine/Navigation/`, and `Engine/WolfSlop.Engine/World/`.

### 5.1 Vehicle Simulation & Collisions
- **`CarObject` + `CarController` + `CarSettings`** ([CarController.cs](Engine/WolfSlop.Engine/Actors/Components/CarController.cs), [CarSettings.cs](Engine/WolfSlop.Engine/Actors/CarSettings.cs)):
  - Fixed `120 Hz` simulation with accumulator clamping (`0.25 s` max frame catch-up) and `ResetTiming()` for clean pause/resume.
  - Full `Asphalt` vs `OffRoad` traction profiles plus automatic **partial-mud blending** and **asymmetric mud side-pull** computed by testing actual oriented left/right half-footprints against `RoadSurfaces`.
  - Tapered launch torque, braking/reversing state machine, speed-dependent lateral grip & yaw curvature limits.
  - Supports analog steering via **`ISteeringInput`** (used by AI traffic and smoke drivers; ready for gamepads, rival priests, and police AI).
  - Raises `WorldImpact(BoxImpact)` with cell coordinates, contact position, and closing impact speed.
- **`OrientedBoxCollider`** ([OrientedBoxCollider.cs](Engine/WolfSlop.Engine/Physics/OrientedBoxCollider.cs)):
  - Swept SAT oriented rectangle vs tile grid (`MoveAndSlide`, `CanOccupy`, `OverlapsCell`), returning `BoxMotion` and strongest `BoxImpact`.
- **`CarContact.Resolve`** ([CarContact.cs](Engine/WolfSlop.Engine/Physics/CarContact.cs)):
  - Car-to-car SAT collision with independent movable/stopped mass flags (`firstStopped`, `secondStopped`), wall-aware separation, normal impulse, and tangential body-rubbing friction.
  - Returns `CarCollision(Position, Speed)` with closing impact speed (directly usable for durability damage, reputation penalties, SFX, and camera shake).
- **`CarCamera` + `CameraShakeSettings`** ([CarCamera.cs](Engine/WolfSlop.Engine/Actors/CarCamera.cs), [CameraShakeSettings.cs](Engine/WolfSlop.Engine/Actors/CameraShakeSettings.cs)):
  - Orbiting third-person chase camera with wall-sweep collision avoidance (`Clear`), idle auto-recentering, continuous mud shake, and impulse **`TriggerImpact(speed)`** shake.
  - *Note*: `CarObject` wires `Controller.WorldImpact` to `Look.TriggerImpact`, but **car-to-car impacts (`CarContact.Resolve`) do not automatically trigger `Player.Look.TriggerImpact(hit.Speed)`** — call it explicitly for vehicle collisions or explosions!

### 5.2 On-Foot Movement & Circle Collisions
- **`CircleCollider`** ([CircleCollider.cs](Engine/WolfSlop.Engine/Physics/CircleCollider.cs)): swept circle vs navigation grid (`MoveAndSlide`, `Trace`, `ResolveContacts`, `CanOccupy`), supporting `inAir` (jumpable cells), `crouching` (crouchable cells), and temporary dynamic `blockers`.
- **`WalkingController` + `ThirdPersonCamera`** ([WalkingController.cs](Engine/WolfSlop.Engine/Actors/Components/WalkingController.cs), [ThirdPersonCamera.cs](Engine/WolfSlop.Engine/Actors/ThirdPersonCamera.cs)): first/third-person walking, crouching under obstacles, and trajectory-planned jumping over `Jumpable` cells.

### 5.3 Spatial Sensors, Paths & Interaction (Underused!)
- **`DirectedGate`** ([DirectedGate.cs](Engine/WolfSlop.Engine/World/DirectedGate.cs)):
  - Finite directed 2D trigger segment (`Center`, `Direction`, `HalfWidth`). `Crossed(from, to)` returns exact forward crossing fraction `[0..1]` or `null`.
  - Used by [OvertakeTracker.cs](RaceImperialis/Game/Gameplay/Absolution/OvertakeTracker.cs) to confirm rear-bumper clearance in relative coordinates. Also suitable for duel start and finish lines, checkpoints and ramp triggers.
- **`PolylinePath`** ([PolylinePath.cs](Engine/WolfSlop.Engine/Navigation/PolylinePath.cs)):
  - BVH-indexed open or looping 2D polyline with `Length`, `Point(distance)`, and fast local-window `Project(position, near)` with automatic global fallback.
  - *Unused in Race Imperialis* — ready-made for **rival/police racing lines, continuous distance-along-route tracking, pursuit gap measurement, and handcrafted duel courses**.
- **`MapInteraction.FindTarget`** ([MapInteraction.cs](Engine/WolfSlop.Engine/World/MapInteraction.cs)):
  - DDA raycast through walkable cells returning the `InteractionTarget` string of the first tagged sprite within `maxDistance` (blocked by walls, closed doors, and diagonal corners).
  - *Unused in Race Imperialis* — usable for interactive shrines, toll kiosks, upgrade bays, or garage menus.

---

## 6. Audio: Streaming Music & Spatial SFX

Defined in `Engine/WolfSlop.Engine/Audio/` and [SdlAudioBackend.cs](Engine/WolfSlop.Engine.Sdl/Audio/SdlAudioBackend.cs).

- **`MusicPlayer` + `SdlAudioBackend`**:
  - Looping multi-track playlist (`MusicDefinition`: `Tracks[]`, optional `CrossfadeSeconds`, `Volume`) with smooth track crossfades and automatic skip of missing/corrupt files.
  - Live `SetVolume(volume)` and **`SetPlaying(playing, volumeScale)`** (supports **dynamic music ducking** via `volumeScale < 1` without pausing playback — *ducking currently unused*).
- **`SpatialSoundSystem<TCue>` + `SdlSfxBackend<TCue>`**:
  - Bounded-voice (`maxVoices`, default 32) looping & one-shot 2D spatial audio with distance attenuation (`ReferenceDistance`, `MaxDistance`) and equal-power stereo panning (`SpatialAudio.Mix`).
  - Per-voice live `SetMix(volume, pan, pitch)`, starting clip **`phase`** (`0..1` start offset to desync identical loops), multi-variant clip selection, per-clip gain callbacks, and global pause/resume.
- **Map-Driven Audio Metadata**:
  - `MapObjectDefinition.AmbientSound` → automatically populated into `TileMap.AmbientEmitters` (`AmbientEmitter(Cue, Position)`). *Currently unused in Race Imperialis — ideal for foundry rumble, cathedral chimes, shrines, wind pumps, and traffic ambience.*
  - `MapObjectDefinition.ImpactMaterial` → queried via `TileMap.GetImpactMaterial(x, y)` for material-specific collision SFX (`hard`, `metal`, `wood`, `rubber`, `car`).

---

## 7. Retained UI, Vector Canvas, Dynamic Bitmaps & Screen Overlays

Defined in `Engine/WolfSlop.Engine/UI/` and [SdlUiRenderer.cs](Engine/WolfSlop.Engine.Sdl/UI/SdlUiRenderer.cs), plus `ScreenOverlay` in [RenderFrame.cs](Engine/WolfSlop.Engine/Graphics/RenderFrame.cs).

### 7.1 Retained UI Framework (`UiDocument`, `UiElement`, `UiInputRouter`)
- **Controls**:
  - `UiPanel` (container), `UiText` (multi-line wrapping, `MaxLines` ellipsis truncation, alignment, `TextOutlineColor` / `TextOutlineWidth`), `UiButton`, `UiToggle` (checkbox/toggle state), `UiProgressBar`, `UiSlider` (pointer drag + keyboard arrows/Home/End), `UiImage` (`SourceRect` normalized sub-rect cropping, `UiImageFit`: `Stretch`/`Contain`/`Cover`, automatic scaled-bitmap cache for smooth rotation), `UiCanvas` (vector graphics), `UiScrollView` (clipping + mouse wheel + auto-scroll on focus), `UiTextInput` (visual + programmatic `TextInput` only; native OS IME/editing not implemented in `SdlUiRenderer`).
- **Layout & Styling (`UiStyle`)**:
  - Modes: `Overlay`, `Row`, `Column` with `Grow`, `Gap`, `Alignment`, `Justify` (`Start`/`Center`/`End`/`SpaceBetween`), `Anchor`, `Pivot`, `Absolute`, `AspectRatio`, `MinSize`/`MaxSize`, `Margin`, `Padding`, `ZIndex`.
  - Visuals: `Opacity`, `Rotation`, `Scale`, `TransformOrigin`, `Color`, `Background`, `BorderColor`, `BorderWidth`, `CornerRadius`, `Clip` (including **rounded-rect clipping**!), `#RRGGBB` and `#RRGGBBAA` hex colors.
  - Scale modes: `UiScaleMode.Reference` (auto-scales from `ReferenceSize`, default `1920×1080`) or `UiScaleMode.Pixels`.
- **Fast Visual-Only Updates (No Re-Layout)**:
  - Updating `UiElement.Rotation`, `UiCanvas.Drawing`, or `UiCanvas.DrawingTransform` calls `InvalidateVisual()` and skips layout measurement/arrangement.
- **Vector Drawing (`UiCanvas` + `UiDrawingBuilder`)**:
  - Immutable display list supporting `Rectangle`, `Circle`, `Polygon`, `Polyline` with fill, stroke, line width, per-shape `Transform`, `ViewBox` scaling, and `DrawingTransform`. (Used for cockpit 7-segment speedometer; great for **tachometers, boost gauges, minimaps, radar, pursuit meters, skill-tree connection lines**.)
- **Modal Dialogs & Input Routing (`UiInputRouter`)**:
  - `UiDocument.ModalRoot` confines hit-testing and Tab focus to a modal subtree and restores prior focus on close.
  - Pointer capture, event bubbling (`PointerDown`/`Move`/`Up`/`Clicked`), mouse wheel scrolling, and full keyboard navigation (`Tab`/`Shift+Tab`, `Enter`/`Space`, slider arrows/Home/End).
- **Bundled Fonts**: `NotoSans` (default) and `RobotoMono` (selected whenever `UiFont.Family` contains `"mono"`), with synthetic bold (`Weight >= 600`) and italic skew.

### 7.2 Dynamic Runtime Bitmaps (`SdlUiRenderer.SetDynamicImage`)
- Injects any runtime-rendered `SKBitmap` under a source key usable by `UiImage` (ownership transfers to `SdlUiRenderer`).
- Currently used for the blurred pause backdrop ([Wolf.cs](RaceImperialis/Native/Wolf.cs)).
- **Also enables**: live procedural **minimap/radar**, custom Skia shaders/gradients/vignettes, dynamic gauges, or cached procedural emblems.

### 7.3 Screen Overlays (`RenderFrame.Overlays` + `SceneResources.OverlayTextures`)
- Preloaded 2D bitmaps drawn in normalized screen coordinates with `Position`, `Size`, `Pivot`, `Rotation` (radians), and normalized `UV` crop, composited **underneath** the `UiDocument` layer in `SdlSceneRenderer.CompositeUi`.
- **Status in Race Imperialis**: *Unused — usable for full-screen damage/speed vignettes, rain/dust overlays, or HUD art layers outside the UI tree.*

---

## 8. Input, Scene Composition & Automated Verification

- **Scene Primitives** (`Engine/WolfSlop.Engine/Core/`): `IScene`, `Scene`, `ISceneSystem`, `ObjectBase`, `ComponentBase`, `FrameTiming` (non-blocking FPS pacing with 100 ms delta clamp).
- **Input** (`Engine/WolfSlop.Engine/Input/`, [SdlInput.cs](Engine/WolfSlop.Engine.Sdl/Input/SdlInput.cs)):
  - `InputBindings` + `KeyboardState` support arbitrary named actions mapped to multiple key codes (`IsHeld(action)`, `ConsumePressed(action)`).
  - **Caveat**: `SdlInput.Code(SDL.Scancode)` currently translates only `W, S, A, D, V, F, Space, Left, Right, LAlt, RAlt`. Adding a new gameplay key requires extending `SdlInput.Code` (or handling the SDL event in `NativeInput`) plus `InputBindings`.
- **GPU Readback & Visual Smoke Testing**:
  - `SdlSceneRenderer.CaptureWorldBitmap(forceRender)` downloads the 3D world target to an `SKBitmap`.
  - `SdlSceneRenderer.SaveScreenshot(path, ui, validateWorld)` saves world + UI PNGs and validates GPU output (>= 32 distinct colors).
  - `WolfSlop.Engine` is fully testable headlessly without SDL or GPU (see `Engine/Tests/EngineTests` and `Tests/`).

---

## 9. Underused Capabilities → Race Imperialis Opportunities

Before implementing planned features from [GAME_DESIGN.md](GAME_DESIGN.md), check this quick mapping:

| Planned / Desired Feature | Existing Engine Capability to Use |
| --- | --- |
| Fixed-orientation roadside houses with angle-based depth | `SpriteKind.DirectionalPlane` (`FacingCamera = false` + directional `Atlas`) + `Sprite.Footprint` |
| Civilian / rival / police paint & livery variants without extra texture layers | `Sprite.SwapRedBlue` / `Sprite.SwapRedGreen` |
| Traffic contact shadows, skidmarks, finish lines, road emblems, puddles | `SpriteKind.GroundPlane` (`Elevation <= -0.49f`, arbitrary `RotationDegrees`) |
| Spinning wind pumps, flickering braziers, police lightbars, animated pedestrians | `SpriteAnimation` (`FramesPerSecond`, `PhaseSeconds`) on single-direction `SpriteAtlas` |
| Overhead Gothic ironwork, open-roof arcades, skylights, gantries | Translucent `ceilingTexture` (alpha `< 1`) with `ceilingMode: "texture"`, or elevated `UpperCell` spans |
| Illuminated highway route boards, glowing cathedral windows, foundry furnaces | `Light.Area` + `Sprite.Emissive` |
| Police pursuit spotlights, sirens, lightning, boost/damage flashes | `RenderFrame.DynamicLights` (`Light.Spot` with `CastShadows`) + per-frame `RenderFrame.Lighting` override |
| Animated toll gates, fortress portcullises, roadblock barriers | `DoorDefinition` + `DoorSystem` (supports `RaycastTransparent` grates + dynamic shadows) |
| Duel start/finish lines, checkpoints, pursuit distance gates, overtake sensors | `DirectedGate.Crossed(from, to)` |
| Rival / police path following, continuous route progress & distance covered | `PolylinePath` (`Project`, `Point`) + `ISteeringInput` |
| Car-to-car collision shake, durability damage, reputation penalties | `CarContact.Resolve` (`CarCollision.Speed`) → `Player.Look.TriggerImpact(speed)` |
| Spatial ambient soundscapes (foundries, shrines, wind pumps, chimes) | `MapObjectDefinition.AmbientSound` → `TileMap.AmbientEmitters` + `SpatialSoundSystem<TCue>` |
| Music ducking during menus, pursuits, or announcements | `MusicPlayer.SetPlaying(true, volumeScale)` |
| Durability bar, boost gauge, pursuit countdown, skill tree, upgrade menus | `UiProgressBar`, `UiToggle`, `UiScrollView`, `UiCanvas` (`UiDrawingBuilder`), `ModalRoot` |
| Live minimap / pursuit radar / rear-view mirror / custom Skia effects | `SdlUiRenderer.SetDynamicImage(key, SKBitmap)` + `UiImage`, or `UiCanvas` |
| Crisp scalable imperial/sect emblems & HUD icons | `.svg` decoding via `AssetImage` (`Svg.Skia`) or `UiCanvas` |
| Speed-lines, damage flash, or rain screen overlays | `RenderFrame.Overlays` + `SceneResources.OverlayTextures` |
| Interactive shrines, kiosks, or pit/upgrade stops | `MapInteraction.FindTarget` + `SpriteDefinition.InteractionTarget` |

---

## 10. Hard Engine Limits & Guardrails

Keep these concrete constraints in mind during design and implementation:

1. **384 texture-array layer cap (`TextureCatalog.MaxLayers = 384`)** and **128 MB VRAM texture-array budget**. Each wall, floor, ceiling, standalone sprite and individual atlas frame consumes one layer. Capital Highway uses 369 layers with 16-direction damage atlases and requires GPU support for that array depth. `SdlSceneRenderer` caps per-layer resolution to the largest power of two up to 2048 that fits the budget. Use `SwapRedBlue`/`SwapRedGreen`, shared textures and compact atlases to control the layer count.
2. **64 visible local lights per frame (`MaxGpuLights = 64`)**: `SdlSceneRenderer` frustum-culls and sorts by distance (`distance - reach * 0.25f`). Avoid spamming huge-range lights; keep ranges tight so nearby vehicle/hero lights win.
3. **Shader raymarch step caps**:
   - `traceUpper` & `isOccludedByUpper`: **128** DDA steps
   - `traceLocalShadow`: **32** DDA steps (keep shadow-casting local light ranges reasonable)
   - `traceDirectionalShadow`: **24** DDA steps (very low sun angles cast long shadows that may truncate past 24 tiles)
4. **Upper architecture bounds**: `BottomZ >= 1.0`, `TopZ > BottomZ`, no top roofs rendered (camera elevation is clamped to `[-0.45, 0.45]`, keeping camera Z strictly below `1.0`).
5. **Sprite emissive precision**: quantized to 4 bits (`0..15`, step `1/15 ≈ 0.067`).
6. **Map boundary rule**: border cells (`x == 0`, `y == 0`, `x == Width - 1`, `y == Height - 1`) must block movement, jumping, crouching, and rays, and cannot be doors.
7. **Road markings length**: `RoadMarkings` (and any populated ramp/opposing band) must have exactly `Map.Height + 1` samples (one per integer row edge).
8. **UI provider limits**: `SdlUiRenderer` bundles only `NotoSans` and `RobotoMono` (matched by `"mono"` in `UiFont.Family`) and does not implement native OS text editing/IME for `UiTextInput`.
9. **HLSL compilation**: modifying `Engine/WolfSlop.Engine.Sdl/Shaders/*.hlsl` requires rebuilding both `.spv` and `.dxil` plus `sources.json` via `Engine/Tools/ShaderCompiler` (Windows `SDL_shadercross` dependency).
