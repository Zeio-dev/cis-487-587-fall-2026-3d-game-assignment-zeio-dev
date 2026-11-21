# Top-down action RPG: setup guide

All gameplay code lives in `Assets/_Game/Scripts`:

| Folder | Script | What it does |
|---|---|---|
| Core | `Health` | HP, i-frames, Damaged/Died events (player AND enemies) |
| Core | `CombatUtil` | Hit detection with `OverlapSphere`/`OverlapBox` |
| Core | `AnimatorBridge` | Skips Animator parameters you don't have yet, so it runs with no animations hooked up |
| Player | `PlayerInputReader` | Gamepad-first bindings, built in code |
| Player | `PlayerController` | CharacterController movement, dodge roll, hitstun, knockback |
| Player | `PlayerCombat` | 5-hit combo, Force Strike, 4 SP skills, auto-aim, lock-on |
| Enemies | `EnemyAI` | NavMesh state machine with telegraphed AoE attacks and poise |
| Enemies | `AttackTelegraph` | Red floor marker that fills during windup |
| Level | `EncounterZone` | Room trigger that locks gates until its enemies are dead |
| Camera | `LockOnCameraTarget` | Frames player and lock-on target together (optional) |

---

## 1. Project settings (one time)

> Shortcut: **Tools > Game Setup > 1. Create Layers + Collision Matrix** does everything in this section.

**Layers** (Project Settings > Tags and Layers). Add:
- `Player` (8), `Enemy` (9), `Environment` (10)

**Physics matrix** (Project Settings > Physics > Layer Collision Matrix):
- Player ↔ Enemy: **ON**, so the player can't walk through enemies
- Player ↔ Environment: ON. Enemy ↔ Environment: ON
- Enemy ↔ Enemy: OFF. NavMesh avoidance already spaces them out, and colliders would make them jitter.

Put all walls, floors and props of your level on the `Environment` layer.

**Input:** your project is already set to the new Input System. Nothing else to configure.

---

## 2. Player

### Option A: one click (recommended)

1. Open the scene where you want the player.
2. Optional: drag your character model into the scene and select it. If nothing is selected, the Kevin Iglesias dummy (`Human_BasicMotionsDummy_M`) is used.
3. Run **Tools > Game Setup > 2. Set Up Player**.
4. Save the scene (Ctrl+S).

This runs every step in Option B below, and also does section 1 (layers and collision matrix) if you haven't yet. The Console lists what it changed and anything it removed. You can undo it all with Ctrl+Z.

Running it again on an existing Player is safe. It re-applies the settings without adding duplicate components. Run it again whenever you swap the character model.

### Option B: by hand

**1. Hierarchy.** Keep the scripts on an empty root and put the model underneath it. The model can then be swapped later without touching any settings.

```
Player                  (Tag: Player, Layer: Player, scripts go here)
└── <your model>        (Layer: Player, Animator lives here)
    └── bones/meshes...
```

- Create an empty GameObject named `Player` at the spot where the player should start. Rotation should be Y only.
- Drag the model in as its child, and set the model's local position and rotation to 0.
- The model's feet must be at the root's origin (y = 0).
- Set **Tag = Player**. Without it, enemies won't find the player.
- Set **Layer = Player**, and choose "Yes, change children" when asked.

**2. Remove conflicting components** from the root and all children:

| Remove | Why |
|---|---|
| `ThirdPersonController`, `StarterAssetsInputs`, `PlayerInput`, `BasicRigidBodyPush` | Starter Assets scripts; they move the character too |
| `Rigidbody` | A CharacterController must not also have physics pushing it |
| Any `Collider` on the model or its children | They snag the CharacterController; the controller capsule is the only collider needed |

**3. Add components to the `Player` root** in this order. Adding `PlayerController` auto-adds the first three.

| Component | Settings |
|---|---|
| `CharacterController` | Center (0, 0.9, 0) · Radius 0.35 · Height 1.8 · Step Offset 0.3 · Slope Limit 45 · Skin Width 0.05 · Min Move Distance 0 |
| `Health` | Max Health 100 |
| `PlayerInputReader` | nothing to set |
| `PlayerController` | Camera Transform = Main Camera (leave empty to use `Camera.main` automatically) |
| `PlayerCombat` | **Enemy Mask = Enemy**. Everything else has working defaults. |

The capsule should wrap the model from feet to head. For a model that isn't about 1.8 m tall, use Height = model height, Center Y = Height / 2, and Radius ≈ Height × 0.2.

**4. Animator** (on the model):
- **Apply Root Motion = OFF.** The scripts move the character.
- Any Animator Controller works for now, since missing parameters are ignored. Section 7 lists the parameters to add.

### Inspector reference

**PlayerController**

| Field | Default | Effect |
|---|---|---|
| Move Speed | 6 | Run speed (m/s) |
| Acceleration | 60 | Higher = snappier start/stop. 20–30 feels heavier. |
| Turn Speed | 1080 | Degrees/s the character turns toward the stick |
| Gravity | -30 | Stronger than real gravity so stepping off ledges doesn't feel floaty |
| Dodge Distance / Duration | 4.5 / 0.35 | Roll length and time |
| I Frame Duration | 0.3 | Invulnerable time from the start of the roll |
| Dodge Cooldown | 0.15 | Gap before you can roll again |
| Hit Stun Duration | 0.3 | Time you can't act after being hit (ignored with super armor) |
| Mercy Invulnerability | 0.5 | Invulnerable after a hit, so a crowd can't juggle you |
| Knockback Decay | 12 | How quickly knockback slows down |

**PlayerCombat**

| Field | Effect |
|---|---|
| Combo (5 entries) | One entry per swing. Edit damage, timing (`Hit Delay` / `Duration`), size (`Reach` / `Radius`) and forward step (`Lunge Distance`). Add or remove entries to change combo length. |
| Combo Reset Time | Pause allowed between swings before the combo restarts at hit 1 |
| Input Buffer Time | How early you may press attack for the next swing to queue |
| Force Strike Hold Time | How long to hold attack before charging starts |
| Skills (4 entries) | `Sp Cost` = how many hits to charge; `Super Armor` = can't be flinched while casting |
| Auto Aim Range / Angle | Attacks snap to the nearest enemy within this range and this cone around the stick direction |
| Lock On Range | Max distance for lock-on |
| Hit Stop Duration | Brief freeze on hit for impact (0 = off) |
| Impulse | Optional `CinemachineImpulseSource` for screen shake (section 3) |

### Test it

Without enemies or animations set up yet, press Play and check:

1. **Ground.** The player stands on the floor, neither falling through nor floating. If it falls, the floor needs a collider. If it floats, the capsule's Center/Height is wrong, or the model's feet aren't at y = 0.
2. **Move.** The left stick or WASD moves the player relative to the screen, and the player turns to face the movement direction.
3. **Walls.** Walk into a wall: the player slides along it. Walk onto a ramp or a small step: the player climbs it.
4. **Dodge.** A / Space makes a quick dash. Standing still with no stick input gives a backstep.
5. **Attack.** Select the Player in the Hierarchy during Play mode. The orange gizmo sphere is the hit area; tune `Reach`/`Radius` until it covers the weapon swing.
6. **Gamepad.** Plug in a controller at any time; there's no menu setting to change.

### Troubleshooting

| Problem | Fix |
|---|---|
| Player doesn't move at all | Check the Console for errors; make sure `PlayerInputReader` is enabled and only one copy exists |
| Movement is rotated oddly (up goes diagonal) | Expected with a 45° camera yaw: "up" is up *on screen*. Make sure Camera Transform is the real game camera. |
| Character slides or moves twice as far | Apply Root Motion is on; turn it off |
| Jitters or gets stuck on flat ground | A leftover collider or Rigidbody on the model; remove it |
| Enemies ignore the player | Root isn't tagged `Player`, or the layer isn't `Player` (EnemyAI damages the Player layer only) |
| Attacks never hit | `PlayerCombat > Enemy Mask` isn't set to `Enemy`, or the enemies aren't on the Enemy layer |

### Controls

| Gamepad (Xbox / PS) | Keyboard | Action |
|---|---|---|
| Left stick | WASD | Move (camera-relative) |
| X / Square | J / LMB | Attack: tap = combo, **hold = charge Force Strike** |
| A / Cross | Space | Dodge roll (i-frames; cancels attacks) |
| Y / Triangle, B / Circle, LB / L1, RB / R1 | 1–4 | Skills 1–4 (fire when SP is full; cancel normal attacks) |
| LT / L2 | Tab / RMB | Toggle lock-on |
| Right stick flick | Q / E | Switch lock-on target |
| RT / R2 | R | Dragon (event exists, not implemented yet) |

To change a binding, edit `PlayerInputReader.Awake()`.

---

## 3. Camera (Cinemachine, no code)

1. **GameObject > Cinemachine > Cinemachine Camera**. This adds a CinemachineBrain to Main Camera.
2. On the CinemachineCamera:
   - **Tracking Target** = Player
   - **Position Control = Position Composer**
     - Camera Distance: **14**
     - Damping: (0.5, 0.5, 0.5)
     - Dead Zone: small, around 0.05, so tiny steps don't move the camera
   - **Rotation Control = None.** The camera keeps whatever rotation you give its transform.
   - Lens: Field of View **30–35**. A low FOV gives a flatter, more isometric look.
3. Set the CinemachineCamera **transform rotation to (50, 45, 0)**. Pitch 50 is a typical top-down angle. Yaw 45 gives a diagonal view; use 0 for a straight-on view.
4. Movement is camera-relative, so "up" on the stick always means "up on screen", whatever yaw you pick.

**Screen shake:** add `Cinemachine Impulse Source` to the Player and assign it to `PlayerCombat > Impulse`. Then add the **Cinemachine Impulse Listener** extension to the CinemachineCamera.

**Lock-on / boss framing (optional):**
1. **GameObject > Cinemachine > Target Group Camera**, or add a `CinemachineTargetGroup` to an empty object.
2. Add `LockOnCameraTarget` to that object.
3. Point the CinemachineCamera's Tracking Target at the **Target Group** instead of the Player.
4. In Position Composer, enable **Group Framing** so the camera zooms out to keep both targets in view.

**Walls hiding the player:** add the **Cinemachine Deoccluder** extension, or on a fixed-angle camera just keep tall walls on the camera side low.

---

## 4. NavMesh (needed for enemies)

1. Select your level root and add **NavMeshSurface** (AI Navigation package, already installed).
2. Collect Objects: All. Use Geometry: Physics Colliders. Include Layers: Environment.
3. Agent Radius about 0.4, Step Height 0.3.
4. Click **Bake**. The blue overlay shows where enemies can walk. Rebake whenever you change the level.
5. Gates from `EncounterZone`: add a `NavMeshObstacle` with **Carve** enabled so enemies path around them when closed.

---

## 5. Enemies

1. Add the enemy model, then set **Layer = Enemy** (apply to children).
2. Add components:
   - `CapsuleCollider` (non-trigger) sized to the body
   - `Rigidbody`: **Is Kinematic ON**, Use Gravity OFF. Moving colliders without a rigidbody are treated as static and are expensive to move.
   - `NavMeshAgent`: Speed 3.5, Angular Speed 720, Acceleration 20, Radius 0.4, Stopping Distance 0
   - `Health`
   - `EnemyAI`: **Player Mask = Player**. Optionally set Sight Blockers = Environment.
3. Configure the `Attacks` list. Examples:

| Enemy | Attack | Shape | Origin | Ranges | Windup | Notes |
|---|---|---|---|---|---|---|
| Grunt | Swipe | Circle r=1.5 | Self, offset 1 | 0–2 | 0.7 | trackFraction 0.6 |
| Lancer | Thrust | Rectangle 1.5×6 | Self | 0–5 | 1.0 | locks direction halfway |
| Caster | Meteor | Circle r=2.5 | **Target** | 3–12 | 1.4 | drops where the player stood |
| Boss | Ground slam | Circle r=6 | Self, offset 0 | 0–6 | 1.6 | pairs with a dodge-check |

4. Save each enemy as a **prefab**.

**Bosses** use the same script with more HP, `Max Poise` 200+, `Knockback Resistance` 1, **Ignores Attack Slots** ticked, and four or more attacks with different ranges and weights. For phases, listen to `Health.onDamaged` and swap the attacks array when HP drops below 50%.

**How the AI behaves:**
- **Idle:** waits until the player is in Aggro Range (and visible, if Sight Blockers is set).
- **Chase:** paths to the player and picks a random usable attack (weighted, off cooldown, in range).
- **Windup:** the telegraph appears. The enemy tracks the player for `trackFraction` of the windup, then locks so the player can dodge.
- **Strike:** damages anything on the Player layer inside the area.
- **Recover:** the punish window.
- **Staggered:** happens when poise breaks. The attack is cancelled.
- Only `Max Simultaneous Attackers` (default 2) enemies wind up at once, so crowds stay fair.

---

## 6. Encounter rooms

1. Create an empty object with a **BoxCollider (Is Trigger)** covering the room, and add `EncounterZone`.
2. Drag the room's enemies into **Enemies**, and untick **Start Active** on each one. Or use Spawn Prefabs with Spawn Points.
3. Gates are wall objects, disabled by default. They turn on when the fight starts and off when it's cleared.
4. Use `onCleared` to open doors, spawn a chest, or start the next room.

---

## 7. Animations (Kevin Iglesias pack)

The code sets these Animator parameters. Any that are missing are skipped silently, so add them as you go.

| Parameter | Type | Set by |
|---|---|---|
| `Speed` | Float 0–1 | Player and enemies (blend Idle → Run) |
| `Attack` | Trigger | Each combo hit |
| `ComboIndex` | Int 0–4 | Pick which swing to play |
| `ForceStrike` | Trigger | Force Strike release |
| `Charging` | Bool | Holding attack |
| `Skill1`–`Skill4` | Trigger | Skills |
| `Dodge` | Trigger | Roll |
| `Hit`, `Stagger`, `Die` | Trigger | Damage reactions |

Turn **Apply Root Motion OFF** on the Animator. The scripts move the character, and root motion would double the movement.

---

## 8. Tuning tips

- **Hit spheres:** select the Player to see the first combo hit sphere (orange) and auto-aim range (cyan) as gizmos. Select an enemy to see aggro range (yellow) and attack ranges (red).
- **Timing:** each `AttackData` has `hitDelay`, `activeTime` and `duration`. Match `hitDelay` to the frame where the swing connects in the animation.
- **Fairness:** enemy windup of 0.7 s or more, player i-frames of about 0.3 s, and mercy invulnerability of 0.5 s after taking a hit.
- **Hitstop:** 0.03–0.06 s feels punchy. Set it to 0 to turn it off.

## 9. Next steps (not built yet)
- **UI:** HP bars from `Health.Normalized`, and skill gauges from the `PlayerCombat.SPChanged` event.
- **Dragon form:** add a dragon gauge filled by hits, then on `PlayerInputReader.DragonPressed` swap the model, Animator and AttackData set for N seconds.
- **Projectiles:** a projectile that moves each frame and calls `CombatUtil.HitSphere`. Reuse the telegraph for the warning line.
- **Pause menu:** hook it to `PlayerInputReader.PausePressed`.
