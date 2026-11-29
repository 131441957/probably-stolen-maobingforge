# 许可与第三方说明 / License & third-party notices

**MaoBingForge（小毛病工坊）** 以 **GNU General Public License v3.0（GPL-3.0）** 发布。
完整许可正文见同目录的 [LICENSE](LICENSE)。

> 简单说：你可以自由使用、修改、再发布本模组；**再发布时必须同样以 GPL-3.0 开源**，
> 并保留版权声明与许可声明。商业使用不禁止，但不提供任何担保。

## 1. 游戏本身（Probably Stolen）

本模组通过引用游戏自带的 `Assembly-CSharp.dll`、`UnityEngine.*` 调用**游戏公开 API**
（`DirectoryMaster`、`ItemDirectory`、`StoreClientManager`、`ChemicalHelper`、`LootRegistry`、`AudioDirectory` 等）。
模组**不包含也不分发**任何游戏文件或游戏代码副本；`manifest.xml` 声明的能力
（`files` / `network` / `reflection-external`）全部由游戏自带的模组扫描器校验。

GPL-3.0 覆盖的是**本模组自己的源码**；游戏本体仍受其原有许可约束。

## 2. 不含第三方素材

模组本身**不附带**任何字体、图标、音频或立绘：

- 物品图、NPC 立绘、磁带音乐由玩家自己放进 `ItemImages\` / `NpcPortraits\` / `Music\`
- 界面使用游戏自带的字体与图集

## 3. 源码获取

GPL-3.0 要求分发时提供对应源码。源码即发布仓库中的 `src/`、`MaoBingForge.csproj`、`manifest.xml`、`Data/`；
构建方式见仓库说明（`dotnet build -c Release`，需引用游戏自带 DLL）。
