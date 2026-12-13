# Tullag's Tpactile Tool

### A Bannerlord asset explorer with GTS/GTP TileSets support

Based on [TpacTool](https://github.com/Wuan23/TpacTool), this version adds automatic TileSets texture assembly for previewing and exporting material texture slots.

Open the Bannerlord installation folder or a module's asset folder. The app searches module folders for `TileSets`/`Tilesets` containing `Bannerlord.gts`, `ValidMaterials.xml`, and `pages/*.gtp`.

---


<a href="https://github.com/Ayboge/tullags-tpactile-tool/actions/workflows/windows-build.yml">
	<img src="https://github.com/Ayboge/tullags-tpactile-tool/actions/workflows/windows-build.yml/badge.svg" />
</a>

<a href="https://github.com/Ayboge/tullags-tpactile-tool/blob/main/LICENSE">
	<img src="https://img.shields.io/github/license/Ayboge/tullags-tpactile-tool.svg?style=flat" />
</a>

-------------------

The original TpacTool is by [szszss](https://github.com/szszss/TpacTool) and is maintained by [hunharibo](https://github.com/hunharibo/TpacTool).

-------------------

#### New Features

This version includes the following enhancements:

##### Single Asset Export
Export any single asset (model, material, texture, skeleton, animation, etc.) as a separate .tpac file directly from the asset detail page.

##### Skeleton Visualization
View skeleton bones, joints, and colliders directly in the OpenGL preview. Toggle visibility of skeleton structure, joints, and collision bodies.

<img src="assets/skeleton_preview.png" alt="skeleton_preview" width="800" />

##### AnimationClip Viewer
Browse and view AnimationClip assets with detailed information.

<img src="assets/animationclip_viewer.png" alt="animationclip_viewer" width="800" />

##### TileSets Texture Preview and Export
Resolve texture data stored in `Bannerlord.gts` and `pages/*.gtp` when selecting a texture or material. Material texture slots backed by TileSets can then be previewed and exported alongside regular textures.

#### Download

Windows builds are published from the GitHub Actions workflow. Open the latest successful **Windows Build** run, then download the `Tullags-Tpactile-Tool-Windows` artifact.

#### License

This project is licensed under the MIT License. See [LICENSE](LICENSE) for details.
