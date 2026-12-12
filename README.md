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
| Editor / 编辑器 | 2D floor-plan window (F8) with tiny edge buttons / F8 打开 2D 平面图窗口，边按钮很小 | F8 enters an edit mode directly on the map: grid on the whole lot, tool column in two columns (wall, door, hatch, remove, dining floor, kitchen floor, indoor, outdoor, entrance; keys 1–9), click or drag to paint (one drag = one undo step), green/red hover feedback, tooltip with the change and its price / F8 直接进入地图内编辑模式：整个用地显示网格，左侧两列工具栏（墙、门、传菜口、拆除、餐厅地板、厨房地板、室内、室外、入口；快捷键 1–9），点击或拖动绘制（一次拖动算一步撤销），悬停绿/红提示，光标提示显示改动和价格 |
| Floor tools / 地板工具 | Painted one tile at a time / 逐格铺设 | Paint bucket: clicking a tile fills the whole room around it (room = area enclosed by walls/doors/hatches in the draft) in one undo step; hover highlights the whole room and the tooltip shows the price for all changed tiles / 油漆桶：点击一个格子即铺满它所在的整个房间（房间 = 草稿中被墙/门/传菜口围起来的区域），算一步撤销；悬停时高亮整个房间，提示显示所有改动格子的总价 |
| Building shape / 建筑外形 | Fixed / 固定 | Indoor / Outdoor tools turn any lot tile into indoor floor or outdoor ground; outer walls follow automatically and rooms are re-derived. Refused with a reason: tiles not touching the building, the entrance and the tile in front of it, the path from the street to the entrance, special outdoor areas (gardens), tiles with an appliance on them (move it first), the last indoor tile. A building split in two or a cut-off room cannot be applied / 室内 / 室外工具可把用地内任意格子改为室内地板或室外空地，外墙自动跟随，房间重新划分。以下情况会被拒绝并说明原因：不与建筑相邻的格子、入口及其门前格子、街道到入口的通路、特殊室外区域（花园）、上面有设备的格子（请先移走）、最后一个室内格子；建筑被分割或房间与入口不连通时无法应用 |
| Entrance / 入口 | Fixed / 固定 | Entrance tool: click an outer wall to move the front door there. Always exactly one entrance; it must face the street (bottom side, as the game expects for the queue, customers and mail) with a clear outdoor path down to the street. The nameplate moves along when its new spot is free / 入口工具：点击外墙即可把正门移到那里。始终只有一个入口；入口必须朝向街道（下侧，游戏的排队、顾客和信件都依赖这一点），且门前到街道必须是畅通的室外格子。若新位置空闲，店名牌会一起移动 |
| Building size / 建筑尺寸 | Fixed / 固定 | Size panel under the tools: X / Y with −/+ (3–30 tiles per side). Enlarging adds outdoor ground (sides and back; the street side stays), which you can then turn indoor; shrinking only removes free outdoor columns/rows and is refused with a message if it would cut the outer walls or remove a tile with an appliance. Outdoor decorations around the lot (fences, back wall) and the camera bounds follow the new edges; customers' navigation area grows with the lot / 工具栏下方的尺寸面板：X / Y 加 −/+（每边 3–30 格）。扩大时在两侧和后方增加室外空地（临街一侧不动），之后可改为室内；缩小只会移除空闲的室外列/行，若会切断外墙或移除有设备的格子则拒绝并提示。用地周围的室外装饰（围栏、后墙）和镜头边界随新边缘移动；顾客的寻路区域随用地扩大 |
| Prices / 价格 | Door/hatch 20, wall 10, removal 5, floor 2 per tile / 门/传菜口 20、墙 10、拆除 5、地板每格 2 | Same, plus: tile made indoor 10, tile made outdoor 5, entrance move 20, each tile added to the lot 2, shrinking free; outer walls are free (they follow the shape) / 同左，另加：格子改室内 10、改室外 5、移动入口 20、扩大用地每格 2、缩小免费；外墙免费（随外形自动生成） |
| For other mods / 供其他功能使用 | — | `RestaurantFreeBuild.BuildingInfo`: current lot and indoor size in tiles (`Width`, `Height`, `IndoorWidth`, `IndoorHeight`, world bounds) and a `Changed` event, on host and clients / `RestaurantFreeBuild.BuildingInfo`：当前用地与室内尺寸（格数及世界坐标边界）和 `Changed` 事件，房主与客户端均可用 |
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
| Left mouse / 左键 | Click or drag to paint with the current tool (floors and entrance: click) / 用当前工具点击或拖动绘制（地板和入口为单击） |
| 1–9 | Wall, door, hatch, remove, dining floor, kitchen floor, indoor, outdoor, entrance / 墙、门、传菜口、拆除、餐厅地板、厨房地板、室内、室外、入口 |
| Size panel / 尺寸面板 | X / Y −/+ resize the lot (one undo step per click) / X / Y 的 −/+ 调整用地（每次点击算一步撤销） |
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
