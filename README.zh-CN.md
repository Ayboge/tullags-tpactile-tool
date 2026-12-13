# Tullag's Tpactile Tool
### 支持 GTS/GTP TileSets 的 Bannerlord 资源浏览器

<a href="https://github.com/Ayboge/tullags-tpactile-tool/actions/workflows/windows-build.yml">
	<img src="https://github.com/Ayboge/tullags-tpactile-tool/actions/workflows/windows-build.yml/badge.svg" />
</a>

<a href="https://github.com/Ayboge/tullags-tpactile-tool/blob/main/LICENSE">
	<img src="https://img.shields.io/github/license/Ayboge/tullags-tpactile-tool.svg?style=flat" />
</a>

-------------------

基于 [TpacTool](https://github.com/Wuan23/TpacTool)，增加自动读取 TileSets 纹理并支持预览和导出。

-------------------

#### 新增功能

本 Fork 包含以下增强功能：

##### 单资源导出
将任意单个资源（模型、材质、纹理、骨骼、动画等）直接导出为独立的 .tpac 文件。

##### 骨骼可视化
直接在 OpenGL 预览中查看骨骼、关节和碰撞体。可切换骨骼结构、关节和碰撞体的显示。

<img src="assets/skeleton_preview.png" alt="skeleton_preview" width="800" />

##### AnimationClip 查看器
浏览和查看 AnimationClip 资源及其详细信息。

<img src="assets/animationclip_viewer.png" alt="animationclip_viewer" width="800" />

##### TileSets 纹理预览与导出
选择纹理或材质时，读取存储在 `Bannerlord.gts` 和 `pages/*.gtp` 中的纹理数据。材质中由 TileSets 提供的纹理槽也可进行预览和导出。

#### 许可证

本项目采用 MIT 许可证开源。详见 [LICENSE](LICENSE)。
