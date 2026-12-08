# Validation receipt — v0.1.0

## Executed

- Compiled the delivered script body with .NET SDK 8.0.428 against an older real SFD API reference.
- Ran 23 behavior tests against generated abstract API doubles: all passed.
- Tested FFA and team outcomes, chain deaths, double KO, exact-once scoring, joining and leaving,
  gibbed original bodies, disconnects, arena escape, rematches, host-only commands, bot-test resume,
  shutdown, main-map cleanup isolation, repeated joins, external game over, a 16-user match,
  unsupported maps and mid-round activation.
- Distribution build checks member-only format, current event-entry-point spelling,
  required lifecycle methods, archive integrity and exclusion of game binaries/build caches.

## Exact scope of the API check

Reference: `SFD.GameScriptInterface, Version=1.0.0.0, PublicKeyToken=038228f5b8ae548c`.
It targets .NET Framework 4.5 and predates the modern individual camera API.
SHA-256: `105c7a398af4b9326f7022dca8bad97b9562f340373bd639cf1fd3c65ed7e9af`.
The reference was obtained from an older public SFDScripts commit for local checking only;
it is not included in this project or distribution.

Only three event registration expressions are adapted in the **test wrapper** for this legacy DLL:
`Game.Events.Start…Callback` → `Events.…Callback.Start`.
The distributable retains the modern event syntax.
Therefore this is **not a compile check against the user's SFD 1.6 DLL**.
The current DLL check is provided by `tools/TestAgainstGame.ps1`.

The test harness initializes the arena logic independently of the camera-mode preflight,
because the old reference does not define `Individual`.
No test injects an invented Individual value into the delivered script.
The delivered script looks up the actual enum member and refuses activation if absent.

## Still unverified

- Compilation, script whitelist acceptance and initialization in the user's actual game build.
- Resizing and collision behavior of `InvisibleBlockSmall` in Box2D.
- Trainer combat using a forced target excluded from ordinary AI target searches.
- Camera bounds, local spectating after corpse removal and online nickname visibility.
- Global death-feed/sound behavior or interactions with other scripts and map triggers.

Do the bot smoke test and then the two-client visibility test from README.ru.md before hosting
with other players. Passing code tests does not establish zero impact on a real network match.
