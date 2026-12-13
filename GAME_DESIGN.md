# Race Imperialis — Game Design

You play a priest of a street-racing sect in a Byzantine-inspired retrofuturist empire. The sect believes the god worshipped by the state Church was the greatest racer who ever lived. You worship by driving fast, absolving civilians by overtaking them, and dueling rival priests for standing in the sect. Stay on the road for your planned run while the Church's police try to box you in.

## World and tone

The empire is a deeply religious society. The state Church and the racing sect worship the same god, and the sect considers street racing its highest form of worship. Treat the premise with exaggerated ceremonial seriousness. The satire comes from applying that grandeur to something as mundane as passing another car.

Warhammer 40,000 is a reference for scale, ornamentation, and satire. Race Imperialis draws its visual identity from Byzantium and uses original names and iconography. Give buildings, cars, and machinery fine ornamentation and a retrofuturist look. Use detailed textures to bring that ornamentation into the Wolfenstein-like WolfSlop renderer.

Use Constantinople's shallow domes, semicircular arcades, and alternating courses of brick and pale stone for the capital. In the racing car, use blackened metal, worn oxblood leather, and tarnished brass. Keep the brightest accents on the instrument markings and needles.

Capital Highway runs through a fortress city. Foundry basilicas, tall gate piers, heavy riveted ironwork, and smoke dominate the roadside. Surfaces are matte and soot-stained. Use warm lamps sparingly so lane markings and hazards read at speed.

Put the future in working hardware. Highway gates carry illuminated route boards, tunnels have cold service lights and exposed utility trunking, and battered concrete dividers carry conventional reflectors. The driver's car is a formal oxblood grand tourer with a long hood, an upright grille, and heavy iron trim. Civilian traffic mixes worn estate wagons, three-box sedans, and compact hatchbacks.

Give the cars recognizable body proportions and original service hardware. The grand tourer has smoked amber lamp slots, hood louvers, and a ribbed trunk panel with brass corner guards. Civilian vehicles use modular lamp units, inset tow sockets, cable channels, and removable service panels. Keep bodywork worn and the equipment small enough to read as practical.

Cars use 16 azimuth views. The player's grand tourer has separate art for steep chase-camera views, with the same customization visible on the roof, hood, and trunk. In chase view, size the sprite from the chassis and align the near tires to the road. A ground-plane shadow follows the car's physical position and heading.

The empire's official emblem is a gold wheel with eight straight spokes, trefoil tips, and a braided rim. State banners carry it on crimson cloth, and public monuments render it in stone, bronze, and mosaic. Use simple bead or spike finials on rooftops and fixtures. The racing sect's emblem is a brass motorsport wheel with five broad, straight spokes, a plain circular rim, and a round lugged hub. Keep the design reflection-symmetric.

## Roadside environments

Vary solid walls with stretches of mesh fencing or grates that keep the roadside inaccessible while revealing buildings and activity behind them. Use WolfSlop's ability to stack multiple levels for roadside structures. Give roadside houses fixed orientations. A small set of angle-based views could add depth while keeping each house anchored to the world. Wall textures must tile seamlessly. Standalone props can use unique textures.

| Environment | Roadside details | Highway fragment and traffic |
| --- | --- | --- |
| Residential | Multi-storey Gothic row houses, courtyards, and hooded pedestrians moving behind wrought-iron mesh | Deep bends and changing lane widths. Sedans and hatchbacks. |
| Industrial | Tall foundry halls, workers and flatbeds in loading yards, and animated chimney smoke | Narrower approaches and a longer two-lane stretch. Wagons and sedans. |
| Agricultural | Grain fields, fortified granaries, worker cottages, and iron wind pumps | Shallow bends and a broad four-lane stretch with open sightlines. Wagons and some hatchbacks. |

Give each environment its own props, textures, and skyline. Covered connectors hide the change of panorama between districts in both directions. A player can enter any environment at any time of day. The capital uses four painted skies, and the foundry and grain districts use their own panoramas with a lighting grade for each phase.

Roadside blocks mix low shops, mid-rise buildings, and set-back skyscrapers with stone buttresses and copper crowns. Side streets branch into the blocks and connect to rear lanes where there is room. People walk on the sidewalks between buildings and civilian cars park along the curb. Farm roads lead between cottages, granaries, and fields. Masonry tunnel covers in built-up districts leave the surrounding blocks visible on the approaches.

## The highway run

Drive a road that generates as you go, with bends and changing roadside architecture. Either direction is valid. Keep a small buffer of recent road sections behind the driver. When the driver turns around, use that buffer to connect newly generated sections in their new direction of travel.

Read traffic and find room to pass. Civilian drivers go about their business, adjusting speed, braking, and changing lanes. Opportunities include routine absolutions and occasional duels with rival priests. The run succeeds when the player reaches the planned duration.

### Police pursuit and defeat

Generate visible Church police cars that chase the player and try to box them in. The player can pull away by exceeding the police cars' top speed. If police catch up, the player still has a chance to break free. Only check for insufficient movement when police are blocking the driver. A timed run has no distance target or minimum average speed.

Until pursuit is implemented, a temporary inactivity rule prevents parking and circling in place. The player has 15 seconds to move 20 metres from the last anchor along the highway in either direction. Reaching that displacement resets the anchor and timer. The last five seconds show KEEP MOVING. Pausing freezes the clock. Replace this rule when police arrive.

### Collisions and durability

Impacts reduce vehicle durability according to relative impact speed. As damage accumulates, handling deteriorates slightly so the driving still feels arcade-like. Wrecking the car ends the run. Hitting a civilian also costs reputation based on the relative speed of the collision. This penalty is independent of any reward for passing that car.

A run begins with 100 durability. Damage rises linearly from zero at 10 km/h closing speed to a wreck at 250 km/h. A continuous scrape counts at its peak closing speed. Civilian impacts deduct one reputation per full 10 km/h above the threshold. Steering input falls by up to 15% as durability runs out.

The hood, cockpit and chase sprite have their own artwork sets for scrapes at 75% durability, heavier damage at 30%, and a wreck at zero. A wrecked hood buckles upward in front of the windshield and blocks the cockpit view. The car stops and the selected camera stays on the wreck for three seconds before results. The player can use V to change the view during this preview. Moving civilian cars become stationary wrecks after hitting another vehicle at a closing speed of 125 km/h or a fixed obstacle at a closing speed of 45 km/h.

### Rival duels

Rivals are priests of the same sect competing for standing. On encountering one, suspend random section generation and attach a handcrafted highway segment at the next available connection point. Use more demanding bends and obstacles on a linear route with no ramps or branches. The duel starts once both racers enter. The first to finish wins. A win grants substantially more reputation than a civilian overtake, and a loss costs reputation.

## Run duration and time of day

The intended run has four equal-length time-of-day segments. Endurance adds one segment per rank to a run starting in daylight.

| Endurance | Segments from a daytime start |
| --- | --- |
| Untrained | Day |
| Rank 1 | Day → evening |
| Rank 2 | Day → evening → sunset |
| Rank 3 | Day → evening → sunset → night |

Endurance progression also unlocks choosing the starting phase and setting a planned exit time before the run. Reaching that time lets the player leave without an early-exit penalty. Leaving early through the menu costs reputation.

Later phases grant more reputation and money. At night, visibility worsens, roads narrow, and roadworks add obstacles. Police send more cars and drive faster. Choosing the starting phase lets players trade an easier run for the greater rewards of later hours.

## Progression

| Resource | How the player earns it | What it does |
| --- | --- | --- |
| Reputation (respect) | Guaranteed for a qualifying civilian overtake. Winning a duel gives a much larger reward. | Raises the sect's renown, which grants talent points |
| Talent points | Granted at renown levels | Unlock and improve abilities in the skill tree |
| Money | Random donations alongside overtake reputation | Buy physical car upgrades |

Overtaking a civilian traveling in the same direction absolves their sins. The reputation award scales with the speed difference at the pass. The pass begins behind the civilian and completes when the player's rear bumper clears their front bumper. Lane changes and connected merges count. Physically divided roads, oncoming cars and being overtaken do not count. Each civilian grants reputation and a possible donation once. The starting reward is 5 reputation plus 1 per full 10 km/h of speed difference, with a 25% chance of receiving 5–15 money. Higher renown increases both the chance of a donation and the chance of a larger amount.

Skills grant abilities and access to equipment. For example, a skill could unlock the use of jet boosters, then money buys one of several booster variants with different prices and performance. Separate penalty-conversion perks for civilian collisions and police arrest are an idea to explore. Each would let the player pay money in place of losing reputation for that event.

### Run settlement

The current daytime run starts with 75 seconds of fuel. The percentage beside the speedometer falls with active run time. An empty tank completes the run. A finish keeps all net reputation, an early exit keeps half rounded down, and a wreck or inactivity keeps none. All settled runs keep donations. Collision deductions cannot reduce previously saved reputation. Restarting mid-run discards unbanked progress. On a tie, defeat takes priority over running out of fuel.

### Capture penalties

By default, police capture forfeits all reputation earned on that run. An early skill reduces the reputation loss and introduces a deduction from that run's earnings.

| Capture mitigation | Reputation earned this run lost | Money earned this run lost |
| --- | --- | --- |
| Rank 1 | 50% | 50% |
| Rank 2 | 25% | 25% |
| Max rank | 10% | 10% |

The first renown level could grant a point for this skill as a mandatory introduction to the tree.

## Music and audio

Phonk is the sect's liturgical music and a core part of the game's identity. Blend a hard-hitting phonk groove with church chants, a choir, and recitative. Keep lyrics sparse and the tone slightly gothic and deliberately ironic.

## Current build

| Area | What the repository has today |
| --- | --- |
| Timed run | Start Run starts a daytime run with a full tank. Both driving views show fuel beside speed. Results offer Run Again or Main Menu. [RunSession.cs](RaceImperialis/Game/Gameplay/Runs/RunSession.cs) |
| Progress | Completed overtakes award reputation and sometimes money. A local profile saves balances, successful runs and total absolutions. Free Drive bypasses settlement. [PlayerProfile.cs](RaceImperialis/Game/Gameplay/Progression/PlayerProfile.cs) |
| Drive | Capital Highway streams in both directions through residential, industrial, and agricultural fragments with their own road layouts, Gothic scenery, and civilian spawn pools. After a turn, the player retraces the nearby road before newly generated sections join it at a section boundary. [GeneratedHighway.cs](RaceImperialis/Game/Highway/GeneratedHighway.cs), [HighwayDistricts.cs](RaceImperialis/Game/Highway/HighwayDistricts.cs) |
| Cockpit | The driver sees the grand tourer's hood out to the front bumper. The hood and headlamps follow the same chassis dimensions used for collisions. The dashboard shows speed in km/h and fuel. On the passenger side, durability, money and reputation sit above a screen with the four latest run events, newest first. The roof pendant swings through turns. [HighwayCarAppearance.cs](RaceImperialis/Game/Player/HighwayCarAppearance.cs), [ExampleHud.cs](RaceImperialis/Game/Presentation/ExampleHud.cs) |
| Time of day | Timed runs stay in daylight. Free Drive starts at bright noon with a high sun and short shadows, then moves through evening and dusk to night with dim ambient and artificial lights. Each district has its own 4096×2048 skyline treatment. The sun and moon are reserved for a future independent rendering pass. A long tunnel reserved beyond the loaded road hides each time change. Phase timing is configured in [gameplay-settings.json](RaceImperialis/Content/gameplay-settings.json). |
| Civilian traffic | Drivers react within sight and predict which lane a merging car will enter. They hold their lane when a faster player pulls away after passing. A trapped driver can panic during an imminent head-on collision. The horn prompts a quicker lane change or an in-lane yield. Its range has a provisional influence setting. [HighwayTraffic.cs](RaceImperialis/Game/Highway/Traffic/HighwayTraffic.cs), [HighwayTrafficDriver.cs](RaceImperialis/Game/Highway/Traffic/HighwayTrafficDriver.cs) |
| Vehicle lights | The player's car and traffic turn on headlights and rear position lights at dusk. Each side casts its own beam, with a short, faint spill behind the car. Brake lights glow when braking in any phase. [HighwayDynamicLighting.cs](RaceImperialis/Game/Highway/HighwayDynamicLighting.cs) |
| Audio | Capital Highway has a phonk track in its playlist, and the options menu includes volume controls. [Map asset](RaceImperialis/Content/maps/capital-highway.json), [README](README.md) |
| Engine | The game uses the WolfSlop submodule and its SDL3/SDL GPU provider. [Engine README](Engine/README.md) |

Police pursuit, endurance, duels, renown levels, talents and car upgrades are planned gameplay. The [README](README.md) has launch instructions and verification commands.

## Open design questions

- **Pursuit.** Over what interval should the required distance be measured, and how does the player read the remaining time to break free?
- **Run planning.** How should the timer and planned exit be presented? Which endurance ranks unlock each start time, and how does a run that starts late handle the end of night?
- **Districts.** Which gameplay mechanics should change with the combination of district and time of day?
- **Progression.** Where and when can players upgrade the sect or car? How does progression affect the horn's influence over civilian drivers? If the arrest penalty-conversion perk is added, how does it interact with capture mitigation?
- **World.** What are the names of the god, state Church, and sect? How does the Church describe the sect?
- **Music.** Can the driver or people in the world hear the liturgy? Should the music react to pursuit pressure or change by district?

## Idea backlog

- Offer a separate distance-based run mode for drivers who want to race to a destination.
- Change roadside fences, surfaces, and structures gradually around district transitions.

Add loose ideas here with the player experience they would support. Put unresolved rules under Open design questions. When a decision is made, fold it into the relevant design section. Update Current build as features land.

## Source notes

This document summarizes the Obsidian project at `Projects/Race Imperialis/`. The index, `Setting.md`, and `Premise.md` cover the world and premise. `In progress/Gameplay.md`, `In progress/Visuals & Environment.md`, `In progress/Tech & Engine.md`, and `In progress/Music & Audio.md` cover the evolving design. The later pursuit and run-timing entries in Gameplay describe the current direction.
