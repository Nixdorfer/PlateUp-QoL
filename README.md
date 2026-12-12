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
