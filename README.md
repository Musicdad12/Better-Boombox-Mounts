# Better Boombox Mounts

**Version 1.0.0** - initial release for Derail Valley Build 99.

Adds rigid top, rear and bottom mounting options to the stock music radio (boombox), so it stays facing the selected direction as the locomotive travels. The original Hanger remains available. The handheld communications radio is unaffected.

## Install

1. Close Derail Valley.
2. If upgrading from the Better Radio Mounts test releases, uninstall/disable the old mod first. The released mod has a new UMM ID, so do not run both.
3. Install the Better_Boombox_Mounts_1.0.0.zip release with Unity Mod Manager.
4. Start the game.

## Use

Install and secure an eligible stock mount. Pick up the boombox and aim at the mount; turn the mouse wheel to cycle available mounting positions and quarter-turn orientations. The green placement ghost shows the proposed position. Click the usual placement interaction to attach. Red indicates an obstruction or an unavailable mount; the status displays the blocking object when known. Pick the boombox up normally to relocate it.

| Mount | Top | Rear | Bottom |
|---|---|---|---|
| Mount Strip Medium | Yes | Yes | Yes |
| Mount Strip Long | Yes | Yes | Yes |
| Mount Strip Long - Small Base | Yes | Yes | Yes |
| Mount Plate Medium | No | Yes | Yes |
| Mount Plate Large | No | Yes | No |
| Mount Slanted Medium | No | Yes | No |
| Mount Upright Large | No | Yes | No |

Each supported side offers 0, 90, 180 and 270-degree orientations when unobstructed. Rear contact can adjust in-plane on the relevant brackets/plates. The native gadget collision meshes are active during placement; radio body, handle and visible control/antenna geometry are checked, including loose items.

The selected position and offset are stored in the game save. Save data from the test mod uses the same internal key and remains readable. Detach the radio before removing its mount or uninstalling the mod. The regular Hanger still works.

Desktop mouse-wheel placement is supported. VR default snap/preview is present, but controller orientation cycling is not implemented or tested.

## Build from source

The source references the local installed Derail Valley managed assemblies and Unity Mod Manager. With Unity 2019.4.40f1 installed, run:

    powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -GamePath "C:\Program Files (x86)\Steam\steamapps\common\Derail Valley" -OutputDir ".\build"

Copy Info.json into build/ next to the resulting BetterBoomboxMounts.dll. No original game binaries or assets are distributed. bracket-test.py is an optional offline structural geometry test using the local game resource file.

## Release notes

- Initial 1.0.0 release of the renamed Better Boombox Mounts.
- Carries forward the 0.3.1 mounting, collision, save/load and native-style placement implementation.
- Compiled against the installed Build 99 managed assemblies. Full regression testing in game is recommended, especially collision edge cases and save/reload.
