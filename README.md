# CupheadBot

Algorithmic bot for Cuphead (BepInEx 5 plugin). Reads 2D colliders and internal player/boss state out of Unity and simulates ahead to pick inputs (P1 only).

![CupheadBot Showcase](Showcase/demo.webp)

Right now it clears roughly 65-70% of all bosses across the base game, King Dice, DLC, and King's Leap, and I'm pushing that higher almost daily as I fix edge cases and add boss-specific logic.

## Install & Build

Requires [BepInEx 5](https://github.com/bepinex/bepInex/releases) (x64) in your Cuphead folder. Run the game once first so `BepInEx\plugins` gets created.

- Prebuilt release: drop `CupheadBot.dll` into `<Cuphead>\BepInEx\plugins`.
- From source (needs .NET SDK; targets `net35` with C# 7.3 directly against the game's own DLLs, no NuGet restore):

```powershell
dotnet build -c Release
```

It checks default Steam/GOG paths automatically and copies `CupheadBot.dll` to `BepInEx\plugins`. If your game is somewhere else, pass `-p:CupheadDir="D:\Games\Cuphead"` or create `CupheadBot.csproj.user` next to the `.csproj`:

```xml
<Project>
  <PropertyGroup>
    <CupheadDir>D:\Games\Cuphead</CupheadDir>
  </PropertyGroup>
</Project>
```

## Keys

- `F1` - bot on/off
- `F2` - debug overlay (colliders, predicted paths, hint zones)
- `F3` - dump blackbox log to `BepInEx\CupheadBot_BlackBox.txt`
- `F4` - hide/show HUD text (keeps world overlay on)
- `F5` - start/stop automated Gauntlet boss suite (`BepInEx\CupheadBot_Suite.txt`)
- `F6` - skip current boss in Gauntlet

## How it works

Unity doesn't guarantee script execution order in `FixedUpdate`, so if the bot runs after Cuphead's motor scripts, inputs arrive a tick late. `Plugin.cs` avoids this by hooking `FixedUpdate` prefixes across the player motor, collider, weapon, parry, stats, and plane animation managers (deduplicated per `Time.fixedTime`) so decisions always happen before the game reads Rewired input. When Unity runs multiple physics substeps in a single render frame (e.g., at accelerated `TimeScale` or during frame drops), `Plugin.cs` skips a full rescan/replan and steps through the cached sequence via `StepCached`.

Every full tick, `WorldScanner` grabs colliders around the camera via `Physics2D.OverlapBoxNonAlloc` without allocating, while `PlayerScanner` pulls motor, charm, and weapon state through reflection. `WorldScanner.Projectiles` and `WorldScanner.BossKinematics` extract exact velocity, gravity, sine-wave, bouncing, homing, and orbiting kinematics for standard projectiles and 30+ boss-specific attacks; for boss bodies it smooths velocity and filters out 24fps animation jitter so the predictor doesn't hallucinate acceleration spikes.

From there, `SimFrameCache` / `PlaneFrameCache` bake hazard trajectories, platforms, grounds, and parryables across the entire lookahead window once per frame, and the planner runs a 5-step beam search plus a 16-tick terminal escape rollout ranked lexicographically by `ScoreRank` (`Survival > Constraints > Utility`) with warm-start continuation:
- Ground (`GroundPlanner`): 47-tick beam (`2+5+9+13+18`) + 16-tick terminal rollout (3 escape policies; 63 ticks total), 15 maneuvers (including Ms. Chalice `DuckDashLeft/Right` and `BrakeOnLand` platform-braking branches). Handles coyote time, jump hold, platform carry/drop-through, Ms. Chalice double jump & dash-parry, Smoke Dash checks, and air-release parry timing.
- Plane (`PlanePlanner`): 40-tick beam (`2+4+7+11+16`) + 16-tick terminal rollout (4 escape policies; 56 ticks total), 18 maneuvers (8-way + hold, shrunk or normal), modeling Cuphead's plane lerp easing, shrink/parry cooldowns, shrink smoke invuln, and stone-mash (`Lock`).

Collision checks (`CollisionMath`) handle boxes, circles, rotated boxes (2D SAT), and orbiting hazards like spinning bullets or rotating lasers. Both brains preserve root-action and direction diversity in the beam so multi-step setups (e.g., walking into a jump) don't get pruned on step 0. `GroundCombat` and `PlaneCombat` handle lock-aim, Charge timing, distance-aware weapon switching, safe EX knockback simulation, and panic Supers.

Generic dodging still breaks on scripted phases or unspawned telegraphs, so `Hints/` has 41 per-boss modules (base game, King Dice, DLC, and chess fights). They inject synthetic hitboxes before real colliders turn on (ice pillars, airplane lasers, coaster cars, dragon blowtorch, etc.), flag disappearing platforms, and pass safe zones, avoid lanes, or target positions to the scorer.

On death (or `F3`), `FlightRecorder` dumps up to 8 recorded incidents (`Damage`, `ShieldBreak`, `PitKnockUp`, `Stoned`, `ControlsReversed`) from a 180-tick ring buffer (45 ticks before + 8 after, or 4 after lethal hits) to `BepInEx\CupheadBot_BlackBox.txt`, including raw collider audits, multi-horizon simulation accuracy (`SimErr10`), anomaly flags, active hints, and top scored branches. `F2` shows the same data live in-game, and `Testing/Gauntlet/` provides automated multi-boss regression runs at configurable `TimeScale` (default `3.0x`) with reports written to `BepInEx\CupheadBot_GauntletReport.txt`.

## Project Structure

```text
Plugin.cs                BepInEx entry point, hotkeys, FixedUpdate hooks & substep caching
Core/
  BotInput.cs            Rewired P1 input overrides
  ScoreRank.cs           Lexicographic (Survival > Constraints > Utility) ranking
  WorldState.cs          Frame snapshot & entity/telemetry structs
  Scanning/              Collider, projectile, boss-kinematics & player state scanners
  Recording/             180-tick ring buffer, damage/collider audit & BlackBox dumper
Brains/
  Ground/                Ground planner, scorer, combat, simulator & Sim/ frame cache
  Plane/                 Plane planner, scorer, simulator, frame cache & combat
Hints/                   41 per-boss modules (Isle1..3, DicePalace, DLC, Chess)
Math/CollisionMath.cs    AABB, circle, and OBB SAT distance checks
Testing/Gauntlet/        Automated boss suite runner, metrics & report writer
UI/DebugOverlay.cs       Hitboxes, trajectories, hint zones & HUD
```

<details>
<summary><b>More — Full Architecture, Complete File Map & Key Code Reference</b></summary>

### Execution Pipeline (Per Tick)

```text
Cuphead FixedUpdate Prefixes (8 player MonoBehaviours + Plugin fallback, deduped by Time.fixedTime)
 └─► Plugin.StepBotOnce(source)
      ├─ [Same Time.frameCount & BotInput.IsControlling()] (physics substep reuse)
      │    └─► PlayerScanner.ScanArenaAndPlayer ──► GroundBrain/PlaneBrain.StepCached(substep)
      └─ [New render frame]
           ├─► WorldScanner.Scan
           │    ├─► PlayerScanner.ScanArenaAndPlayer (arena, pit, HP, motor/weapon/charm reflection)
           │    ├─► Physics2D.OverlapBoxNonAlloc (zero-alloc collider scan + velocity/accel smoothing)
           │    ├─► ExtractExactProjectileKinematics (Basic, Sine, Bouncing, Homing, 30+ boss attacks)
           │    └─► BossHints.Update ─► InjectSyntheticHazards ─► PostProcessEntities
           ├─► GroundBrain.Decide / PlaneBrain.Decide
           │    ├─► SimFrameCache / PlaneFrameCache.PrepareFrame (bake TotalHorizon ticks once)
           │    ├─► GroundPlanner / PlanePlanner.Plan (5-step beam + 16-tick terminal rollout)
           │    └─► ApplyControls + GroundCombat / PlaneCombat (aim, switch, Charge, EX sim, Super)
           ├─► BotInput.StepFixedUpdate (latch _prevButtons / _currentButtons for Rewired hooks)
           ├─► FlightRecorder.Record (180-tick ring, SimAudit +1/+3/+6/+10, AnomalyFlags, Incidents)
           └─► GauntletRunner.OnFixedUpdate (metrics & HP/death tracking)
OnGUI ─► DebugOverlay.Draw (world hitboxes, alt/winner trajectories, hint zones, HUD)
```

---

### Complete Repository Map (85 files across 18 directories)

#### Root & Config
- `Plugin.cs` — BepInEx plugin entry (`com.cuphead.bot`), `[assembly: InternalsVisibleTo("CupheadBot.Tests")]`, hotkeys (`F1`–`F6`), Harmony `FixedUpdate` prefixes (`LevelPlayerMotor`, `LevelPlayerColliderManager`, `LevelPlayerWeaponManager`, `PlanePlayerMotor`, `PlanePlayerWeaponManager`, `PlanePlayerParryController`, `PlayerStatsManager`, `PlanePlayerAnimationController`), `StepBotOnce` deduplication, substep plan caching, and timing metrics (`LastScanMs`, `LastPlanMs`, `LastTotalMs`).
- `CupheadBot.csproj` / `CupheadBot.csproj.user` — `net35` / C# 7.3 SDK build referencing Cuphead's `Managed/*.dll` and BepInEx `0Harmony.dll` directly (excludes `CupheadBot.Tests/**` and `tools/**`), with auto-copy post-build target to `BepInEx\plugins`.
- `.gitignore` / `README.md` — Git ignores (`bin/`, `obj/`, `*.user`) and documentation.

#### `Core/` — Input, State & Ranking
- `Core/BotInput.cs` — Harmony prefixes on Rewired `Player` (`GetButton`, `GetButtonDown`, `GetButtonUp`, `GetButtonTimePressed`, `GetAnyButtonDown`, `GetAxis`) for P1 when `BotInput.IsControlling()` is true.
- `Core/ScoreRank.cs` — Lexicographic `ScoreRank` struct (`Survival` → `Constraints` → `Utility`) so survival and hard constraints strictly dominate positioning and resource costs.
- `Core/WorldState.cs` — `TrackedEntity` (AABB/Circle/OBB, orbit, sine, bounce, homing, clamping/ground-stop/expand overrides, time windows, smooth root, platform lifetimes) and `WorldState` snapshot lists (`Grounds`, `Hazards`, `Targets`, `Parryables`, `Platforms`, `AllDebug`).

#### `Core/Scanning/` — World & Player Reflection Scanners
- `Core/Scanning/PlayerScanner.cs` — Extracts arena/camera bounds, `LevelPit` & `Level_Ground` state, boss HP/state via `properties.CurrentState.stateName`, and P1 motor/collider/weapon/parry/charm fields via cached `FieldInfo`/`PropertyInfo` with reflection warning tracking.
- `Core/Scanning/WorldScanner.cs` — `OverlapBoxNonAlloc` sweep, per-collider & smooth-root velocity/acceleration estimation with 24fps jitter suppression, rotating laser angular velocity (`RumRunnersLevelWorm`), `ParrySwitch` handling, `FloorIsDangerous` calculation, and `BossHints` lifecycle hooks.
- `Core/Scanning/WorldScanner.Hazards.cs` — `CollisionChild` / `DamageDealer` / `OnPlayerCollision` delegate inspection (`HasPlayerDamageDealer`), OBB geometry extraction, and root instance ID resolution.
- `Core/Scanning/WorldScanner.Projectiles.cs` — Exact kinematics extraction for `BasicSineProjectile`, `BasicProjectile`, `BouncingProjectile`, `HomingProjectile`, `ClownLevelDogBalloon`, `FlyingCowboyLevelSpinningBullet`/`Beans`, `OldManLevel*`, and `FlowerLevelPollenProjectile`.
- `Core/Scanning/WorldScanner.BossKinematics.cs` — Delegate dispatch table (`_bossKinematics`) for 30+ boss projectile types (`DragonLevel*`, `BeeLevel*`, `RobotLevel*`, `DevilLevel*`, `SaltbakerLevel*`, `FlyingMermaidLevel*`) with startup reflection validation.

#### `Core/Recording/` — Telemetry, Audits & BlackBox
- `Core/Recording/FlightRecorder.cs` — Data structures (`ScoreBreakdown`, `CandidateInfo`, `RootBranchInfo`, `AnomalyFlags`, `IncidentKind`, `DamageAuditInfo`, `ColliderAuditEntry`, `SimAuditEntry`), 180-tick ring buffer, and incident trigger state machine (45 pre + 8/4 post ticks, max 8 incidents/fight, auto-dump on death/win).
- `Core/Recording/FlightRecorder.Capture.cs` — Populates `FrameSlot`, computes `AnomalyFlags` (`Trapped`, `NoSafePath`, `SimPlayerErr`, `SimHazErr`, `ParryFail`, `FloorFlip`), and evaluates multi-horizon prediction errors against past snapshots (`+1`, `+3`, `+6`, `+10` ticks).
- `Core/Recording/FlightRecorder.Audit.cs` — Harmony patches on `PlayerDamageReceiver.TakeDamage` and `LevelPlayerController.OnPitKnockUp`, plus raw `Physics2D.OverlapBoxNonAlloc` audit classifying nearby colliders (including `IGNORED_BY_SCANNER`).
- `Core/Recording/FlightRecorder.Dump.cs` — Formats `CupheadBot_BlackBox.txt` with session header, reflection warnings, incident timelines, raw collider audits, `SimAudit`, top 5 candidates with `ScoreBreakdown`, and root prune reasons.

#### `Brains/Ground/` & `Brains/Ground/Sim/` — Ground Planning & Combat
- `Brains/Ground/GroundBrain.cs` — Top-level ground controller: platform context lookup, `GroundPlanner.Plan` / `StepCached`, panic Super Art trigger, parry-timing lead & directional resolution, camera rotation / reversed-controls axis transforms.
- `Brains/Ground/GroundManeuvers.cs` — `GroundManeuver` (15 actions), `SimState`, `SimResult`, horizon constants (`BeamHorizon = 47`, `TerminalRolloutTicks = 16`, `TotalHorizon = 63`, `HardHitTickThreshold = 26`), `IsBranchAllowed`, and `IsStepFeasible` pruning with diagnostic reasons.
- `Brains/Ground/GroundPlanner.cs` — 5-step diverse beam search (`StepBeamWidths = { 16, 22, 20, 20 }`, `MaxCandidates = 512`), `BrakeOnLand` branching on steps 3–4, warm-start continuation (`_prevActions`), 3-pass terminal selection (`MaxTerminalChecks = 18`), and trajectory replay for overlay.
- `Brains/Ground/GroundSimulator.cs` — Frame setup, initial `SimState` creation, `SimulateStep`, 3-policy terminal rollout (`PolicyHold`, `PolicyEscapeLeft`, `PolicyEscapeRight`) with edge-escape jumping & air-dash recovery, and `FinalizeResult`.
- `Brains/Ground/Sim/SimFrameCache.cs` — Pre-bakes `BakedPlatformFrame`, `BakedGround`, `BakedParry`, and `BakedHazard` arrays for all 63 ticks (`Orbit`, `Sine`, `BounceInArena`, `Homing`, `StopAtGroundY`, `ClampToArenaX`, `ExpandX`, capped `Uncertainty`) with far-hazard culling (`IsHazardRelevant`).
- `Brains/Ground/Sim/GroundPhysicsSim.cs` — Exact Cuphead & Ms. Chalice ground physics (`MoveSpeed = 490`, `DashSpeed = 1100`, `DashTime = 0.295`, jump hold `0.01..0.16s`, Chalice double jump & parry cooldown, Float charm, EX knockback & hitstun, platform carry & sweep landing).
- `Brains/Ground/Sim/GroundCollisionSim.cs` — Hurtbox sizing (`SafetyPad = 6f`, tick-0 collider lag handling), non-Chalice air-release & Chalice dash parry simulation (`ChessParryFromAboveOnly` support), parry switch distance tracking, and baked hazard distance evaluation.
- `Brains/Ground/GroundScorer.cs` — Builds `ScoringContext` (parry switch targets, ideal X, chess target logic, `FindNearestTarget`).
- `Brains/Ground/GroundScorer.Platform.cs` — `FindBestPlatformX` heuristic (climbable step-up selection under `PreferHighPlatforms`, dying/leaving/avoid-column penalties).
- `Brains/Ground/GroundScorer.Scoring.cs` — `ScoreIntermediate`, `ScorePreliminary`, `Score` (`ComputeSurvivalRank` `0..5`, `EvaluateTacticalConstraints`, `EvaluateCombatPositioning`, `ScoreObjectivesFinal`, context-aware resource penalties).
- `Brains/Ground/GroundCombat.cs` — Target-aligned aiming & lock-aim (avoiding drop-through over dangerous floors), Charge release at `64` ticks, smart primary/secondary switching, Super Art vs EX decision with 26-tick `IsExSafeSimulation`.

#### `Brains/Plane/` — Plane Planning & Combat
- `Brains/Plane/PlaneBrain.cs` — Plane controller: `PlanePlanner.Plan` / `StepCached`, panic Chalice Super, parry range checks, cooldown-aware shrink release, stone-mash (`Lock`), and reversed-controls handling.
- `Brains/Plane/PlaneManeuvers.cs` — 18 `PlaneManeuver` entries (8-way + Hold, Normal + Shrink), `PlaneSimState`, `PlaneSimResult`, `BeamHorizon = 40` (`2+4+7+11+16`) + `TerminalRolloutTicks = 16` (`TotalHorizon = 56`).
- `Brains/Plane/PlanePlanner.cs` — 5-step diverse beam search (`StepBeamWidths = { 18, 36, 36, 36 }`, `MaxCandidates = 768`), warm-start injection/bonus, 2-pass terminal selection (`MaxTerminalChecks = 18`), and replay.
- `Brains/Plane/PlaneFrameCache.cs` — Pre-bakes `BakedPlaneHazard` and `BakedPlaneParry` across 56 ticks (`IsHazardRelevant` with plane ceiling/ground bounds).
- `Brains/Plane/PlaneSimulator.cs` — Plane easing (`NormalSpeed = 520`, `ShrunkSpeed = 720`, `DiagonalScale = 0.75`, `EasingRate = 15`), shrink/parry cooldown state machines, `SafetyPad = 9f`, 4-policy terminal rollout (`Hold`, `UpLeft`, `UpRight`, `DownLeft`).
- `Brains/Plane/PlaneScorer.cs` — `ScoringContext` (bomb vs peashot geometry, `AvoidPlaneY` lane nudging), `ComputeSurvivalRank` (`0..4`), `EvaluateTacticalConstraints`, shrink discipline costs.
- `Brains/Plane/PlaneCombat.cs` — Automatic Peashot ↔ Bomb switching (`HasTargetInVerticalBand`), Super Bomb / Chalice Super / EX firing safety gates.

#### `Hints/` — Boss-Specific Knowledge (41 Modules)
- `Hints/TacticalHints.cs` — `TacticalHints` struct (up to 6 `AvoidColumn` zones, up to 4 `AvoidPlaneY` lanes, `SafeLeft/Right`, `PreferredX/Y`, `PreferHighPlatforms`, `PreferLowPlatforms`, `PreferDuck`, `ForceFloorDangerous`, `FloorTouchIsHazard`, `ClampHazardsToArena`, `PendingParrySwitch`, `JumpTargetPos`, `DeferParrySwitches`, `ChessParryFromAboveOnly`, `WallMarginOverride`/`WallPenaltyScale`) & `BossHintModule` base class.
- `Hints/BossHints.cs` — Registry mapping `Levels` → `BossHintModule`, throttled `CacheComponents` refresh, generic `BossState` reflection fallback, and static `FieldInfo` validation.
- `Hints/Isle1/` (`5`): `VeggiesHints.cs`, `SlimeHints.cs`, `FrogsHints.cs`, `FlowerHints.cs`, `FlyingBlimpHints.cs`.
- `Hints/Isle2/` (`5`): `BaronessHints.cs`, `ClownHints.cs` (coaster synthetic body hazards, bumper car dash bounds, swing platforms), `DragonHints.cs` (middle-head blowtorch synthetic timing/width expansion, fire marcher jump kinematics, tail/cloud handling), `FlyingBirdHints.cs`, `FlyingGenieHints.cs`.
- `Hints/Isle3_Hell/` (`8`): `BeeHints.cs`, `PirateHints.cs`, `MouseHints.cs`, `RobotHints.cs`, `FlyingMermaidHints.cs`, `SallyStagePlayHints.cs`, `TrainHints.cs` (handcar position vs skeleton/engine tail switches), `DevilHints.cs`.
- `Hints/DicePalace/` (`11`): `DicePalaceMainHints.cs`, `DicePalaceBoozeHints.cs`, `DicePalaceChipsHints.cs`, `DicePalaceCigarHints.cs`, `DicePalaceDominoHints.cs`, `DicePalaceEightBallHints.cs`, `DicePalaceFlyingHorseHints.cs`, `DicePalaceFlyingMemoryHints.cs` (card-pair memory matching), `DicePalacePachinkoHints.cs`, `DicePalaceRabbitHints.cs`, `DicePalaceRouletteHints.cs`.
- `Hints/DLC/` (`6`): `AirplaneHints.cs` (player plane bounds, cat muzzle synthetic hazard, horizontal/vertical laser warning states & parry pre-jump), `RumRunnersHints.cs` (entering grubs, armed mines, rotating Grammo laser warnings, snout lane), `OldManHints.cs` (spike floor synthetics, stomach bell platforms), `SnowCultHints.cs` (wizard whale drop, yeti ball dash, ice pillar telegraphs), `FlyingCowboyHints.cs`, `SaltbakerHints.cs`.
- `Hints/Chess/` (`6`): `ChessPawnHints.cs` (head-top parry constraint + falling/running pawn synthetic body), `ChessKnightHints.cs`, `ChessBishopHints.cs` (lit candle seeking), `ChessRookHints.cs`, `ChessQueenHints.cs` (barrel aim angle check before firing cannon), `ChessKingHints.cs` (`FloorTouchIsHazard` trial chain).

#### `Math/`, `UI/` & `Testing/Gauntlet/`
- `Math/CollisionMath.cs` — `DistanceBoxBox`, `DistanceBoxCircle`, `DistanceBoxOBB` (2D SAT), `DistanceToEntity`.
- `UI/DebugOverlay.cs` — Draws platforms, targets, hazards (dashed when `ActiveFromDelay > 0`), parryables, avoid columns/Y-lanes, safe bounds, preferred/jump targets, top 4 alt trajectories, winning trajectory, and HUD (`Action`, `Score`, `HP/Super/Boss`, `CPU ms`, `SimErr10`, top 5 branches).
- `Testing/Gauntlet/GauntletSuite.cs` — Loads/generates `BepInEx\CupheadBot_Suite.txt` (global settings + `Level | Mode | timeout=... | primary=... | secondary=... | super=... | charm=...`).
- `Testing/Gauntlet/GauntletSceneHelper.cs` — Reflection wrapper for `PlayerData.Loadouts` overrides and `SceneLoader.LoadLevel`.
- `Testing/Gauntlet/GauntletMetrics.cs` — Tracks `HitsTaken`, `BossHpLeftPct`, `SimErr10` avg/max, and `AnomalyFlags` counts per fight.
- `Testing/Gauntlet/GauntletReport.cs` — Writes summary table to `BepInEx\CupheadBot_GauntletReport.txt` and per-fight logs to `BepInEx\GauntletLogs\<timestamp>\`.
- `Testing/Gauntlet/GauntletRunner.cs` — State machine (`Idle` → `Loading` → `WaitingStart` → `Fighting` → `PostFightWait`), `Time.timeScale` acceleration (up to `8.0x`) with VSync disabled during runs.

---

### Key Code Excerpts

#### 1. Lexicographic Ranking (`Core/ScoreRank.cs` & `GroundScorer.Scoring.cs`)

Survival and hard tactical constraints can never be traded off for positioning or weapon-range utility:

```csharp
// Core/ScoreRank.cs
public bool IsBetterThan(in ScoreRank other)
{
    if (Survival != other.Survival) return Survival > other.Survival;
    if (Constraints != other.Constraints) return Constraints > other.Constraints;
    return Utility > other.Utility;
}
```

```csharp
// Ground survival tiers (5 = best, 0 = worst; Plane uses 0..4 without fatalFall)
if (anyHard) return 0;                // guaranteed/early hit (t < 26 or exact projectile)
if (fatalFall) return 1;              // falling over dangerous floor with no recovery
if (anySoft) return 2;                // far-future uncertain boss-box hit
if (smokeDashedThroughWide) return 3; // forced smoke-dash through wide hazard
if (terminalChecked)
{
    if (escapeWays <= 0) return 3;    // trapped at horizon end
    if (escapeWays == 1) return 4;    // narrow single escape policy
}
return 5;                             // clean with >= 2 escape routes
```

#### 2. 5-Step Beam Horizons & Terminal Rollout (`Brains/Ground/GroundManeuvers.cs`)

```csharp
public const int BeamHorizon = 47;
public const int TerminalRolloutTicks = 16;
public const int TotalHorizon = BeamHorizon + TerminalRolloutTicks; // 63 ticks
public const int HardHitTickThreshold = 26;
public const int NumSteps = 5;
public static readonly int[] StepStarts  = { 0, 2, 7, 16, 29 };
public static readonly int[] StepLengths = { 2, 5, 9, 13, 18 };
```

`PlaneManeuvers` uses `BeamHorizon = 40` (`StepStarts = { 0, 2, 6, 13, 24 }`, `StepLengths = { 2, 4, 7, 11, 16 }`) + `TerminalRolloutTicks = 16` (`TotalHorizon = 56`). Both planners inject the previous frame's winning prefix (`WarmStartBonus`) first in `SelectDiverseBeam` so plans stay consistent across ticks, and `Plugin.cs` replays future steps of the cached sequence during physics substeps (`StepCached`).

#### 3. Frame Baking & Kinematics (`Brains/Ground/Sim/SimFrameCache.cs`)

All hazards, platforms, grounds, and parryables are baked once per frame across `TotalHorizon` ticks into flat struct arrays before the beam search runs:

```csharp
// Capped positional uncertainty keeps far horizons from inflating boxes into walls
float uncertainty;
if (haz.IsUnknownSpawnProj)
    uncertainty = Mathf.Min(28f + 160f * nextT, 65f);
else if (haz.IsHoming)
    uncertainty = Mathf.Min(18f * nextT, 20f);
else if (haz.IsExactProjectile || haz.IsSynthetic)
    uncertainty = 0f;
else
    uncertainty = Mathf.Min(16f * nextT, 12f);
```

#### 4. Substep Reuse & Rewired Input Interception (`Plugin.cs` & `Core/BotInput.cs`)

```csharp
// Plugin.cs — deduplicated per physics tick; reuses cached plan on same-frame substeps
if (Mathf.Abs(Time.fixedTime - _instance._lastStepFixedTime) < 0.0001f) return;
_instance._lastStepFixedTime = Time.fixedTime;

bool canReuseFramePlan = BotInput.IsControlling() &&
                         Time.frameCount == _instance._lastPlanFrameCount;
```

`BotInput` intercepts `Rewired.Player` for Player 1 via Harmony prefixes (`GetButton`, `GetButtonDown`, `GetButtonUp`, `GetAxis`, etc.) using `_currentButtons` and `_prevButtons` stepped right after planning.

#### 5. Gauntlet Config Format (`BepInEx\CupheadBot_Suite.txt`)

```text
TimeScale=3.0
DefaultTimeout=180
StopOnFail=false
SaveFailBlackBox=true
SavePassBlackBox=false

# Level | Mode(Easy/Normal/Hard) | optional: timeout=... | primary=... | secondary=... | super=... | charm=...
Veggies | Normal
Dragon | Normal | primary=level_weapon_crackshot | charm=charm_smoke_dash
```

</details>