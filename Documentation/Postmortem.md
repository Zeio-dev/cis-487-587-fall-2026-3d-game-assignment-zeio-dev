# Postmortem – Abyss Drake Dungeon

A look back at the 3D game project (November 2 – December 8, 2026): what went well, what went wrong, and what I'd do differently.

**Play the build:** https://zeio-dev.github.io/cis-487-587-fall-2026-3d-game-assignment-zeio-dev/

---

## The game in one paragraph

A 3D action game made in Unity 6 (URP). You fight through a dungeon of Rocklings and a Cinder Warden mini-boss, use a gold key to reach the boss arena, and defeat the Abyss Drake. It's a three-phase fight that turns your own shadow against you. The player has:
- a 7-hit sword combo and charged fireballs
- a shield, a flash-step dodge and healing
- an ultimate gauge that powers three abilities

---

## What went well

**1. Building systems in code.**
Most of the game is created from C# when it runs:
- effects and materials
- the HUD and menus
- the boss arena's look
- the enemies' danger zones

I could change a number and see the result right away, without rebuilding prefabs by hand. When the dungeon model was re-exported, the setup scripts found the rooms by name and rebuilt everything.

**2. Telegraphed enemy attacks.**
Every enemy attack shows a red zone on the floor that fills up before it hits. This made the combat feel fair. When you get hit, you know why.

**3. Playtesting from recordings.**
Recording play sessions and reviewing them step by step found problems I didn't notice while playing:
- the Shadow Double blocking every hit
- its feet sliding
- the arena being too dark to see enemies

Each problem became a specific fix.

**4. Combat feel.**
Hit-stop, slash arcs, blade trails and screen shake made a big difference for little code. Attacks feel heavy even with simple models.

**5. A real web build.**
The game runs in the browser from a link, so anyone can play it without installing Unity.

---

## What went wrong

**1. The Shadow Double was too hard at first.**
My first version could block every attack with a shield, attacked almost nonstop, and healed whenever it was low. It was frustrating rather than challenging. I fixed it by:
- removing blocking
- adding a recovery pause after every attack and a cooldown on each move
- limiting healing to three moments (75%, 25% and 5% health)

**Lesson:** a boss that copies the player needs to be weaker than the player in clear ways, or it feels unfair.

**2. Visual readability.**
The original boss arena was dark with a red sigil, and the boss and shadow are dark too. Enemies blended into the floor. Bloom glow made it worse. Restyling the arena as a bright white-and-gold hall fixed it.

**Lesson:** pick the arena's colours based on the enemies that fight in it.

**3. Editor-only code that would have broken the build.**
Some things only worked inside the Unity editor. The player's animation clips were loaded by editor-only code, and some shaders were only included because the editor had them open. These problems only appeared when preparing the web build.

**Lesson:** make a test build early, not at the end.

**4. Animation mismatches.**
Mixing two animation methods (real animation clips plus code-rotated joints for attack poses) caused problems:
- stretched arms
- sliding feet when the clip speed didn't match the movement speed

Matching each clip's playback speed to the real movement speed fixed the sliding.

**5. Scope.**
The boss fight grew a lot:
- three phases
- orbs, meteors and a ward
- summoned mini-bosses
- a binding attack
- a full copy of the player

It's the best part of the game, but it took a large share of the time, and every new feature needed its own balancing.

---

## What I'd do differently

- **Build for the web in the first week**, then rebuild regularly, to catch editor-only problems early.
- **Plan the boss's difficulty on paper first:** how often it attacks, how long its openings are, and how much it can heal. That beats tuning it after it's built.
- **Choose one animation approach early** (clips or code), rather than combining them late.
- **Keep the scene saved in a clean state.** Some of the player's components existed only at runtime, which made the saved scene different from what was actually played.
- **Playtest with other people sooner.** Recordings helped, but fresh players find different problems.

---

## Final numbers

| | |
|---|---|
| Development time | Nov 2 – Dec 8, 2026 (about 5 weeks) |
| Engine | Unity 6 (6000.6.4f1), Universal Render Pipeline |
| Game scripts | about 80 C# scripts in `Assets/_Game/Scripts` |
| Enemies | Rocklings, the Cinder Warden, the Abyss Drake and the Shadow Double |
| Player abilities | Sword combos, fireball, shield, flash step, heal, ultimate, Thunder, Fire Bolt, Ice Chamber |
| Web build size | about 58 MB |
