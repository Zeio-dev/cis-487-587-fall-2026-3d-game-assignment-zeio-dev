# 3D Game Project – Abyss Drake Dungeon

A 3D action game made in Unity. Fight your way through a dungeon of Rocklings and a Cinder Warden, open the way to the boss arena with a key, and take on the Abyss Drake. It's a three-phase boss fight that ends with the drake trapping you in light and turning your own shadow into an enemy that fights with your moves.

**Play it in your browser:** https://zeio-dev.github.io/cis-487-587-fall-2026-3d-game-assignment-zeio-dev/ *(available once the web build is published; see "Publishing" below)*

---

## Controls

| Action | Key |
|---|---|
| Move | W A S D |
| Jump | Space |
| Sprint | Hold Left Shift while moving (Left Ctrl also works) |
| Sword combo | Left Click (tap up to 7 times) |
| Heavy slam / charged lunge | Hold Left Click |
| Air combo | Left Click in the air (up to 5 hits) |
| Fireball (hold to charge, auto lock-on) | Right Click |
| Shield bubble | Hold Left Shift while standing still |
| Flash step dodge / air dash | Tap Left Shift + a direction |
| Kneel and heal (uses magic) | Hold C |
| Interact (keys, gates, chest, portal) | E |
| Ultimate (full gauge) | Tab |
| Abilities: Thunder / Fire Bolt / Ice Chamber | 1 / 2 / 3 |
| Switch camera | V |
| Pause / see all controls | Esc or P (**use P in the browser**: Esc there just frees the mouse) |

In the browser, click the game once to capture the mouse.

## How to play

1. Explore the dungeon. Rooms wake up as you walk in. Rocklings burst out of the floor, and the **Cinder Warden** mini-boss guards the way.
2. Defeated enemies drop small crystals: **red** restores health, **blue** restores magic. Large crystals fill the magic gauge.
3. Find the **gold key** and press **E** at the locked gate. The **reward chest** grants an extra heart.
4. Enter the boss arena. The gate closes behind you until the **Abyss Drake** is defeated.
5. Build up the ultimate gauge, press **Tab** to unleash it, and use **1 / 2 / 3** for your abilities.
6. Defeat the drake, then step into the **exit portal** (E) to finish the level.

If you die, you can respawn or restart. In the boss fight, the drake starts over from phase 1.

## Features

**The player**
- A sword knight with a 7-hit ground combo, a 5-hit air combo, a heavy slam and a charged lunge.
- Fireballs that charge up and lock on to the nearest enemy.
- Left Shift does everything defensive:
  - a shield bubble that shrinks as it soaks up hits
  - a flash step that leaves a glowing afterimage and streak of light, and makes you invulnerable during the dash
  - sprinting
  - a once-per-jump air dash
- Kneel to heal, paid for with magic.
- Heart-based health that grows with heart containers.
- **Ultimate:** while the gauge drains you get unlimited magic and no cooldowns, every hit counts as a heavy attack, and each ability is 3x stronger.
- **Abilities:**
  - **Thunder:** a storm cloud that strikes enemies inside a ring.
  - **Fire Bolt:** a burning rush.
  - **Ice Chamber:** an ice mirror with a clone that throws homing ice needles.
- Real humanoid animations (idle, walk, run, sprint, fall, roll, kneel) that blend by speed, with the attack poses layered on top.

**The enemies**
- **Rocklings:** small rock creatures that waddle up and headbutt in quick bursts.
- **Cinder Warden:** a mini-boss with a red danger zone on the floor before every attack:
  - a punch
  - a five-rock throw
  - an earthquake that stuns (jump to dodge it)
  - It drops a heart container when defeated.
- **Abyss Drake (final boss):**
  - **Phase 1:** slow shadow orbs that swell into domes. A white orb binds you in rings of light, then your binding turns black and rises as your **Shadow Double**.
  - **Phase 2:** meteor showers. It summons two Cinder Wardens.
  - **Phase 3:** fast triple orbs, a meteor rain and teleporting around the arena.
  - A spinning ward that blocks all damage for a few seconds at set health marks.
  - Its meteors can drop health and magic crystals. Its attacks also hurt the smaller enemies.
- **Shadow Double:** a pitch-black copy of the player with red eyes, built from your own model, stats and moves:
  - It uses your sword combos, heavy slam, fireballs, flash step, Thunder and Fire Bolt, plus its own ultimate.
  - It copies your abilities as you use them.
  - It heals by draining Rocklings, but only at 75%, 25% and 5% health.
  - It never blocks, and it pauses after every attack so you can counter.

**Presentation**
- **HUD:**
  - hearts
  - a segmented magic meter
  - an ultimate gauge
  - skill buttons
  - boss and enemy health bars
  - a round minimap
- **Control tips:** they pop up the first time each control matters. The pause menu lists every control and has mouse settings.
- **The boss arena:** a radiant royal hall in white marble and gold, with a gold sunburst emblem, a crown medallion and a royal carpet, lit with soft white light so the enemies stand out.
- **Effects, all built in code:**
  - sword trails
  - hit-stop
  - lightning
  - shockwaves
  - floor danger zones
  - meteors
  - smoke and sparkles
  - screen shake
- A death screen with respawn, and an exit screen.

## Built with

- **Unity 6** (6000.6.4f1), Universal Render Pipeline
- C# scripts in `Assets/_Game/Scripts`. Almost everything (effects, HUD, materials, boss systems) is built in code.
- Models made in Blender and Maya (`Assets/_Game/Enemies`, `Assets/_Game/Levels`, `Assets/_Game/Player`)
- Human Basic Motions animation pack (Kevin Iglesias) for the player's movement clips

## Opening the project

1. Install **Unity Hub** and Unity **6000.6.4f1** (or the closest Unity 6 version).
2. Clone or download this repository.
3. In Unity Hub, choose **Add → Add project from disk** and select the project folder.
4. Open `Assets/Scenes/SampleScene.unity` and press **Play**.

## Main scripts

| Script | What it does |
|---|---|
| `PlayerMovement` / `PlayerController` | Walking, sprinting, jumping and physics for the player |
| `KnightBody` / `KnightRig` / `HumanoidLocomotion` | Builds the player's model, its attack poses and its speed-matched animations |
| `KnightCombat` / `SwordFx` / `MagicBolt` | Sword combos, heavy attacks, fireballs and their effects |
| `PlayerDefense` / `FlashStepFx` | Shield, flash step, sprint and air dash |
| `PlayerHeal` / `PlayerMagic` / `PlayerUltimate` / `PlayerAbilities` | Healing, the magic gauge, the ultimate and the three abilities |
| `ThunderStorm` / `Lightning` / `IceChamber` | The ability effects |
| `Health` / `PlayerDeath` / `PlayerStun` | Health and damage, dying and respawning, stuns |
| `Rockling` / `CinderWarden` / `EnemyAI` / `EnemySpawner` | The dungeon's enemies and how they spawn |
| `AbyssDrakeAI` / `AbyssDrakeShield` / `AbyssBinding` | The final boss: its phases, orbs, meteors, ward and binding |
| `ShadowDouble` | The player's shadow copy, with its moves, cooldowns and Rockling healing |
| `BossArenaLock` / `ArenaRadiance` | Locks the boss arena and restyles it as the royal hall |
| `KeyPickup` / `KeyLockedGate` / `SealedGate` / `RewardChest` / `ExitPortal` | Dungeon progression |
| `LootCrystal` / `CrystalPickup` / `HeartContainerPickup` | Pickups |
| `GameHud` / `PauseMenu` / `ControlHints` / `MiniMap` / `DeathScreen` / `ExitScreen` | The HUD, menus, tips and end screens |

## Publishing

- **Web (GitHub Pages):**
  1. In Unity, choose **Tools → Web Build → Build Web Version (docs folder)**. This applies the web settings (compression disabled) and builds into a `docs/` folder at the root of this repository. It also saves the player's animation clips and the shaders the code needs in `Assets/_Game/Resources/WebBuild`, so the browser version matches the editor.
  2. Commit `docs/` and push to `main`.
  3. On GitHub, open the repo's **Settings → Pages**, choose **Deploy from a branch**, and select **main** and **/docs**.
- **Windows:** **File → Build Profiles → Windows → Build**, into a folder outside the project. Zip that whole folder; it runs on any Windows PC from the `.exe`.

Project write-ups (prototyping, postmortem) are in the `Documentation` folder.

## Credits

Made by **Zeio-dev** for class.
- Player movement animations: *Human Basic Motions FREE* by Kevin Iglesias (Unity Asset Store).
- Unity Starter Assets (Unity Technologies).
