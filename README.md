# CupheadBot

Algorithmic bot for Cuphead (BepInEx 5 plugin). Reads 2D colliders and internal player/boss state out of Unity and simulates ahead to pick inputs (P1 only).

Right now it clears roughly 65-70% of all bosses across the base game, King Dice, DLC, and King's Leap, and I'm pushing that higher almost daily as I fix edge cases and add boss-specific logic.

## Install & Build

Requires [BepInEx 5](https://github.com/bepinex/bepinex/releases) (x64) in your Cuphead folder. Run the game once first so `BepInEx\plugins` gets created.

- Prebuilt release: drop `CupheadBot.dll` into `<Cuphead>\BepInEx\plugins`.
- From source (needs .NET SDK; targets `net35` against the game's own DLLs, no NuGet restore):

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

## How it works

Unity doesn't guarantee script execution order in `FixedUpdate`, so if the bot runs after Cuphead's motor scripts, inputs arrive a tick late. `Plugin.cs` avoids this by hooking `FixedUpdate` prefixes on the player motor and weapon managers (deduplicated per `Time.fixedTime`) so decisions always happen before the game reads Rewired input.

Every physics tick the scanner (`WorldScanner`) grabs colliders around the camera via `Physics2D.OverlapBoxNonAlloc` without allocating, while `PlayerScanner` pulls motor, charm, and weapon state through reflection. For standard projectiles (`BasicProjectile`, `BouncingProjectile`, `BasicSineProjectile`, etc.) and a few custom boss attacks it reads exact velocity/gravity fields directly; for boss bodies it smooths velocity and filters out 24fps animation jitter so the predictor doesn't hallucinate acceleration spikes.

From there it bakes hazard trajectories across the lookahead window and runs a 4-step beam search:
- Ground (`GroundPlanner`): 48 ticks total (`6+10+14+18`), 13 maneuvers. Handles coyote time, jump hold, platform carry/drop-through, Ms. Chalice double jump & dash-parry, Smoke Dash checks, and air-release parry timing.
- Plane (`PlanePlanner`): 40 ticks total (`5+8+12+15`), 18 maneuvers (8-way + hold, shrunk or normal), modeling Cuphead's plane lerp easing, shrink/parry cooldowns, and shrink invuln.

Collision checks (`CollisionMath`) handle boxes, circles, rotated boxes (2D SAT), and orbiting hazards like spinning bullets or rotating lasers. Both brains keep root-action diversity in the beam early on so multi-step plays like walking into a jump don't get pruned on step 0.

Generic dodging still breaks on scripted phases or unspawned telegraphs, so `Hints/` has 41 per-boss modules (base game, King Dice, DLC, and chess fights). They inject synthetic hitboxes before real colliders turn on (ice pillars, airplane lasers, coaster cars, etc.), flag disappearing platforms, and pass safe zones or target positions to the scorer.

On death (or `F3`), `FlightRecorder` dumps the last 75 ticks before each hit and 15 after to `CupheadBot_BlackBox.txt`, including active hints, nearby hazards, and the top 5 scored branches. `F2` shows the same data live in-game.

## Project Structure

```text
Plugin.cs              BepInEx entry point, hotkeys, FixedUpdate hooks
Core/
  BotInput.cs          Rewired P1 input overrides
  WorldState.cs        Frame snapshot & entity structs
  Scanning/            Collider, projectile, and player state scanners
  Recording/           120-tick ring buffer & BlackBox dumper
Brains/
  Ground/              Ground planner, scorer, combat, and Sim/ physics cache
  Plane/               Plane planner, scorer, simulator, and combat
Hints/                 41 per-boss modules (Isle1..3, DicePalace, DLC, Chess)
Math/CollisionMath.cs  AABB, circle, and OBB SAT distance checks
UI/DebugOverlay.cs     Hitboxes, trajectories, and HUD
```