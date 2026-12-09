# Hollywood Animal Widescreen Fix

A non-destructive **BepInEx 5** plugin that adds clean, playable **21:9 / ultrawide** support (e.g., `3440×1440`, `2560×1080`, `3840×1600`, `5120×1440`) to *Hollywood Animal* without modifying any original game files.

---

## Features

- **Unlocks Ultrawide Resolutions in Settings:** Bypasses the game's 16:9 aspect clamp (`ScreenSettings.GetCorrectScreenResolution`) and adds native + ultrawide resolutions cleanly at the top of the in-game Settings dropdown (sorted highest-first so they never overflow the non-scrolling list).
- **Fixes Studio Map Camera & RenderTexture Alignment:** Syncs cached camera aspect ratios (`MapCamera`, `PlacedBuildingCamera`, `OutlineCamera`, `LightCamera`, UI/blur cameras) and resizes `LightTexture` / `Zoom` RenderTextures so buildings, selection outlines, placement previews, floating pins, and night lighting align pixel-for-pixel across the full screen.
- **Fixes Camera Bounds Oscillation & Bird View Map Borders:** Prevents horizontal jitter in `Map.GetCameraOutOfBoundsOffset` if a wider frustum exceeds map bounds, and extends `MapBG` with seamless mirrored terrain flanks (plus clean camera clearing) so zooming all the way out into Bird View shows continuous terrain without out-of-bounds edge artifacts.
- **Fixes Pre-Rendered Movie Posters:** Pre-syncs `CameraForPreRender`'s RenderTexture, aspect ratio, and `ImagePreRenderCanvas` layout before `ImagePreRenderer.TakeShot` captures `GetWorldCorners`, preventing dynamically generated movie posters (such as Bird View's *Most Profitable Film*) from cropping on ultrawide.
- **Fixes 16:9-Locked UI & Fullscreen Art:**
  - Centers the Pause / Escape menu (`PauseMenuView`).
  - Expands the Upgrade / Perks screen (`PerksView`) to full ultrawide width (removes vertical vignette seams and anchors edge UI cleanly).
  - Anchors the Loading screen film strip (`MainMenuView`) to the bottom-right corner and Dominion `SideFading` backdrops to the right edge.
  - Fits `StageResultsView` stage frames/theater seats edge-to-edge without overlapping the menu card, and applies aspect-preserving cover scaling to painted 16:9 backdrops (`NegotiationView`, Movie Editors, Pollux Ceremony, popups).
  - Fixes Bird View / domain building leashes (`BuildingsLeash`), perk-tree slide distance (`PerksTreeView`), middle-mouse scroll drag scaling (`CustomScrollRect`), and height-based outline blur scaling.
- **Reversible & Modular:** Every fix can be toggled individually in the BepInEx config file, and switching back to 16:9 restores original layouts/render targets cleanly. Includes an optional **F9** runtime diagnostics dumper.

---

## Compatibility

- Built and tested on ***Hollywood Animal* Early Access `0.8.73EA` – `0.8.74EA`** (Unity `2022.3.62f2`, Windows x64 Mono).
- Major game updates may change internal classes or UI layouts and affect individual patches. Each patch group is loaded in isolation via Harmony, so if a future update breaks one patch, it is skipped with a log warning rather than breaking the rest of the fix.

---

## Easy Installation

### 1. Install BepInEx 5 (x64 Mono)
1. Download the latest **Windows x64** release of BepInEx 5:
   - [BepInEx 5 Releases (GitHub)](https://github.com/BepInEx/BepInEx/releases/latest) — grab `BepInEx_win_x64_5.4.x.x.zip`
2. Extract the zip contents directly into your *Hollywood Animal* install folder (next to `Hollywood Animal.exe`), e.g.:
   ```text
   <SteamLibrary>\steamapps\common\Hollywood Animal\
   ```
3. Launch the game once to the main menu, then close it so BepInEx creates the `BepInEx\plugins\` and `BepInEx\config\` folders.

### 2. Install the Widescreen Fix Plugin
1. Download `HollywoodAnimalWidescreenFix.dll` from this repository's [**Releases**](../../releases/latest) page.
2. Copy `HollywoodAnimalWidescreenFix.dll` into:
   ```text
   <SteamLibrary>\steamapps\common\Hollywood Animal\BepInEx\plugins\
   ```
3. Launch *Hollywood Animal*, open **Settings → Resolution**, and select your ultrawide resolution (e.g., **`3440x1440`** or **`2560x1080`**). Your selection persists automatically across restarts.

### Uninstall
Delete `BepInEx\plugins\HollywoodAnimalWidescreenFix.dll` (or remove `winhttp.dll` from the game root to disable BepInEx completely). Original game files are never modified.

---

## Configuration

On first launch, the mod generates:
```text
BepInEx\config\com.widescreenfix.hollywoodanimal.cfg
```

| Section | Option | Default | Description |
| --- | --- | --- | --- |
| `1. Resolution` | `UnlockResolutions` | `true` | Bypass 16:9 clamp and show ultrawide modes in Settings |
| `1. Resolution` | `ShowAllMonitorResolutions` | `false` | Include every OS mode (off by default since dropdown has no scrollbar) |
| `1. Resolution` | `CustomResolutions` | `""` | Optional comma-separated extra modes (e.g. `2560x1080,3440x1440`) |
| `2. Camera` | `FixCameraAspectSync` | `true` | Sync aspect ratios of map/UI/RenderTexture cameras & night lights |
| `2. Camera` | `FixCameraBoundsOscillation` | `true` | Prevent horizontal jitter if frustum exceeds map bounds |
| `2. Camera` | `FixBirdViewMapBorders` | `true` | Extend `MapBG` with seamless mirrored flanks in Bird View (max zoom-out) |
| `3. UI` | `FixUiLayouts` | `true` | Fix Pause menu, Perks screen, Loading film strip, and Dominion side fade |
| `3. UI` | `FixFullscreenBackgrounds` | `true` | Fit Stage Results frames/seats and painted room backdrops to ultrawide |
| `3. UI` | `FixBuildingsLeash` | `true` | Fix Bird View / domain leash alignment |
| `3. UI` | `FixPerksTreeSlide` | `true` | Scale perk-tree slide transitions to full canvas width |
| `3. UI` | `FixCustomScrollRect` | `true` | Fix middle-mouse drag X scaling on ultrawide |
| `4. Rendering` | `FixOutlineBlurScaling` | `true` | Keep outline blur thickness height-based |
| `4. Rendering` | `FixPosterPreRenderer` | `true` | Pre-sync `CameraForPreRender` before capturing movie posters |
| `5. Diagnostics` | `EnableDiagnostics` | `true` | Enable `F9` snapshot dump to `BepInEx\HollywoodAnimalWidescreen_Dump.txt` |
| `5. Diagnostics` | `DumpHotkey` | `F9` | Hotkey to capture live screen/camera/canvas/UI state |
| `5. Diagnostics` | `VerboseLogging` | `false` | Log detailed patch activity to `BepInEx\LogOutput.log` |

*(Most feature toggles require a game restart to fully revert already-modified UI/cameras.)*

---

## Building from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download) (or newer) and a local *Hollywood Animal* installation with BepInEx 5 extracted.

```powershell
dotnet build src\HollywoodAnimalWidescreenFix.csproj -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Hollywood Animal"
```

The compiled plugin is written to `dist\HollywoodAnimalWidescreenFix.dll`. Copy it into `<GameDir>\BepInEx\plugins\`.

---

## Disclaimer

This is an unofficial community mod and is not affiliated with, sponsored, or endorsed by Weappy Studio. Use at your own risk, and back up your save files before modding.
