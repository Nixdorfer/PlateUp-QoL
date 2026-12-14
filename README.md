# PlateUp QoL

One PlateUp! mod that merges three quality-of-life mods into a single `PlateUpQoL.dll`:

| Module | Based on | Previous repo |
|---|---|---|
| Builder | Restaurant Free Build | [PlateUp-RestaurantBuilder](https://github.com/Nixdorfer/PlateUp-RestaurantBuilder) |
| Picker | Dory's Appliance Picker | [PlateUp-AppliancePicker](https://github.com/Nixdorfer/PlateUp-AppliancePicker) |
| Cards | Cards Manager (Fix) | [PlateUp-CardsManager](https://github.com/Nixdorfer/PlateUp-CardsManager) |

The full history of all three repositories is kept (`git log --follow src/Modules/<Module>/...`).

> Work in progress. Credits, change tables, hotkeys and the F1 settings sheet are documented as they land.
> The original READMEs (with credits and change tables) are in [`docs/legacy/`](docs/legacy/).

## 中文

PlateUp QoL：把 Restaurant Free Build（Builder）、Dory's Appliance Picker（Picker）、Cards Manager（Cards）三个 mod 合并为一个 `PlateUpQoL.dll`。
三个仓库的完整提交历史均已保留。原 README（含致谢与改动表）见 `docs/legacy/`。

## Install

Download `PlateUpQoL.dll` from the latest [Release](../../releases) and put it into `PlateUp/Mods/PlateUpQoL/`.
Do not load it together with the three old mods.

## Build

```sh
dotnet build src/PlateUpQoL.csproj -c Release
```

`lib/` holds reference-only assemblies (see `lib/README.md`).

## Disclaimer

Unofficial modification. The original mods belong to their authors; if an original author asks for removal, please open an issue.
