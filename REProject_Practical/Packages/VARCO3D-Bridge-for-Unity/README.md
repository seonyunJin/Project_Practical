# VARCO3D Bridge for Unity

Receive 3D assets generated on the VARCO3D web service directly into your Unity scene with one click.

When you click **Send to Unity** in the VARCO3D web service, this plugin's local bridge server downloads the asset (USDZ), turns it into a regular Unity prefab with a mesh, a material and textures you can edit, and places it into the active scene. Materials use the Lit shader of the active render pipeline.

## Requirements

- **Unity 6 (`6000.0`)** or later
- Built-in (Standard), URP (URP/Lit) or HDRP (HDRP/Lit)
- No other packages are required

## Installation

1. Download `VARCO3D-Bridge-for-Unity-v<semver>.zip` from the VARCO3D service.
2. Extract the archive to any folder.
3. In Unity: **Window > Package Manager** → `+` → **"Add package from disk..."** → select the `package.json` inside the extracted `VARCO3D-Bridge-for-Unity/` folder.
Unity loads the package from the extracted folder, so keep that folder in place. To update, install the new version the same way; it replaces the previous one.

**Updating from an earlier version**: earlier versions installed Unity's USD Importer package (`com.unity.importer.usd`) automatically. The plugin no longer uses it. Remove it in **Package Manager > In Project** — it does not compile on Unity 6.5 or later, and while it is installed there, scripts in the whole project fail to load.

## Usage

1. Open **Window > VARCO3D**. The window can be docked anywhere.
2. Click **Connect VARCO3D**. The status changes to **Connected (port 5326)**.
3. In the VARCO3D web service, click **Send to Unity** on any asset.

The asset is saved as a prefab under `Assets/VARCO3DImports/{name}/`, placed in the active scene, and added to the window's **Imported Assets** list; **Ctrl+Z** removes the placed object. The connection stays on when the window is closed, when you enter Play mode, and when scripts recompile. You need to connect again after restarting Unity. The bridge accepts requests only from this computer.

### Window sections

| Section | Contents |
|---|---|
| **Connection** | **Connect VARCO3D** / **Disconnect**. A warning appears when port 5326 is in use — see [Troubleshooting](#troubleshooting). |
| **Imported Assets** | Every asset in `Assets/VARCO3DImports/`, newest first, with the rig type (Humanoid / Generic / Static mesh), the import time, and a warning icon if the import reported problems (hover to read them). The list fills the window height and scrolls on its own. |
| **Options** | **Place in scene on import** (on) — instantiate each newly imported asset in the active scene. **Create Humanoid Avatar** (on) — humanoid rigs get a Humanoid Avatar and Humanoid animation clips; other rigs stay Generic. **Clean up unused files on prefab rebuild** (off) — when rebuilding, move files the new prefab no longer uses to the trash. Materials use the Lit shader of your render pipeline (Standard, URP/Lit or HDRP/Lit); a warning appears here if the pipeline is not supported. |

In the **Imported Assets** list (hover over the section title for a summary):

| Action | Result |
|---|---|
| Click | Selects the prefab and highlights it in the Project window. Shift-click and Ctrl-click (Cmd-click on macOS) select several. |
| Double-click or Enter | Opens the prefab. |
| Drag into the Scene view or Hierarchy | Places the prefab there. Dragging a selected asset drags all selected ones. |
| Buttons on the row | Shown when you point at a row or select it: **Rebuild Prefab**, **Show in Explorer** (**Reveal in Finder** on macOS) and **Delete**. Hover over a button to see its name. |
| Delete key | Deletes the selected assets. |

**Delete** moves the asset's whole folder to the trash, after you confirm. Objects already placed in scenes lose their prefab.

**Rebuild Prefab** re-creates the prefab from the asset's `.usdz` with the current options, without downloading it again — for example after changing **Create Humanoid Avatar**. The existing prefab and its files are overwritten in place, so scene instances update. Nothing is placed in the scene.

The **⋮** menu at the top right of the window contains **Open VARCO3D**, **Open User Guide**, and **Language** (Auto (System) / English / 한국어).

Import options are stored per project in `ProjectSettings/VARCO3DBridgeSettings.asset`. Commit this file to share the same settings with your team. The UI language is a per-user preference.

### Imported files

```
Assets/VARCO3DImports/{name}/
├── {asset-id}.usdz                  Original asset, kept for Rebuild Prefab (its .meta records the import details shown in the window)
├── {name}.prefab                    Prefab
├── {name}_Mesh.asset                Mesh
├── {name}_Mat.mat                   Material
├── {name}_BaseColor.png             Base color texture
├── {name}_Normal.png                Normal map
├── {name}_MetallicSmoothness.png    Metallic / smoothness map (HDRP: {name}_MaskMap.png)
├── {name}_Anim.anim                 Animation clip (Generic rigs)
├── {name}_Avatar.asset              Humanoid Avatar (humanoid rigs)
├── {name}_Humanoid.anim             Humanoid animation clip
└── {name}_Controller.controller     Animator Controller (animated assets)
```

`{name}` is the first 8 characters of the asset ID. If the folder already exists, `_1`, `_2`, ... is appended. Files appear only when the asset needs them (for example, no Avatar or clip for a static model).

All of these are regular Unity assets: edit the prefab, material and textures directly. Rebuild Prefab overwrites them with a fresh build.

## Troubleshooting

| Symptom | What to do |
|---|---|
| "Port 5326 is already in use" | VARCO3D is connected in another Unity Editor. Disconnect it there, then connect again here. |
| "Port 5326 is held by a connection that does not respond" | A previous session of this or another Unity Editor still holds the port. Restart that Unity Editor. |
| A rigged asset is imported as Generic | The rig is not humanoid (for example, a four-legged animal), or **Create Humanoid Avatar** is off. A Console warning saying the rig's bones are all at the same position means the asset's skeleton data is broken. |
| "Cannot import '…': …" in the Console | The USDZ uses a feature this plugin does not read. Send the message to VARCO3D support. |
| The VARCO3D window is missing after upgrading Unity to 6.5 or later | Unity's USD Importer package is still installed and does not compile. Remove `com.unity.importer.usd` in **Package Manager**. |
| Assets imported with an earlier version | They keep working and appear in **Imported Assets** ("No prefab" if that version created none). To convert one to the new format, click its **Rebuild Prefab** button. |
| An asset shows a warning icon | Hover over the icon to read the warnings. Click the icon to copy all of them, for example to send to VARCO3D support. |

## Links

- **Documentation**: https://3d.varco.ai/resources/user-guide/varco-3d-bridge-for-unity
- **Web service**: https://3d.varco.ai/
- **Terms of Use**: https://terms.varco.ai/

## License

Use of this plugin is governed by the VARCO3D Terms of Use. See https://terms.varco.ai/.
