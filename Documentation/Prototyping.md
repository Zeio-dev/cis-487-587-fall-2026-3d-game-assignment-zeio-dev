# Prototyping – Abyss Drake Dungeon

How the game went from an empty Unity project to the finished dungeon and boss fight, with what each prototype tested and what changed because of it.

**Play the build:** https://zeio-dev.github.io/cis-487-587-fall-2026-3d-game-assignment-zeio-dev/

---

## Timeline

| Date | Milestone |
|---|---|
| Nov 2 | Project created (Unity 6, URP) |
| Nov 12 | Imported assets: Starter Assets and the Human Basic Motions animation pack |
| Nov 21–24 | First-person player and camera prototype; movement script; camera tuning and sprint |
| Nov 25 | First dungeon map |
| Dec 3 | Map pass 2 and the HUD |
| Dec 4 | Enemy AI: Rocklings and the Cinder Warden |
| Dec 5 | Abyss Drake boss fight, player abilities and the dungeon finale |
| Dec 8 | Playtest fixes, final polish, README and the web build |

---

## Prototype 1: Movement and camera (Nov 21–24)

**Goal:** make moving around feel good before building anything else.

- I started with a capsule player and a **first-person camera** (`PlayerCam`), with a `PlayerMovement` script for walking, jumping and sprinting.
- Several passes on the movement script tuned speed, acceleration and how the player stops.
- **What I learned:** first person made it hard to see enemies around you and to read attack zones on the floor. I added a **top-down / third-person camera** and a key (V) to switch between the two. The top-down view became the main way to play, because the combat needs you to see the floor around the player.

## Prototype 2: The dungeon map (Nov 25 – Dec 3)

**Goal:** a layout that paces the game: explore, fight, find a key, then the boss.

- I built the dungeon as a model (`Dungeon_Level.fbx`, `Dungeon_Props.fbx`) with numbered rooms joined by corridors, ending in the boss arena (`Room_05_BossArena`).
- Gameplay was added to the map from code and editor tools rather than by hand:
  - braziers get real lights (`BrazierLights`)
  - crystals become pickups (`CrystalSetup`)
  - the gold key is wired to its gate (`KeyGateSetup`)
  - the boss arena locks behind you (`BossArenaLock`)
- **What I learned:** doing it in code meant that re-exporting the map didn't break anything. The scripts find objects by name and set them up again.

## Prototype 3: The HUD (Dec 3)

**Goal:** show health, magic and abilities clearly without finished art.

- I made a HUD mock-up first, then `GameHud` builds it in one step:
  - a heart health bar
  - a segmented magic meter
  - skill buttons
  - a round minimap
- **Placeholder art drawn in code** (`HudArt`) let me test the layout before real art existed. Each image is saved as a PNG so it can be swapped later.
- Control tips pop up the first time each control matters (`ControlHints`), so there's no long tutorial screen.

## Prototype 4: The player character and combat

**Goal:** turn the capsule into a character whose attacks feel heavy.

- **Version 1:** a low-poly knight built from code (`KnightBody`, `LowPolyMesh`) and animated by rotating its joints (`KnightRig`).
- **Version 2:** a humanoid model with real animation clips (idle, walk, run, sprint, fall) that blend by speed (`HumanoidLocomotion`), plus my own **roll** and **kneel** clips made in Maya. The knight's attack poses are layered on top.
- **Combat prototypes:**
  - a 7-hit sword combo, an air combo, a heavy slam and a charged fireball
  - "game feel" effects (`SwordFx`): slash arcs, blade trails, hit-stop and screen shake
- **Defense and abilities:**
  - Left Shift does everything defensive: shield, flash step, sprint and air dash.
  - Healing (kneel) costs magic.
  - An ultimate gauge powers three abilities: Thunder, Fire Bolt and Ice Chamber.

## Prototype 5: Enemies (Dec 4)

**Goal:** enemies that are fair to fight: you can always see an attack coming.

- **Rocklings:** weak enemies that spawn from the floor in waves when you enter a room (`EnemySpawner`). They waddle up and headbutt.
- **Cinder Warden:** a mini-boss with three attacks:
  - a punch
  - a rock throw
  - an earthquake that stuns (jump to dodge it)
- **Telegraphs:** every attack is announced by a **red zone that fills up on the floor** (`AttackTelegraph`). This came out of testing: attacks without a warning felt unfair, so every enemy attack got one.

## Prototype 6: The Abyss Drake boss (Dec 5 – Dec 8)

**Goal:** a final fight that changes as it goes on.

- **Three phases by health:**
  - slow shadow orbs
  - then meteor showers and summoned Cinder Wardens
  - then fast orbs, meteor rain and teleporting
- **The Shadow Double:** the drake binds you in rings of light, and your binding rises as a black copy of you that uses your own moves and abilities.
- **Arena look:** the arena began dark, with a red sigil on the floor. Enemies were hard to see against it, so I restyled it as a **bright royal hall** in white marble and gold (`ArenaRadiance`). Dark enemies now stand out against the floor.

---

## Playtest-driven changes

I recorded playtests and went through them to find problems. The main changes:

| Problem seen in playtest | Change |
|---|---|
| The Shadow Double blocked almost every hit with a shield | It can't block at all; every hit lands |
| It attacked nonstop and overwhelmed the player | It pauses to recover after every attack, each move has a cooldown, and combos are shorter |
| Its animations looked wrong: sliding feet and stretched arms | It uses the player's own walk/run blending and attack poses |
| It healed too often | It can heal only at 75%, 25% and 5% health |
| Its position was off after spawning (sunk into the floor) | It's placed from the floor height under the player's feet |
| The drake's attacks forced it to dodge and teleport | The drake's attacks don't affect it; they hit the smaller enemies instead |
| The boss fight needed more rewards | Meteors can drop health and magic crystals, and more Rocklings spawn |
| The bloom glow made the arena hard to read | Glow removed; soft white lighting instead |

## Web build prototype (Dec 8)

Getting the game to run in a browser exposed problems that didn't appear in the editor:

- **Missing animations:** the player's animation clips were only loaded by editor code, so a build would have had a stiff player. They're now saved in an asset the build can load.
- **Missing shaders:** effects made in code (glowing and see-through materials) can lose their shaders in a build. I added "keeper" materials so Unity includes them.
- **Quit buttons:** browsers can't quit a game, so the web version hides them.
- **Publishing:** a menu item (Tools → Web Build) applies the settings and builds into `docs/` for GitHub Pages.
