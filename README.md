# CupheadBot

Algorithmic bot for Cuphead (BepInEx 5 plugin). Reads 2D colliders and player/boss state out of Unity and simulates ahead to pick inputs.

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

## Notes

Every `FixedUpdate` it grabs active 2D colliders around the camera, reads player motor fields via reflection, and runs a lookahead beam search (48 ticks on ground levels, 36 on plane levels) before overriding Rewired input with Harmony (P1 only).

Generic dodging wasn't enough for scripted fights, so `Hints/` has per-boss overrides for stuff like Chess Queen's cannon timing, Chess Pawns (top-only parry), Doggone Dogfight's moving plane and lasers, etc. On death it auto-dumps the ~75 ticks before each hit along with the top scored branches to `CupheadBot_BlackBox.txt` (`F3` dumps it manually).