# PlateUp-RestaurantBuilder

An improved version of **Restaurant Free Build** for PlateUp!: rebuild your restaurant's walls with the F8 editor, and rooms now really follow the new walls.

**Restaurant Free Build** 的改进版：用 F8 编辑器改建餐厅墙体，房间会真正按新墙体重新划分。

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
| Language / 语言 | Russian / English toggle / 俄/英手动切换 | Follows the game's interface language (Russian / Chinese / otherwise English) / 跟随游戏界面语言（俄文 / 中文 / 其他为英文） |
| Input / 输入 | Clicks on the F8 panel also reached the game / 点 F8 面板时游戏也会响应 | Mouse input to the game is blocked while the panel is open / 面板打开时游戏收不到鼠标输入 |
| Facing / 朝向 | The chef faces the walking direction / 厨师朝着行走方向 | Keyboard + mouse: the chef always faces the mouse pointer; WASD moves independently (strafe, walk backwards). Gamepad unchanged. Option<br>键鼠玩家：厨师始终面朝鼠标指针，WASD 独立移动（可侧移、倒退）。手柄不变。可在选项中开关 |
| Interaction target / 交互目标 | The tile in front of the chef / 厨师面前的格子 | The object under the mouse pointer (with the normal highlight); empty floor under the pointer = no target; held appliances are put down on the pointed tile<br>鼠标指针下的物体（正常高亮）；指针下是空地时没有交互目标；手里的家具放到指针所指的格子 |
| Arm length / 手臂长度 | Only the 8 tiles around the chef / 只能碰到身边 8 格 | Option 1–10 tiles (default 1); walls block reach unless "Walls block reach" is off<br>选项 1–10 格（默认 1）；墙会阻挡，除非关闭“墙壁阻挡交互” |
| Walls / 墙体 | Walls always block the chef / 墙总是挡住厨师 | Option "Walk through walls" (default off); the chef is still kept inside the map<br>选项“穿墙行走”（默认关）；厨师仍不会走出地图 |
| Camera / 镜头 | Fixed framing of the whole building / 固定框住整栋建筑 | Mouse wheel zooms smoothly (not while a menu or UI is under the pointer); X switches between building-centred and player-centred; player-centred turns on by itself for buildings larger than 16×12. Both are options<br>鼠标滚轮平滑缩放（菜单打开或指针在界面上时不缩放）；X 在建筑居中与人物居中之间切换；建筑大于 16×12 时自动人物居中。两项均可在选项中开关 |
| Options / 选项 | — | Main menu and pause menu → Restaurant Free Build (needs PreferenceSystem, Workshop 2949018507); per player, follows the game language (English / 中文 / Русский / Deutsch)<br>主菜单和暂停菜单 → Restaurant Free Build（需要 PreferenceSystem，创意工坊 2949018507）；每位玩家各自设置，跟随游戏语言（英 / 中 / 俄 / 德） |

## Pointer & camera / 指针与镜头

| Option / 选项 | Default / 默认 | Scope / 作用范围 |
|---|---|---|
| Face the mouse pointer / 面朝鼠标指针 | On / 开 | Own chef; also turns pointer targeting on / 自己的厨师；同时开启指针选取交互目标 |
| Arm length / 手臂长度 | 1 | Own chef, sent to the host / 自己的厨师，发送给房主 |
| Walls block reach / 墙壁阻挡交互 | On / 开 | Own chef, sent to the host / 自己的厨师，发送给房主 |
| Walk through walls / 穿墙行走 | Off / 关 | Own chef (movement is client-side) / 自己的厨师（移动在本机计算） |
| Player-centred camera (X) / 人物居中镜头（X 键） | On / 开 | Local camera / 本地镜头 |
| Mouse wheel zoom / 鼠标滚轮缩放 | On / 开 | Local camera / 本地镜头 |

In multiplayer every player needs this mod version; each client sends its pointer and reach settings to the host, which picks the interaction target.
X is not bound by the vanilla keyboard layout; if you rebound an action to X, X does both.

联机时所有玩家需要同一版本的本 mod；每个客户端把自己的指针位置和手臂设置发给房主，由房主选择交互目标。原版键盘布局没有占用 X；如果你把某个动作改绑到 X，按 X 会同时触发两者。

Self-test (developers): start the game with `--freebuild-pointer-selftest`, then enter HQ or a restaurant as host; results go to `D:/Proj/PlateUp/_test/RestaurantBuilder-pointer/`. Offline logic tests: `dotnet run --project tests/PointerMathTests`.

自测（开发者）：用 `--freebuild-pointer-selftest` 启动游戏，以房主身份进入总部或餐厅；结果写入 `D:/Proj/PlateUp/_test/RestaurantBuilder-pointer/`。离线逻辑测试：`dotnet run --project tests/PointerMathTests`。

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
