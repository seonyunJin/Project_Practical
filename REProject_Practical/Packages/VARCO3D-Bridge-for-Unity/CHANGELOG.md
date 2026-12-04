# Changelog

All notable changes to this plugin will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.2.1] — 2026-11-19

### Added
- Support for Unity 6.4 and later.
- Built-in render pipeline projects: materials use the Standard shader.

### Changed
- USDZ assets are now imported by the plugin itself. Each asset becomes a regular prefab with its own mesh, material, textures and animation files, all of which you can edit directly. Previously the asset stayed a read-only USDZ model with a Prefab Variant on top.
- Unity's USD Importer package is no longer required or used. You can remove it from your project; on Unity 6.5 and later you must.
- Materials always use the Lit shader of the active render pipeline (Standard, URP/Lit or HDRP/Lit) with the original textures.
- Animation clips now start at 0 seconds. Previously each clip started with a short hold of the first pose.
- The VARCO3D window now lists your imported assets with the rig type and any import warnings. Click an asset to select it, double-click to open it, drag it into the Scene view or Hierarchy to place it, and use the buttons on the row to rebuild its prefab, show it in the file browser or delete it.

### Removed
- Import of the legacy ZIP+FBX asset format. The VARCO3D web service sends USDZ; other formats are now rejected with an error.
- The **Create Prefab**, **Extract Materials**, **Convert to Lit** and **Extract Textures** options. Every import now creates a prefab with its own material and textures.
- The **Rebuild Prefab** section of the VARCO3D window. Use the **Rebuild Prefab** button in the imported asset list.
- The Project window right-click item **VARCO3D > Create Prefab Variant**. Use the **Rebuild Prefab** button in the VARCO3D window instead.

## [1.2.0] — 2026-11-13

### Added
- **VARCO3D window** (**Window > VARCO3D**), a dockable window that shows the connection status and holds all bridge controls and import options. Open VARCO3D and Open User Guide are in the window's **⋮** menu.
- **Prefab creation on import** (on by default). Each imported USDZ gets an editable Prefab Variant (`{name}.prefab`) next to it, which keeps its animation setup when you drag it from the Project window into a scene again.
- **Prefab Options**:
  - **Extract Materials** — copy the USDZ material to an editable `.mat`.
  - **Extract Textures** — extract the original texture files from the USDZ and use them in the material copy.
  - **Convert to Lit** — in URP and HDRP projects, use URP/Lit or HDRP/Lit (matching the active render pipeline) instead of the USD Importer's shader. Base color, normal, metallic and roughness are converted. Requires Extract Materials.
  - **Create Humanoid Avatar** (on by default) — humanoid rigs get a Humanoid Avatar and Humanoid animation clips, so they work with Unity's animation retargeting. Other rigs stay Generic automatically.
- **On Import** options: **Place in scene** and **Create Prefab** can each be turned off.
- **Rebuild Prefab** — re-create the prefab of an asset you already imported with the current Prefab Options, without downloading it again. Available in the window and from the Project window's right-click menu (**VARCO3D > Create Prefab Variant**, works on multiple selected assets). Existing scene instances and references are updated in place. An optional **Clean up unused files** moves files the new prefab no longer uses to the trash.
- Korean UI. The window follows the system language by default; change it in **⋮ > Language**.

### Changed
- Import options are saved per project (in `ProjectSettings/`), so everyone on a team who shares the project gets the same results.
- The scene now receives an instance of the Prefab Variant instead of the raw USDZ model.
- Import folders use a short name (the first 8 characters for UUID-style asset names). The USDZ file inside keeps its full name.
- With **Create Prefab** turned off, the asset is placed as the raw USDZ model with no Animator, so animations do not play.
- Assets whose rig bones all sit at a single point (a problem in the asset data) are imported as Generic, and the Console shows a warning that names the cause.
- **Open User Guide** opens the new VARCO3D user guide page, which is shown in English or Korean to match your language on the VARCO3D website.

### Fixed
- Assets with normal maps no longer show triangle-shaped blotches (for example on faces) and look as smooth as in other tools. New imports are fixed automatically; for assets imported earlier, use **Rebuild Prefab**.
- On Windows, connecting VARCO3D in a second Unity Editor while another one is already connected no longer appears to succeed while assets go only to one of them. The second Editor now shows that the port is in use.
- The bridge now accepts requests only from this computer. Previously, other computers on the same network could also send assets to Unity.
- The bridge port is now always released when you disconnect, enter Play mode, or scripts recompile. If the port is still held by an earlier session, the window says so and asks you to restart that Unity Editor.

### Removed
- The `VARCO3D` menu in the main menu bar. Use **Window > VARCO3D** instead.

## [1.1.0] — 2026-05-26

### Added
- USDZ asset import. USDZ assets carry their own materials, which are applied automatically and adapt to the active render pipeline (Built-in / URP / HDRP).
- `VARCO3D` top-level menu with **Connect VARCO3D** (toggle, shows running status via a checkmark), **Open VARCO3D**, and **Open User Guide**.
- In-package README displayed in Unity's Package Manager details panel.

### Changed
- The bridge accepts both USDZ and the legacy ZIP+FBX bundle, dispatched by the incoming URL.
- Minimum Unity version raised to Unity 6 LTS (required by Unity's USD Importer dependency).
- Imports now work as long as Unity is open and the bridge is connected — no need to keep any plugin window open.
- More reliable server shutdown when Unity exits or recompiles scripts.
- Reduced Console log noise during normal asset imports. Warnings and errors remain unchanged.

### Fixed
- Entering Play mode no longer leaves the bridge disconnected. The user's Connect state is remembered for the current Unity session and the server reconnects automatically after Unity's domain reload (Play mode enter/exit, script recompile). Explicit Disconnect still sticks until the user reconnects.

### Removed
- Bridge panel window. All controls have moved to the `VARCO3D` menu.

## [1.0.0] — 2026-04-24

First public release.

- ZIP+FBX asset import with PBR materials reconstructed from accompanying metadata.
- Bridge server on local port 5326.
- Render pipeline auto-detection (Built-in / URP / HDRP) with matching shader selection.
- Editor panel with Connect / Disconnect controls.
