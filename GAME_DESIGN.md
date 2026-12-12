# Race Imperialis — Game Design

You play a priest of a street-racing sect in a Byzantine-inspired retrofuturist empire. The sect believes the god worshipped by the state Church was the greatest racer who ever lived. To worship that god, you drive as fast as you can. Every civilian you overtake is absolved of their sins. If you slow down enough, the Church catches you.

## World and tone

The empire is a deeply religious society. The state Church and the racing sect worship the same god, and the sect considers street racing its highest form of worship. Treat the premise with exaggerated ceremonial seriousness. The satire comes from applying that grandeur to something as mundane as passing another car.

Warhammer 40,000 is a reference for scale, ornamentation, and satire. Race Imperialis draws its visual identity from Byzantium and uses original names and iconography. Give buildings, cars, and machinery fine ornamentation and a retrofuturist look. Use detailed textures to bring that ornamentation into the Wolfenstein-like WolfSlop renderer.

Use Constantinople's shallow domes, semicircular arcades, and alternating courses of brick and pale stone for the capital. In the racing car, use blackened metal, worn oxblood leather, and tarnished brass. Keep the brightest accents on the instrument markings and needles.

Capital Highway runs through a fortress city. Foundry basilicas, tall gate piers, heavy riveted ironwork, and smoke dominate the roadside. Surfaces are matte and soot-stained. Use warm lamps sparingly so lane markings and hazards read at speed.

Put the future in working hardware. Highway gates carry illuminated route boards, tunnels have cold service lights and exposed utility trunking, and battered concrete dividers carry conventional reflectors. The driver's car is a formal oxblood grand tourer with a long hood, an upright grille, and heavy iron trim. Civilian traffic mixes worn estate wagons, three-box sedans, and compact hatchbacks.

Give the cars recognizable body proportions and original service hardware. The grand tourer has smoked amber lamp slots, hood louvers, and a ribbed trunk panel with brass corner guards. Civilian vehicles use modular lamp units, inset tow sockets, cable channels, and removable service panels. Keep bodywork worn and the equipment small enough to read as practical.

Cars use 16 azimuth views. The player's grand tourer has separate art for steep chase-camera views, with the same customization visible on the roof, hood, and trunk. In chase view, size the sprite from the chassis and align the near tires to the road. A ground-plane shadow follows the car's physical position and heading.

The empire's official emblem is a gold wheel with eight straight spokes, trefoil tips, and a braided rim. State banners carry it on crimson cloth, and public monuments render it in stone, bronze, and mosaic. Use simple bead or spike finials on rooftops and fixtures. The racing sect's emblem is a brass motorsport wheel with five broad, straight spokes, a plain circular rim, and a round lugged hub. Keep the design reflection-symmetric.

## The highway run

1. Drive a road that generates as you go. Bends and changing roadside architecture give the route variety.
2. Read civilian traffic and find room to pass. Neutral drivers go about their business, adjusting speed, braking, and changing lanes.
3. Keep your speed above the Church's minimum-speed threshold. Church enforcers are implied to be pursuing you offscreen. Falling below the threshold means capture and ends the run.
4. Overtake a civilian to perform an absolution. Each overtake earns reputation and can also yield a random donation.

The pursuit is expressed through the speed rule. That lets the road generator discard old geometry as it streams new sections without needing to simulate pursuing cars far behind the player.

## Progression

| Resource | How the player earns it | How the player spends it |
| --- | --- | --- |
| Reputation | Guaranteed for each qualifying civilian overtake | Upgrade the sect and grow its influence |
| Donation currency | Randomly awarded alongside reputation on an overtake. Higher sect influence increases donations. | Upgrade the player's car |

An overtake serves as both a driving maneuver and an act of worship. Sect upgrades grow the religious movement and improve its donations, which in turn fund car upgrades. The overtake rules, upgrade timing, and balance are open.

## Music and audio

Phonk is the sect's liturgical music and a core part of the game's identity. Blend a hard-hitting phonk groove with church chants, a choir, and recitative. Keep lyrics sparse and the tone slightly gothic and deliberately ironic.

## Current build

| Area | What the repository has today |
| --- | --- |
| Drive | Capital Highway, a seeded, streaming road with boulevard, tunnel, and industrial sections, bends, changing widths, ramps, opposing lanes, and roadside obstacles. [GeneratedHighway.cs](RaceImperialis/Game/Highway/GeneratedHighway.cs) |
| Time of day | Each run moves from evening sun through a low dusk sun to night with dim ambient and artificial lights. Each phase uses a separate 4096×2048 city panorama. The sun and moon are reserved for a future independent rendering pass. A long tunnel reserved beyond the loaded road hides the switch. Phase timing is configured in [gameplay-settings.json](RaceImperialis/Content/gameplay-settings.json). |
| Civilian traffic | Cars run in both directions, adjust their speed, and change lanes. [HighwayTraffic.cs](RaceImperialis/Game/Highway/Traffic/HighwayTraffic.cs), [HighwayTrafficDriver.cs](RaceImperialis/Game/Highway/Traffic/HighwayTrafficDriver.cs) |
| Engine | The game uses the WolfSlop submodule and its SDL3/SDL GPU provider. [Engine README](Engine/README.md) |

The pursuit, absolution rewards, sect and car progression, and soundtrack described above are design direction. The [README](README.md) has launch instructions and verification commands.

## Open design questions

- **Pursuit.** What is the minimum speed, when does enforcement start, and how does the player read the danger through the HUD, audio, or visuals? How should crashes affect capture?
- **Overtakes.** What counts as a pass around lane changes, ramp merges, and opposing traffic? Can the same civilian grant another absolution if passed again?
- **Progression.** Where and when can players upgrade the sect or car? Does greater influence raise donation frequency, donation size, or both?
- **World.** What are the names of the god, state Church, and sect? How does the Church describe the sect?
- **Music.** Can the driver or people in the world hear the liturgy? Should the music react to pursuit pressure or change by district?

## Idea backlog

- Hide a skybox change inside a tunnel so the player emerges into a different district without a visible transition.

Add loose ideas here with the player experience they would support. Put unresolved rules under Open design questions. When a decision is made, fold it into the relevant design section. Update Current build as features land.

## Source notes

This document summarizes the Obsidian project at `Projects/Race Imperialis/`, including the index and the notes `Setting.md`, `Premise.md`, `Gameplay.md`, `Tech & Engine.md`, and `Music & Audio.md`. It brings the design into the repository so contributors can read it without access to the vault.
