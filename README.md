# PlateUp-RestaurantBuilder

An improved version of **Restaurant Free Build** for PlateUp!: press F8 at night to rebuild your restaurant right on the map, and rooms really follow the new walls. Every player can build in multiplayer.

**Restaurant Free Build** 的改进版：夜间按 F8 直接在地图上改建餐厅，房间会真正按新墙体重新划分；联机时所有玩家都能改建。

| | |
|---|---|
| Original mod / 原作 | Restaurant Free Build (0.4.2) |
| Original author / 原作者 | `?question?` (Steam name / Steam 昵称, [profile / 主页](https://steamcommunity.com/profiles/76561199083898541)) |
| Workshop | https://steamcommunity.com/sharedfiles/filedetails/?id=3815218502 |

## Changes compared to the original / 相比原作的更新

| Area / 方面 | Original / 原作 | This version / 本版本 |
|---|---|---|
| Rooms / 房间 | Rooms kept their original shape even after walls were removed / 墙拆了，房间仍保持原来的形状 | Rooms are recomputed from closed wall regions after every change: room type from the floor, stable room IDs, redundant walls/doors cleaned up; old saves are fixed once<br>每次改动后按封闭区域重新划分房间：类型由地板决定，房间 ID 保持稳定，清理多余的墙/门；旧存档会自动修正一次 |
| Decor / 装修 | Wallpaper/floor applied to the old rooms / 墙纸、地板按旧房间铺设 | Wallpaper/floor follow the new rooms / 墙纸、地板跟随新房间 |
| Seats & effects / 座位与效果 | Tables next to removed walls lost seats; room effects (e.g. calm painting) failed / 靠着已拆墙壁的桌子缺座位；房间效果（如平静画作）失效 | Use the new rooms, so both work / 按新房间计算，两者都正常 |
| Language / 语言 | Russian / English toggle / 俄/英手动切换 | Follows the game's interface language (Russian / German / Chinese / otherwise English) / 跟随游戏界面语言（俄文 / 德文 / 中文 / 其他为英文） |
| Input / 输入 | Clicks on the F8 panel also reached the game / 点 F8 面板时游戏也会响应 | While editing, your chef cannot move or interact (keyboard, mouse and gamepad); the closing click never reaches the game / 编辑时角色不能移动或交互（键盘、鼠标、手柄均屏蔽），退出时的那次点击也不会传给游戏 |
| Editor / 编辑器 | 2D floor-plan window (F8) with tiny edge buttons / F8 打开 2D 平面图窗口，边按钮很小 | F8 enters an edit mode directly on the map: grid on floor and walls, tool column (wall, door, hatch, remove, dining floor, kitchen floor; keys 1–6), click or drag to paint (one drag = one undo step), green/red hover feedback, tooltip with the change and its price / F8 直接进入地图内编辑模式：地面和墙体显示网格，左侧工具栏（墙、门、传菜口、拆除、餐厅地板、厨房地板；快捷键 1–6），点击或拖动绘制（一次拖动算一步撤销），悬停绿/红提示，光标提示显示改动和价格 |
| Actions / 操作 | Apply, reset draft, undo last applied layout / 应用、重置草稿、撤销上次布局 | Right column: Costs on/off, Undo / Redo (draft), Reset draft, Undo all (restores tonight's original layout and refunds tonight's construction coins), Clear layout (one big dining room, needs a second click), Apply (shows the price); live warning when a room would be cut off / 右侧栏：费用开关、撤销/重做（草稿）、重置草稿、撤销全部（恢复今晚改建前的布局并退还今晚的建造金币）、清空布局（变成一个大餐厅，需再点一次确认）、应用（显示价格）；房间与入口不连通时实时提示 |
| Layers / 图层 | — | Bottom bar: Furniture hidden / ghost / normal; Rooms show / hide (coloured patches with labels such as "Kitchen 1"); Draft original / compare (green = added, red = removed) / draft (preview of the result) / 底部栏：家具 隐藏/半透明/正常；房间 显示/隐藏（彩色区域加“厨房 1”等标签）；草稿 原样/对比（绿=新增，红=拆除）/草稿（预览结果） |
| Launcher / 启动按钮 | "Build [F8]" button in the corner, with a hide setting / 角落的“建造 [F8]”按钮及其隐藏开关 | Removed; F8 (or Esc) enters/leaves edit mode, during the day F8 explains that building is only possible at night / 已移除；F8（或 Esc）进入/退出编辑模式，白天按 F8 会提示只能在夜间改建 |
| Multiplayer / 联机 | Only the host could build / 只有房主能改建 | Every player can edit and apply without approval: requests go to the host through a small request channel (vanilla network messages, no extra mod needed), the host validates, charges, applies and broadcasts; money, costs setting and status are pushed to everyone; drafts are rebased when someone else applies. All players need the same mod version / 所有玩家都能编辑并直接应用：请求经由一个小型请求通道发给房主（使用原版网络消息，无需其他 mod），房主校验、扣费、应用并广播；金币、费用设置和状态同步给所有人；他人应用后草稿会自动叠加到新布局上。所有玩家需使用相同版本 |
| Floors / 地板 | — | When rooms are re-derived, every tile keeps the floor you painted (a minority tile is no longer repainted to the room's majority floor) / 重新划分房间时每个格子保留你铺的地板（少数格子不再被改成房间多数的地板） |
| Testing / 测试 | `--freebuild-smoketest`, `--freebuild-ui-test` | One in-game self-test `--freebuild-selftest` (see ARCHITECTURE.md) / 合并为一个游戏内自测参数 `--freebuild-selftest`（见 ARCHITECTURE.md） |

## Controls / 操作

| Key / 按键 | Action / 作用 |
|---|---|
| F8 | Enter / leave edit mode (restaurant, at night) / 进入/退出编辑模式（餐厅内、夜间） |
| Left mouse / 左键 | Click or drag to paint with the current tool / 用当前工具点击或拖动绘制 |
| 1–6 | Wall, door, hatch, remove, dining floor, kitchen floor / 墙、门、传菜口、拆除、餐厅地板、厨房地板 |
| Ctrl+Z / Ctrl+Y | Undo / redo in the draft / 草稿撤销/重做 |
| Esc | Cancel the current drag, otherwise leave edit mode / 取消当前拖动，否则退出编辑模式 |

Module overview: [ARCHITECTURE.md](ARCHITECTURE.md) / 模块说明见 ARCHITECTURE.md。

## Build / 编译

```sh
dotnet build src/RestaurantFreeBuild.csproj -c Release
```

`lib/` holds reference-only assemblies (signatures, no code), so it builds anywhere, including CI.
Every push to `main` builds the DLL and publishes it as a GitHub Release (`build-N`); pushing a `v*` tag publishes a release with that name.

`lib/` 中是只含 API 签名、不含代码的引用程序集，所以任何环境（包括 CI）都能编译。每次推送到 `main` 都会自动编译，并以 `build-N` 发布到 Releases；推送 `v*` 标签则以该标签名发布。

## Install / 安装

Download `RestaurantFreeBuild.dll` from [Releases](../../releases) and replace the DLL in the mod's Workshop folder
(`steamapps/workshop/content/1599600/3815218502/`), or put it in `PlateUp/Mods/RestaurantFreeBuild/`
and unsubscribe from the Workshop version. Steam may restore the Workshop DLL when that mod updates.

从 [Releases](../../releases) 下载 `RestaurantFreeBuild.dll`，替换该 mod 在 Workshop 目录（`steamapps/workshop/content/1599600/3815218502/`）中的 DLL；
或放进 `PlateUp/Mods/RestaurantFreeBuild/`，并取消订阅 Workshop 版。Workshop 版更新时，Steam 可能会把 DLL 还原。

## Credits & disclaimer / 署名与声明

This is an unofficial modification. The original mod and all rights to its code belong to its author(s) listed above.
The baseline commit is a decompile of the Workshop DLL, because no source was published; it is kept so the changes are reviewable.
If you are the original author and want this taken down or merged upstream, please open an issue.

本仓库为非官方修改版。原 mod 及其代码的一切权利归上文所列原作者所有。基线提交是 Workshop DLL 的反编译结果（原作未公开源码），保留它是为了方便查看改动。
原作者如希望下架或合并到原版，请提交 issue。
