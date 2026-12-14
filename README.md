# PlateUp-RestaurantBuilder

An improved version of **Restaurant Free Build** for PlateUp!: press F8 at night to rebuild your restaurant right on the map, and rooms really follow the new walls. Every player can build in multiplayer. It also adds pointer facing / targeting with a configurable arm length, optional walk-through walls, mouse-wheel zoom and a player-centred camera.

**Restaurant Free Build** 的改进版：夜间按 F8 直接在地图上改建餐厅，房间会真正按新墙体重新划分；联机时所有玩家都能改建。另外加入了面朝指针 / 指针选目标（手臂长度可调）、可选的穿墙行走、滚轮缩放和人物居中镜头。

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
| Editor / 编辑器 | 2D floor-plan window (F8) with tiny edge buttons / F8 打开 2D 平面图窗口，边按钮很小 | F8 enters an edit mode directly on the map: grid on the whole lot, tool column in two columns (wall, door, hatch, remove, dining floor, kitchen floor, indoor, outdoor, entrance; keys 1–9), click or drag (wall / door / hatch / remove: hold and drag draws ONE straight line along the main direction, it grows and shrinks with the mouse and is placed only on release; indoor / outdoor: drag a rectangle, applied on release; one drag = one undo step; pressing the right button before releasing the left cancels that drag: nothing is placed, the preview disappears, releasing the left button does nothing and that right click does not revert anything; works for every tool), right click on a drafted piece reverts just that piece, of the kind the current tool edits (wall tools: the clicked edge; indoor / outdoor: the clicked tile's shape; floor tools: the clicked room's floor; one undo step), green/red hover feedback also while dragging (refused tiles of a rectangle are counted in the tooltip), a drag in progress survives another player's apply, tooltip with the change and its price / F8 直接进入地图内编辑模式：整个用地显示网格，左侧两列工具栏（墙、门、传菜口、拆除、餐厅地板、厨房地板、室内、室外、入口；快捷键 1–9），点击或拖动绘制（墙/门/传菜口/拆除：按住拖动沿主方向只拉出一道直线，长度随鼠标增减，松开左键才放置；室内/室外：框选矩形，松开时应用；一次拖动算一步撤销；松开左键前按下右键即取消本次绘制：不放置任何东西、预览消失、之后松开左键无效，这次右键也不会撤销任何改动；所有工具通用），右键点击草稿中的某处只撤销该处、且只撤销当前工具类型的改动（墙类工具：点中的那条边；室内/室外：点中格子的外形；地板工具：点中房间的地板；算一步撤销），悬停绿/红提示（拖动中同样显示，框选里被拒绝的格子数量会在提示中列出），他人应用布局时进行中的拖动不受影响，光标提示显示改动和价格 |
| Floor tools / 地板工具 | Painted one tile at a time / 逐格铺设 | Paint bucket: clicking a tile fills the whole room around it (room = area enclosed by walls/doors/hatches in the draft) in one undo step; hover highlights the whole room and the tooltip shows the price for all changed tiles / 油漆桶：点击一个格子即铺满它所在的整个房间（房间 = 草稿中被墙/门/传菜口围起来的区域），算一步撤销；悬停时高亮整个房间，提示显示所有改动格子的总价 |
| Other mods / 其他 mod | – | Works next to mods that rebuild the restaurant view themselves (e.g. FriendOS): no magenta walls after applying. Its desktop window (F10) blocks the wheel / X / C / F8 like the F6 / F7 windows. The game HUD is hidden while the editor is open so it does not cover the editor bars / 可与自行重建餐厅视图的 mod（如 FriendOS）共存：应用后墙面不再变成洋红色。其桌面窗口（F10）打开时与 F6 / F7 窗口一样屏蔽滚轮 / X / C / F8。编辑器打开时隐藏游戏 HUD，避免遮挡编辑栏 |
| Building shape / 建筑外形 | Fixed / 固定 | Indoor / Outdoor tools turn any lot tile into indoor floor or outdoor ground; outer walls follow automatically and rooms are re-derived. Refused with a reason: tiles not touching the building, the entrance and the tile in front of it, the path from the street to the entrance, special outdoor areas (gardens), tiles with an appliance on them (move it first), the last indoor tile. A building split in two or a cut-off room cannot be applied / 室内 / 室外工具可把用地内任意格子改为室内地板或室外空地，外墙自动跟随，房间重新划分。以下情况会被拒绝并说明原因：不与建筑相邻的格子、入口及其门前格子、街道到入口的通路、特殊室外区域（花园）、上面有设备的格子（请先移走）、最后一个室内格子；建筑被分割或房间与入口不连通时无法应用 |
| Entrance / 入口 | Fixed / 固定 | Entrance tool: click an outer wall to move the front door there. Always exactly one entrance; it must face the street (bottom side, as the game expects for the queue, customers and mail) with a clear outdoor path down to the street. The nameplate moves along when its new spot is free, and the hedge/fence piece in front of the new door moves into the old gap. Hedges, cobblestones and other scenery in front of the building never block the move / 入口工具：点击外墙即可把正门移到那里。始终只有一个入口；入口必须朝向街道（下侧，游戏的排队、顾客和信件都依赖这一点），且门前到街道必须是畅通的室外格子。若新位置空闲，店名牌会一起移动，新门前的树篱/围栏会移到旧门的空位。门前的树篱、石板路等景物不会阻止移动入口 |
| Building size / 建筑尺寸 | Fixed / 固定 | Size panel under the tools: X / Y with −/+ (3–30 tiles per side). A vanilla restaurant's lot is exactly its building (no outdoor tiles), so enlarge X / Y first to get outdoor ground for the Indoor tool (the tool hint and tooltip say so). Enlarging adds outdoor ground (sides and back; the street side stays, the building never grows towards the street), which you can then turn indoor; + then − in the same draft always works; shrinking only removes free outdoor columns/rows and is refused with a message if it would cut the outer walls or remove a tile with an appliance (decorative scenery such as hedges and trees does not count). Outdoor decorations around the lot (fences, back wall) and the camera bounds follow the new edges; customers' navigation area grows with the lot / 工具栏下方的尺寸面板：X / Y 加 −/+（每边 3–30 格）。原版餐厅的用地正好等于建筑本身（没有室外格子），所以要先增大 X / Y 才有室外空地给室内工具使用（工具说明和光标提示会提醒）。扩大时在两侧和后方增加室外空地（临街一侧不动，建筑不能朝街道扩展），之后可改为室内；在同一草稿里先 + 再 − 总能退回；缩小只会移除空闲的室外列/行，若会切断外墙或移除有设备的格子则拒绝并提示（树篱、树木等装饰性景物不算设备）。用地周围的室外装饰（围栏、后墙）和镜头边界随新边缘移动；顾客的寻路区域随用地扩大 |
| Prices / 价格 | Door/hatch 20, wall 10, removal 5, floor 2 per tile / 门/传菜口 20、墙 10、拆除 5、地板每格 2 | Same, plus: tile made indoor 10, tile made outdoor 5, entrance move 20, each tile added to the lot 2, shrinking free; outer walls are free (they follow the shape) / 同左，另加：格子改室内 10、改室外 5、移动入口 20、扩大用地每格 2、缩小免费；外墙免费（随外形自动生成） |
| For other mods / 供其他功能使用 | — | `RestaurantFreeBuild.BuildingInfo`: current lot and indoor size in tiles (`Width`, `Height`, `IndoorWidth`, `IndoorHeight`, world bounds) and a `Changed` event, on host and clients / `RestaurantFreeBuild.BuildingInfo`：当前用地与室内尺寸（格数及世界坐标边界）和 `Changed` 事件，房主与客户端均可用 |
| Actions / 操作 | Apply, reset draft, undo last applied layout / 应用、重置草稿、撤销上次布局 | Right column: Costs on/off, Undo / Redo (draft), Reset draft, Undo all (restores tonight's original layout and refunds tonight's construction coins), Clear layout (one big dining room, needs a second click), Apply (shows the price); live warning when a room would be cut off / 右侧栏：费用开关、撤销/重做（草稿）、重置草稿、撤销全部（恢复今晚改建前的布局并退还今晚的建造金币）、清空布局（变成一个大餐厅，需再点一次确认）、应用（显示价格）；房间与入口不连通时实时提示 |
| Editor layout / 编辑器布局 | – | Panels scale with the screen (min of width / 1280 and height / 720) and never outgrow it. Opening the editor turns the camera smoothly into a straight top-down view from directly above the lot, fitted so the whole lot sits between the panels (1280×720 up to ultrawide, up to the 30×30 maximum); mouse wheel = camera height, WASD / arrow keys = move the camera (your chef does not move). Camera changes are never undo steps, and undo never moves the camera (the framing only grows with the lot). Leaving the editor brings the gameplay camera back exactly / 面板随屏幕等比缩放（取宽/1280 与高/720 的较小值），不会超出屏幕。打开编辑器时镜头平滑切换为用地正上方的俯视图，自动让整块用地位于各面板之间（1280×720 到带鱼屏，最大 30×30 用地）；滚轮调整镜头高度，WASD / 方向键移动镜头（角色不动）。镜头变化不算撤销步骤，撤销也不会移动镜头（取景只随用地变大而扩大）。退出编辑器后精确恢复游戏镜头 |
| Layers / 图层 | — | Bottom bar: Furniture hidden / ghost / normal; Rooms show / hide (coloured patches with labels such as "Kitchen 1"); Draft original / compare (green = added, red = removed) / draft (preview of the result) / 底部栏：家具 隐藏/半透明/正常；房间 显示/隐藏（彩色区域加“厨房 1”等标签）；草稿 原样/对比（绿=新增，红=拆除）/草稿（预览结果） |
| Launcher / 启动按钮 | "Build [F8]" button in the corner, with a hide setting / 角落的“建造 [F8]”按钮及其隐藏开关 | Removed; F8 (or Esc) enters/leaves edit mode, during the day F8 explains that building is only possible at night. F8 is ignored (with a hint) while a text field, the pause menu or another mod's window (F6 picker, F7 cards manager) is open. When such a window is open over the editor, its keys and clicks (Ctrl+Z / Ctrl+Y, Esc, digits) belong to that window only, so one Ctrl+Z never undoes both a card action and an editor step / 已移除；F8（或 Esc）进入/退出编辑模式，白天按 F8 会提示只能在夜间改建。输入框、暂停菜单或其他 mod 的窗口（F6 设备选择器、F7 卡牌管理器）打开时 F8 不生效并给出提示。此类窗口叠在编辑器上打开时，按键和点击（Ctrl+Z / Ctrl+Y、Esc、数字键）只归该窗口，一次 Ctrl+Z 不会同时撤销卡牌操作和编辑器步骤 |
| F8 hint / F8 提示 | "Build [F8]" button and F8 in the editor's texts / “建造 [F8]”按钮及编辑器文字中的 F8 | No F8 hint on screen any more: no toast when the editor opens, the Exit button and the key line at the bottom no longer mention F8. F8 itself works as before / 屏幕上不再显示任何 F8 提示：打开编辑器时不再弹出提示，“退出”按钮和底部按键说明不再写 F8。F8 本身照常可用 |
| Build mode (preparation) / 构建模式（准备阶段） | Vanilla "advanced build mode" (crane; unlocked by the HQ upgrade): hold L for 0.5 s to switch, an explainer appliance (the "excavator") stands next to the front door every night, K (ready) is ignored while anyone is in build mode / 原版“高级建造模式”（吊车，HQ 升级解锁）：长按 L 0.5 秒切换；每晚正门旁会放一个说明设备（“挖掘机”）；有人处于建造模式时 K（准备）无效 | Every player starts each preparation phase (night in the restaurant, not practice mode) in build mode, also without the HQ upgrade; Tab switches chef ↔ build mode (keyboard; works for every player in multiplayer through the request channel); holding L only pings for keyboard players (gamepad players keep the vanilla hold, which also enters build mode without the HQ upgrade); K in build mode switches back to the chef and readies up in one press (vanilla's rules still apply: not while holding an appliance or in a menu); the excavator is no longer placed and is removed from older saves; the start-day warning "players in build mode" now names Tab instead of "hold Ping"; a save reloaded at night starts in build mode again. Not a mod feature: this drives the game's own build mode<br>每位玩家在每个准备阶段（餐厅夜间，练习模式除外）开始时都处于建造模式，无需 HQ 升级；Tab 在人物 ↔ 建造模式间切换（键盘；联机时通过请求通道对所有玩家生效）；键鼠玩家长按 L 只会标记（手柄玩家保留原版长按，且无需 HQ 升级也能进入建造模式）；建造模式下按 K 会先切回人物再准备开始，一次按键完成（原版规则照旧：手里拿着设备或打开菜单时不会准备）；不再放置挖掘机，旧存档里的也会被移除；开始营业前“有玩家处于建造模式”的提示改为说明 Tab 键，而不是“长按标记键”；夜间重新读档后同样会自动进入建造模式。这是游戏自带的建造模式，并非其他 mod 的功能 |
| Build-mode camera / 构建模式镜头 | WASD moves the crane like the chef / WASD 像移动人物一样移动吊车 | WASD / arrow keys pan the map (smooth, speed follows the zoom, kept over the lot); the crane always follows the mouse, also while the map moves; the wheel still zooms, X is ignored. Inside the F8 editor the editor's camera wins and the crane stands still; the pan position is kept and resumes after the editor closes. Other players' screens ignore your WASD for your crane (no jitter). Not with speedrun mode (the game turns mouse steering off there) / WASD / 方向键平移地图（平滑，速度随缩放变化，不会移出用地）；吊车始终跟随鼠标，地图移动时也一样；滚轮照常缩放，X 无效。打开 F8 编辑器时以编辑器镜头为准，吊车不动；平移位置会保留，关闭编辑器后继续。其他玩家屏幕上，你的吊车不会被你平移地图用的 WASD 推动（不再抖动）。速通模式下不生效（游戏在该模式下关闭了鼠标操控） |
| Multiplayer / 联机 | Only the host could build / 只有房主能改建 | Every player can edit and apply without approval: requests go to the host through a small request channel (vanilla network messages, no extra mod needed), the host validates, charges, applies and broadcasts; money, costs setting and status are pushed to everyone; drafts are rebased when someone else applies. All players need the same mod version / 所有玩家都能编辑并直接应用：请求经由一个小型请求通道发给房主（使用原版网络消息，无需其他 mod），房主校验、扣费、应用并广播；金币、费用设置和状态同步给所有人；他人应用后草稿会自动叠加到新布局上。所有玩家需使用相同版本 |
| Floors / 地板 | — | When rooms are re-derived, every tile keeps the floor you painted (a minority tile is no longer repainted to the room's majority floor) / 重新划分房间时每个格子保留你铺的地板（少数格子不再被改成房间多数的地板） |
| Facing / 朝向 | The chef faces the walking direction / 厨师朝着行走方向 | Keyboard + mouse: the chef always faces the mouse pointer; WASD moves independently (strafe, walk backwards). Gamepad unchanged; off while the layout editor is open. Option; the C key switches it on / off in play (same saved option as the menu, short toast "Mouse pointer facing: On / Off"; ignored in the F8 editor, in build mode, while typing, with a menu or the F6 / F7 window open)<br>键鼠玩家：厨师始终面朝鼠标指针，WASD 独立移动（可侧移、倒退）。手柄不变；编辑模式打开时不生效。可在选项中开关；游戏中按 C 键即可开关（与菜单是同一个已保存的选项，并短暂提示“鼠标指向：开 / 关”；F8 编辑器、建造模式、输入文字、菜单或 F6 / F7 窗口打开时无效） |
| Interaction target / 交互目标 | The tile in front of the chef / 厨师面前的格子 | Pointer first, vanilla as the safety net: the object under the mouse pointer wins (with the normal highlight) and held appliances are put down on the pointed tile; when there is nothing usable under the pointer (empty floor, out of reach, or the game finds the pointed interaction impossible, e.g. the HQ location map) the normal facing-based target is used, so no interaction is ever impossible. A refused pointer choice is retried about every 20 frames (only while no button is pressed), so it comes back as soon as it becomes possible (order placed, hob freed) even if the mouse does not move. Vanilla targeting while the layout editor is open<br>指针优先、原版兜底：指针下的物体优先（正常高亮），手里的家具放到指针所指的格子；指针下没有可用目标时（空地、超出手臂长度，或游戏判定该交互不可行，例如 HQ 里的地点地图）改用原版的面朝方向目标，任何交互都不会变得无法进行。被拒绝的指针目标约每 20 帧重试一次（仅在未按键时），所以鼠标不动、目标变为可交互（顾客已点单、灶台空出）后也会立刻恢复指针优先。编辑模式打开时恢复原版目标选择 |
| Arm length / 手臂长度 | Only the 8 tiles around the chef / 只能碰到身边 8 格 | Option 1–10 tiles (default 1); walls block reach unless "Walls block reach" is off<br>选项 1–10 格（默认 1）；墙会阻挡，除非关闭“墙壁阻挡交互” |
| Walls / 墙体 | Walls always block the chef / 墙总是挡住厨师 | Option "Walk through walls" (default off); the chef is still kept inside the map<br>选项“穿墙行走”（默认关）；厨师仍不会走出地图 |
| Collisions / 碰撞 | Always on (separate mods: No Teammate Collision, No Customer Collision, Doors Get Out Of My Way) / 始终开启（需另装三个 mod：No Teammate Collision、No Customer Collision、Doors Get Out Of My Way） | Four independent options, all on by default (= vanilla): **player** (chef vs chef), **customer** (chef vs customers), **door** (off: chefs pass door panels, the door swings open away from the chef as they come close and turns see-through, then closes with its vanilla spring again), **building** (chef vs walls, hatches, illusion walls and appliances / counters / tables / decorations; door panels belong to the door option; with it off the chef is still kept inside the map, like "Walk through walls"). Door off also covers the front door, like the original mod: at night a chef can walk out through the closed front door, and an open front door may swing to the other side while a chef passes. Shared: the host's settings apply to every player and any player may change them without approval (request channel); changes apply live and survive scene changes. If one of the three original mods is still installed and active it runs its collision on that machine (logged, noted in the options, the host shares that group as off so players without the mod behave the same; No Teammate Collision's config.json `Mode` is respected) and nothing is patched twice<br>四个独立选项，默认全开（= 原版）：**玩家碰撞**（厨师之间）、**顾客碰撞**（厨师与顾客）、**房门碰撞**（关闭后厨师可穿过门板，靠近时房门朝远离厨师的方向自动打开并变为半透明，离开后按原版弹簧关回）、**建筑碰撞**（厨师与墙壁、传菜口、幻象墙以及设备、台面、桌子、装饰等家具；门板归房门选项；关闭后厨师仍不会走出地图，同“穿墙行走”）。房门碰撞关闭时也包括正门（与原 mod 一致）：夜间厨师可穿过关着的正门走出餐厅，营业中打开的正门在厨师经过时可能摆向另一侧。全员共享：所有玩家使用房主的设置，任何玩家都可直接修改（经请求通道，无需批准），立即生效，切换场景后保持。若仍订阅并启用着原来的三个 mod 之一，本机对应碰撞由原 mod 负责（写入日志并在选项中提示；房主把该项按“关”共享，没装原 mod 的玩家表现一致；会读取 No Teammate Collision 的 config.json `Mode`），不会重复打补丁 |
| Camera / 镜头 | Fixed framing of the whole building / 固定框住整栋建筑 | Mouse wheel zooms smoothly (not while a menu or UI is under the pointer); X switches between building-centred and player-centred; player-centred turns on by itself when the building (indoor area) is larger than 16×12, re-checked whenever the size changes. While the layout editor (F8) is open the camera looks straight down on the whole lot (wheel = height, WASD = move; X ignored); your zoom and centring come back afterwards. No black cut-off: the far clip plane always covers the whole lot and every visible floor point, at any lot size and zoom, in the editor and in normal play (at zoom 1 only the game camera's own far plane is lengthened; it stays the live camera, so cut-scenes and other camera mods are not overridden). Very large lots (e.g. 30×30): when the game's own framing would push the front of the building off the screen, the camera keeps the game's angle but frames the building (plus one tile and the street row) clear of the HUD; the wheel still zooms out to the rest of the lot. Both are options<br>鼠标滚轮平滑缩放（菜单打开或指针在界面上时不缩放）；X 在建筑居中与人物居中之间切换；建筑（室内范围）大于 16×12 时自动人物居中，尺寸变化时重新判断。编辑模式（F8）打开时镜头从正上方俯视整块用地（滚轮调高度、WASD 移动，X 无效），退出后恢复你的缩放和居中设置。不再出现黑雾截断：远裁剪面始终覆盖整块用地和画面中所有可见地面，任何用地尺寸和缩放下、编辑器和正常游戏中都如此（缩放为 1 时只延长游戏镜头自身的远裁剪面，仍由游戏镜头控制，不会压过过场镜头或其他镜头 mod）。超大用地（如 30×30）时，若游戏自带取景会把建筑正面挤出屏幕，镜头保持游戏视角但改为框住建筑（外加一格和临街一排），并避开界面；滚轮仍可拉远看到整块用地。两项均可在选项中开关 |
| Softcore mode / 软核模式 | A lost run ends the save after day 3 (days 1–3 can be retried) / 第 3 天之后失败即存档结束（仅前三天可重试） | Option "Softcore mode" (default off): a loss on any day offers the same "retry the day" popup as days 1–3 and restarts from the save made when that day began (vanilla flow, only the day limit is lifted); the popup then reads "Want to try again?" (no day numbers). You can still end the run by declining the retry. Practice mode, HQ and achievements are untouched. Multiplayer: the host's setting applies; clients see it in their menu and can switch it, their own value comes back after leaving (also after quitting the game in the host's game)<br>选项“软核模式”（默认关）：任何一天失败都会弹出与前三天相同的“重试当天”窗口，从当天开始时的存档重新开始（沿用原版流程，只取消天数限制）；弹窗文案改为“你想再重来一次吗？”（不带天数）。仍可通过放弃重来主动结束存档。练习模式、HQ、成就不受影响。联机：以房主设置为准，客户端菜单中显示房主的设置并可切换，离开后恢复自己的设置（在房主游戏中直接退出游戏也会在下次启动时恢复） |
| Item swap / 物品交换 | Grab with something in your hand at a full counter does nothing / 手上有东西、目标也有东西时按抓取键无事发生 | Option "Swap items" (default on): that grab now swaps the hand item and the target's item, but only when nothing else would happen (pick up > put down / merge > swap), only if the game itself accepts the hand item there, never with a tray, tables, buffets or stacks; works with the mouse (pointer targeting) and the vanilla grab button (keyboard / gamepad), see [Item swap](#item-swap--物品交换)<br>选项“交换物品”（默认开）：这种情况下按抓取键会交换手上和目标里的物品；仅在原本无事发生时才交换（拾取 > 放置/合并 > 交换），且游戏本身必须允许把手上的物品放进去；手持托盘、桌子、自助餐台和叠放类设备不交换；鼠标指针与原版抓取键（键盘/手柄）都有效，见[物品交换](#item-swap--物品交换) |
| Options / 选项 | — | Main menu and pause menu → Restaurant Free Build (needs PreferenceSystem, Workshop 2949018507), split into pages so nothing is cut off: Pointer & reach / Camera / Collisions (shared) / Softcore mode, each with a Back button (saved settings kept); every option shows its name above a box with just the value ("On", "3 tiles"), like the game's own options, so no text falls back to a smaller font; per player (except collisions and softcore mode: the host's applies), follows the game language (English / 中文 / Русский / Deutsch), including the mod's button in PreferenceSystem's list<br>主菜单和暂停菜单 → 餐厅自由建造（需要 PreferenceSystem，创意工坊 2949018507），分页显示不再被截断：指针与交互 / 镜头 / 碰撞（全员共享）/ 软核模式，每页都有返回按钮（已保存的设置保留）；每个选项与游戏自带选项一样，名称在上、下方方框只显示取值（“开”“3 格”），文字不再缩小；每位玩家各自设置（碰撞和软核模式除外：以房主为准），跟随游戏语言（英 / 中 / 俄 / 德），PreferenceSystem 列表中的 mod 按钮名也一样 |
| Testing / 测试 | `--freebuild-smoketest`, `--freebuild-ui-test` | One in-game self-test `--freebuild-selftest` covering editor, shape, integration, pointer, camera, collisions and build mode; `--freebuild-pointer-selftest` runs only the pointer part, `--freebuild-softcore-selftest` the softcore part (ends the run), `--freebuild-menu-selftest` only the options menu pages in the HQ, `--freebuild-swap-selftest` only the item swap (see ARCHITECTURE.md) / 合并为一个游戏内自测参数 `--freebuild-selftest`（编辑器、外形、集成、指针、镜头、碰撞、建造模式）；`--freebuild-pointer-selftest` 只跑指针部分，`--freebuild-softcore-selftest` 只跑软核模式部分（会结束当前存档），`--freebuild-menu-selftest` 只在 HQ 中检查选项菜单各页，`--freebuild-swap-selftest` 只测物品交换（见 ARCHITECTURE.md） |

## Controls / 操作

| Key / 按键 | Action / 作用 |
|---|---|
| F8 | Enter / leave edit mode (restaurant, at night) / 进入/退出编辑模式（餐厅内、夜间） |
| Left mouse / 左键 | Click, or hold and drag: walls/doors/hatches/remove = one straight line, indoor/outdoor = rectangle; placed on release (floors and entrance: click) / 单击或按住拖动：墙/门/传菜口/拆除 = 一道直线，室内/室外 = 矩形框选；松开时放置（地板和入口为单击） |
| Right mouse / 右键 | Revert the drafted change under the pointer (of the current tool's kind) to the applied layout (one undo step); while the left button is still held: cancel that drag (nothing placed, no revert) / 把指针下的草稿改动（仅当前工具类型）恢复为已应用布局（算一步撤销）；左键仍按住时：取消本次绘制（不放置，也不撤销） |
| Mouse wheel (editor) / 滚轮（编辑器） | Camera height in the top-down view (follows the wheel-zoom option) / 俯视镜头高度（跟随滚轮缩放选项） |
| WASD / arrows (editor) / WASD / 方向键（编辑器） | Move the top-down camera / 移动俯视镜头 |
| 1–9 | Wall, door, hatch, remove, dining floor, kitchen floor, indoor, outdoor, entrance / 墙、门、传菜口、拆除、餐厅地板、厨房地板、室内、室外、入口 |
| Size panel / 尺寸面板 | X / Y −/+ resize the lot (one undo step per click) / X / Y 的 −/+ 调整用地（每次点击算一步撤销） |
| Ctrl+Z / Ctrl+Y | Undo / redo in the draft (draft edits only, never the camera) / 草稿撤销/重做（只针对草稿改动，不包括镜头） |
| Esc | Cancel the current drag (reverts only that drag), otherwise leave edit mode / 取消当前拖动（只撤回这次拖动），否则退出编辑模式 |
| X | Building-centred ↔ player-centred camera (option; ignored in the editor and in build mode) / 建筑居中 ↔ 人物居中镜头（可在选项中关闭；编辑模式和建造模式中无效） |
| C | Pointer facing on ↔ off (the "Face pointer (C)" option, saved; short toast; ignored in the editor, in build mode, while typing, with a menu or the F6 / F7 window open) / 鼠标指向 开 ↔ 关（即“面朝指针（C）”选项，会保存；短暂提示；编辑模式、建造模式、输入文字、菜单或 F6 / F7 窗口打开时无效） |
| Tab | Chef ↔ build mode (restaurant, preparation phase; not while the F8 editor, a text field, a menu or the F6 / F7 window is open) / 人物 ↔ 建造模式（餐厅准备阶段；F8 编辑器、输入框、菜单或 F6 / F7 窗口打开时无效） |
| WASD / arrows (build mode) / WASD / 方向键（建造模式） | Pan the map; the crane follows the mouse (not while a text field or the F6 / F7 window is open; inside the F8 editor the editor's camera takes WASD) / 平移地图；吊车跟随鼠标（输入框或 F6 / F7 窗口打开时无效；F8 编辑器中 WASD 归编辑器镜头） |
| K (build mode) / K（建造模式） | Back to the chef and ready up (not while typing in a text field or with the F6 / F7 window open) / 切回人物并准备开始（在输入框中输入或 F6 / F7 窗口打开时无效） |
| Mouse wheel / 鼠标滚轮 | Zoom the camera (option; not over UI; in the editor: height of the top-down view) / 镜头缩放（可在选项中关闭；在界面上无效；编辑模式中调整俯视高度） |
| Mouse pointer / 鼠标指针 | Keyboard + mouse: the chef faces it and uses what is under it / 键鼠玩家：厨师面朝指针，并与指针下的物体交互 |

Module overview: [ARCHITECTURE.md](ARCHITECTURE.md) / 模块说明见 ARCHITECTURE.md。

## Pointer & camera / 指针与镜头

| Option / 选项 | Page / 页面 | Default / 默认 | Scope / 作用范围 |
|---|---|---|---|
| Face pointer (C) / 面朝指针（C） | Pointer & reach / 指针与交互 | On / 开 | Own chef; also turns pointer targeting on; the C key flips this option / 自己的厨师；同时开启指针选取交互目标；按 C 键切换此选项 |
| Arm length / 手臂长度 | Pointer & reach / 指针与交互 | 1 (1–10) | Own chef, sent to the host / 自己的厨师，发送给房主 |
| Walls block reach / 墙壁阻挡交互 | Pointer & reach / 指针与交互 | On / 开 | Own chef, sent to the host / 自己的厨师，发送给房主 |
| Walk through walls / 穿墙行走 | Pointer & reach / 指针与交互 | Off / 关 | Own chef (movement is client-side) / 自己的厨师（移动在本机计算） |
| Player camera (X) / 人物居中（X） | Camera / 镜头 | On / 开 | Local camera; turns on by itself when the indoor area is larger than 16×12 (re-checked when the size changes) / 本地镜头；室内范围大于 16×12 时自动开启（尺寸变化时重新判断） |
| Mouse wheel zoom / 鼠标滚轮缩放 | Camera / 镜头 | On / 开 | Local camera, 0.4–2.2 × the vanilla distance; in the editor 0.25–2 × the fitted top-down height / 本地镜头，原版距离的 0.4–2.2 倍；编辑器中为俯视适配高度的 0.25–2 倍 |
| Players / 玩家碰撞 | Collisions (shared) / 碰撞（全员共享） | On / 开 | Shared (host's value, any player may change it) / 全员共享（房主的值，任何玩家可改） |
| Customers / 顾客碰撞 | Collisions (shared) / 碰撞（全员共享） | On / 开 | Shared / 全员共享 |
| Doors / 房门碰撞 | Collisions (shared) / 碰撞（全员共享） | On / 开 | Shared; off = doors swing out of the way / 全员共享；关 = 房门自动让开 |
| Walls & appliances / 建筑碰撞 | Collisions (shared) / 碰撞（全员共享） | On / 开 | Shared; walls, hatches and appliances / furniture (not door panels), chef kept on the map / 全员共享；墙壁、传菜口和家具设备（不含门板），厨师不会走出地图 |
| Softcore mode / 软核模式 | Softcore mode / 软核模式 | Off / 关 | Host's value applies to everyone / 以房主的设置为准 |
| Swap items / 交换物品 | Pointer & reach / 指针与交互 | On / 开 | Host's value applies to everyone (the swap runs on the host) / 以房主的设置为准（交换在房主端执行） |

In multiplayer every player needs this mod version; each client sends its pointer and reach settings to the host, which picks the interaction target.
X is not bound by the vanilla keyboard layout; if you rebound an action to X, X does both.
C is not bound by the vanilla keyboard layout either; if you rebind a game action to C in the controls menu, the C hotkey stays off. FriendOS (Workshop 3833117255) also uses C (its first-person camera): with both mods enabled one C press does both.
The four collision options are shared: the host pushes its values to everyone; a client changing one in its menu sends it to the host, which applies it for all. While connected, a client's menu shows the host's values (also during scene changes); its own values come back when it hosts or plays alone again, or after a minute without a host. Each machine applies the flags to its own physics (chef movement is simulated locally), so everyone sees the same.

联机时所有玩家需要同一版本的本 mod；每个客户端把自己的指针位置和手臂设置发给房主，由房主选择交互目标。原版键盘布局没有占用 X；如果你把某个动作改绑到 X，按 X 会同时触发两者。原版键盘布局同样没有占用 C；如果你在按键设置里把游戏动作改绑到 C，C 快捷键会停用。FriendOS（创意工坊 3833117255）也用 C（第一人称镜头）：两个 mod 同时启用时按一次 C 会同时触发两者。

四个碰撞选项全员共享：房主把设置推送给所有人；客户端在菜单里修改时会发给房主，由房主对所有人生效。联机期间（包括切换场景时）客户端菜单显示房主的值，自己当房主、单人游戏或一分钟没有房主时恢复自己的设置。每台机器按同一设置调整本机物理（厨师移动在本机计算），所以大家看到的效果一致。

Options: main menu and pause menu → **Restaurant Free Build** (needs PreferenceSystem, Workshop 2949018507; without it the defaults above apply). Client pointer messages use the same request channel as the layout editor.
While the layout editor is open, pointer facing and pointer targeting are off and the camera frames the whole lot between the editor panels.

选项：主菜单和暂停菜单 → **Restaurant Free Build**（需要 PreferenceSystem，创意工坊 2949018507；未安装时使用上表默认值）。客户端的指针消息与布局编辑器共用同一个请求通道。布局编辑器打开时，面朝指针和指针选目标都会暂停，镜头把整块用地框在编辑器面板之间。

Offline logic tests / 离线逻辑测试: `dotnet run --project tests/PointerMathTests`.

## Item swap / 物品交换

Holding an item and pressing grab at a target that also holds an item used to do nothing. With **Swap items** on, that grab swaps the two items.

手上拿着物品、对着同样放着物品的目标按抓取键，原版无事发生。开启 **交换物品** 后，这一下会交换两者。

| Rule / 规则 | Behaviour / 行为 |
|---|---|
| Priority / 优先级 | Pick up > put down / merge / any other vanilla grab > swap. The swap only fills "nothing would happen" (e.g. an empty cup at a coffee machine goes back into the machine, no swap) / 拾取 > 放置 / 合并 / 其他原版抓取 > 交换；只在原本无事发生时交换（例如拿空咖啡杯点咖啡机：照常放回，不交换） |
| Acceptance / 是否允许 | The game's own transfer checks decide: the chef must be allowed to take the target's item, and the target must accept the hand item once its item is out (dish-specific holders, filters, processes, locks, mixers, hobs, ovens …). Refused = nothing happens / 由游戏自身的转移判定决定：厨师必须能拿走目标里的物品，且目标在空出后必须接受手上的物品（专用托架、过滤、加工、锁定、搅拌机、灶台、烤箱等）；不允许则无事发生 |
| "First item" / “第一个物品” | The item in the target's slot (the one on top / in front) is swapped; a plate with food on it is one item and is swapped whole. Items stored behind the slot (rack, storage cupboard) stay where they are. Stacks whose items move up when the slot empties are refused while they hold more items; dispensers without a slot (dish washer, prep station, plate / ingredient sources) have nothing to swap, so dirty and clean plates never end up mixed / 交换目标槽位里的那一个（最上面/最前面的）；装了食物的盘子算一个物品，整体交换。槽位后面存放的物品（置物架、储物柜）保持不动。叠放类（槽位空出后下一个会顶上来）只要还有存货就不交换；没有槽位的供给设备（洗碗机、备菜台、盘子/食材来源）没有可交换的物品，所以脏盘子和干净盘子不会混在一起 |
| Never swapped / 不参与交换 | Tray in hand; tools; buffets; customer tables, chairs and table places; other chefs; burning, broken or locked appliances; a put down the game would turn into something else (back into a dispenser, into a bin, onto an order, into storage); appliances carried at night (night = appliance mode); hold-to-act (Act button); the layout editor and build mode / 手持托盘；工具；自助餐台；顾客的桌子、椅子与餐位；其他厨师；着火、损坏或锁定的设备；游戏会把放下变成别的动作时（放回供给设备、扔进垃圾桶、交给订单、放进储物）；夜间搬运设备（夜间为设备模式）；长按操作（操作键）；布局编辑器与建造模式 |
| Atomic / 原子性 | Both moves happen in one host update with the game's own resolver; nothing is created or destroyed, a refused swap leaves everything as it was / 两次移动在房主的同一次更新内由游戏自身的转移流程完成；不会生成或销毁物品，被拒绝时一切保持原样 |
| Input / 输入 | Mouse click with pointer targeting and the vanilla grab button (keyboard / gamepad) alike; a possible swap also keeps the pointer's target highlighted / 鼠标点击（指针选目标）与原版抓取键（键盘 / 手柄）同样有效；可交换时指针目标会保持高亮 |
| Multiplayer / 联机 | Runs on the host like every vanilla interaction (clients just press grab); the host's option applies to everyone / 与所有原版交互一样在房主端执行（客户端照常按抓取键）；以房主的选项为准 |

Code: `src/RestaurantFreeBuild/ItemSwap/` (self-contained; one enable flag in `ItemSwapSettings`). Self-test: `--freebuild-swap-selftest --freebuild-selftest-startrun` (also part of `--freebuild-selftest`).

代码：`src/RestaurantFreeBuild/ItemSwap/`（独立模块，唯一开关在 `ItemSwapSettings`）。自测：`--freebuild-swap-selftest --freebuild-selftest-startrun`（也包含在 `--freebuild-selftest` 中）。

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
Build mode (crane, Tab / K / WASD) uses PlateUp!'s own "advanced build mode" by It's Happening (vanilla game code, unlocked in the base game by an HQ upgrade); it is not taken from another mod, so there is no other mod to credit.
构建模式（吊车，Tab / K / WASD）使用的是 PlateUp! 自带的“高级建造模式”（It's Happening 开发，原版游戏中由 HQ 升级解锁），并非来自其他 mod，因此无需额外署名。

The collision options reimplement the behaviour of these Workshop mods (no code or assets copied) / 碰撞选项重新实现了以下创意工坊 mod 的功能（未复制代码或资源）:

| Mod | Author / 作者 | Workshop |
|---|---|---|
| No Teammate Collision | `ASIMOV` ([profile / 主页](https://steamcommunity.com/profiles/76561198983347588)) | https://steamcommunity.com/sharedfiles/filedetails/?id=3840849184 |
| No Customer Collision | `Koro Sensei` ([profile / 主页](https://steamcommunity.com/profiles/76561198993928647)) | https://steamcommunity.com/sharedfiles/filedetails/?id=3662813991 |
| Doors Get Out Of My Way | `Mapletav` ([profile / 主页](https://steamcommunity.com/id/mapletav)) | https://steamcommunity.com/sharedfiles/filedetails/?id=3818556776 |

本仓库为非官方修改版。原 mod 及其代码的一切权利归上文所列原作者所有。基线提交是 Workshop DLL 的反编译结果（原作未公开源码），保留它是为了方便查看改动。
原作者如希望下架或合并到原版，请提交 issue。
