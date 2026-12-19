DOMAIN EXPANSION 1.1.0

Activation:
1. Hold RIGHT CONTROLLER B + GRIP.
2. A small glowing orb appears at the right index fingertip.
3. Keep holding for the configured charge time.
4. Release both controls after the charge time to activate Infinite Void.
5. Releasing early cancels the charge.

Config:
After first launch, edit:
Gorilla Tag\BepInEx\config\batcat.domainexpansion.cfg

Activation / ChargeSeconds = 2.0
- Supports decimals, such as 1.25 or 2.5.
- The domain only activates if you release after reaching this time.

Effect / DomainDurationSeconds = 8.0
- Controls how long the domain remains active.

Activation / FingertipForwardOffset = 0.025
- Fine adjustment for the orb's position relative to the detected index fingertip.

Visuals:
- Dark violet/black cosmic void, pale glowing core, starfield, orbit rings and light streaks.
- Local-only cosmetic. It does not affect other players, movement, collisions, damage, or gameplay.

Install:
Run BuildAndInstall.bat. Requires BepInEx 5 and the .NET SDK.
If your game is not installed in the default Steam folder, edit GAME in the BAT file.


BUILDER TROUBLESHOOTING (v1.1.1)
- Double-click BuildAndInstall.bat. It opens a persistent Command Prompt window.
- Build output and errors are saved in BuildLog.txt beside the BAT file.
- If dotnet is missing, install the .NET SDK (not only the runtime).
- If the game path differs, edit the GAME variable near the top of BuildAndInstall.bat.


v1.1.2 build fix: Added an explicit reference to UnityEngine.dll. This addresses CS0012 where MonoBehaviour is forwarded through the UnityEngine assembly. If your game install does not contain Gorilla Tag_Data\Managed\UnityEngine.dll, send the BuildLog.txt and a directory listing of that Managed folder.


v1.1.3 fix (nothing appearing in game):
- Visuals used Shader.Find on shaders Gorilla Tag may not ship, which returns null and broke the orb/domain. Now tries several shaders, borrows one the game has loaded, and never crashes if none is found.
- Domain sphere is now visible from the inside and is centered on your head (Camera.main).
- Added fallback search for the right hand transform.
- Retargeted the build to net472 (what Unity Mono / BepInEx 5 Gorilla Tag mods use) instead of netstandard2.1.
- Added logging. After launching, open Gorilla Tag\BepInEx\LogOutput.log and look for "Domain Expansion loaded",
  "Right controller found", "B + Grip detected", "Using shader", "Domain activated".
  If a line is missing, that is the step that is failing - send me the log.
- IMPORTANT: if you still see no "Domain Expansion loaded" line, the plugin is not loading at all (check BepInEx\plugins\DomainExpansion.dll exists and BepInEx is installed correctly).

v1.1.4: Input now also reads Gorilla Tag's own controller values (works around Pico/SteamVR mapping) and logs every button change
(lines starting "Input ..." in LogOutput.log). New config: Activation / Button = B, A, Trigger or StickClick.

v1.1.5:
- Orb now attaches to the real right index fingertip bone on your avatar (found automatically; the log says "Index fingertip bone: ...").
  If no bone is found, it uses Activation / FallbackOffsetX/Y/Z (hand-local meters) - tune those.
  FingertipForwardOffset now pushes the orb along the finger direction.
- New Infinite Void look: white flash that falls to black space, starfield, two spiral galaxies, rings, and streams of cyan/blue/violet/pink light rushing past.
