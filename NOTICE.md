# NOTICE

PlateUp QoL combines code from several sources. They are not all under the same terms.
PlateUp QoL 由多个来源的代码组成，各部分条款不同。

| Part / 部分 | Source / 来源 | Terms / 条款 |
|---|---|---|
| `src/Modules/Builder/` | Restaurant Free Build 0.4.2 by `?question?` (Workshop 3815218502), decompiled and modified / 反编译后修改 | No license published; all rights to the original code remain with its author / 未发布许可证，原代码权利归原作者 |
| `src/Modules/Builder/Collision/` | Behaviour of No Teammate Collision (`ASIMOV`), No Customer Collision (`Koro Sensei`), Doors Get Out Of My Way (`Mapletav`) — reimplemented, no code or assets copied / 重新实现，未复制代码或资源 | Credit only / 仅署名 |
| `src/Modules/Picker/` | Dory's Appliance Picker by Abu Dory (Workshop 3790911780), decompiled and modified / 反编译后修改 | No license published; all rights to the original code remain with its author / 同上 |
| `src/Modules/Cards/` | Cards Manager Fix 1.5.5.1-unofficial by ONO (Workshop 3795667996), based on Cards Manager by IcedMilo (Workshop 2925956268, https://github.com/UrFriendKen/PlateUpCardsManager), decompiled and modified / 反编译后修改 | The original repository has **no license file**; no right to redistribute or modify is granted by it. All rights remain with the authors / 原仓库**无许可证文件**，未授予再分发或修改权，权利归原作者 |
| `src/Modules/Desks/` (concept) | Idea from Rigged Upgrades! Community Fix (Lil Wee Wee) / Rigged Upgrades (IcedMilo) — no code copied / 只借鉴概念，未复制代码 | Credit only / 仅署名 |
| `src/Modules/Extras/` (behaviour) | YardSale by SNG Supergirl (Workshop 3779612764, based on TrashToCash by Myles, https://github.com/FormallyMyles/TrashToCash, MIT, Copyright (c) 2023 Myles), Put It Back! by IcedMilo (Workshop 3172880463), CountUp! by Swift / Nova / Penthilus (Workshop 2927654156) — reimplemented, no code copied / 重新实现，未复制代码 | Credit only / 仅署名 |
| `src/Core/`, `src/Modules/Desks/`, batch 3 modules `src/Modules/{Extras,Conveyors,Tables,Takeout,Sushi,Buffet,Dishes,OrderHud}/`, `models/` (except `models/preview/game/`), `tools/`, `tests/` (except `tests/Builder/`, `tests/Picker/`, `tests/Cards/`) | New code and models of this repository (models made with Blender scripts, no third-party assets) / 本仓库新写的代码与模型（Blender 脚本生成，无第三方资源） | MIT (Copyright (c) 2026 Nixdorfer) |
| `models/preview/game/` | In-game screenshots used to check model fit; they show PlateUp! art (vanilla appliances, customers) / 用于核对模型尺寸的游戏内截图，含 PlateUp! 原版美术 | Not covered by the MIT license; the game art belongs to its owners / 不在 MIT 范围内，游戏美术归其所有者 |
| `lib/` | Reference-only assemblies of PlateUp! and Workshop libraries (no code) / 仅含 API 签名的引用程序集 | Belong to their owners / 归各自所有者 |

## TrashToCash (MIT)

The yard sale of `src/Modules/Extras/` reimplements the behaviour of YardSale, which is based on TrashToCash. No code was copied, but the
idea and the save scheme (sale price kept on the vanilla components) follow TrashToCash, so its license notice is kept here:
门外甩卖重新实现了 YardSale 的行为（YardSale 基于 TrashToCash）。未复制代码，但思路与存档方式沿用 TrashToCash，故保留其许可声明：

```
MIT License

Copyright (c) 2023 Myles

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

Put It Back! (IcedMilo) and CountUp! (Swift / Nova / Penthilus, https://github.com/My-PlateUp-Mods/CountUp, no license file) were
reimplemented from their behaviour only; all rights to their code remain with their authors.
Put It Back!（IcedMilo）与 CountUp!（Swift / Nova / Penthilus，仓库未附许可证）只按行为重新实现；其代码权利归原作者。

The repository as a whole is **not** offered under an open-source license. If you are an original author and want your part taken down or merged, please open an issue.
本仓库整体**不**以开源许可证提供。原作者如希望下架或合并相关部分，请提交 issue。
