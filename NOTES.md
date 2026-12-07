# 开发笔记 · CrimsonRelics（猩红遗物）

## 一、已确认的引擎事实（0.114 反编译，全部有出处）

| 事实 | 出处 |
|---|---|
| 模组声明 `AbstractModel` 子类即被收录，无需注册 | `ModelDb.AllAbstractModelSubtypes` 并入 `ReflectionHelper.GetSubtypesInMods<AbstractModel>()` |
| 模型 Id = `Slugify(type.Name)` → **大写蛇形** | `ModelDb.GetEntry` → `StringHelper.Slugify` |
| 遗物文本键 = `Entry + ".title"` / `".description"`，表名 `relics` | `RelicModel.Title` / `_locTable = "relics"` |
| 事件文本键 = `Entry + ".title"` / `".pages.<页>.description"`，表名 `events` | `EventModel.Title` / `InitialDescription` / `LocTable` |
| 模组本地化目录 = `res://<modId>/localization/<lang>/<table>.json` | `ModManager` 的 `GetModdedLocTables` |
| 语言代码：简中 `zhs`、繁中 `zht`、英 `eng` | `LocManager._supportedLanguages` |
| pck 挂载到 **res:// 根目录** | `ProjectSettings.LoadResourcePack(Path.Combine(mod.path, modId + ".pck"))` |
| 事件翻页 = `SetEventState(LocString, IReadOnlyList<EventOption>)` | `EventModel`；`DollRoom` 同款写法 |
| 事件结束 = `SetEventFinished(LocString)` | 同上 |
| 给遗物 = `RelicCmd.Obtain<T>(Player)` | `RelicCmd` |
| 免死 = `ShouldDie(Creature) => false` + `AfterPreventingDeath(Creature)` | `FairyInABottle` |
| 改最大生命 = `CreatureCmd.SetMaxHp(Creature, decimal)`（**不需要 choiceContext**） | `CreatureCmd` |
| 禁格挡 = 覆写 `ModifyBlockMultiplicative` | `NoBlockPower`（原版，`sealed` 且每回合递减，不能直接用） |

## 二、为什么长牙不用 `NoBlockPower`

它是 `sealed`，且 `AfterSideTurnEnd` 里每回合递减一层 —— 做不到「整场战斗永久」。
改为遗物自己覆写 `ModifyBlockMultiplicative`：遗物是 `AbstractModel` 且 `ShouldReceiveCombatHooks => true`，
每笔格挡都会问它，返回 0 即彻底禁掉，**天然永久、不占 buff 栏**。

代价：玩家看不到「无法获得格挡」的图标。若以后要补图标，需要一个可用的 `PlayerChoiceContext`
（`BeforeCombatStart()` 不带 context），这是待解决项。

## 三、待办

1. **停滞的时钟**（未实现）
   方案已定：进房时快照 `RunState`；触发 = 暂停 → 黑屏 + 怀表咔哒声 → 淡入回滚后的状态。
   注意两条约束：本层触发后不可再用；永世沙漏 Boss 战中失效。
2. **素材与 pck**（未实现）
   - 事件立绘走 `res://images/events/<entry_lower>.png`，由 `EventModel` 的 private 属性决定，改不了 → 必须靠 pck 挂到 res:// 根。
   - 遗物大图标走 `res://images/relics/<entry_lower>.png`；小图标默认查固定图集，模组不在里面 →
     **覆写 `PackedIconPath` / `BigIconPath`** 指到自己的 png。
   - 本机 Godot 4.5.1 mono：`D:\Godot\Godot_v4.5.1-stable_mono_win64\`。
   - 三张图标原图偏大（526×376 / 800×983 / 1954×1184），需缩到遗物规格。
3. **事件出现概率「略低」**
   `IsAllowed` 只管「哪些局允许」，权重在事件池抽取逻辑里，尚未定位到具体入口。
4. **文字花样（变色 / 浮动）**
   代码里只确认了 `[img]...[/img]`。其余标签需对着 `LocTextLabel` 的解析器确认，不能猜。
5. **立绘缺失的容错**
   `EventModel.CreateInitialPortrait` → `PreloadManager.Cache.GetTexture2D(路径)`。路径不存在时的行为未验证 ——
   **在做出 pck 之前不要把本模组装进游戏**，以免进到事件房间时出错。

## 四、当前进度

- ✅ 工程骨架、构建脚本、双语文案（`zhs` / `eng`）
- ✅ 吸血鬼的长牙（禁格挡 + 伤害转治疗）
- ✅ 搏动的心脏（免死 + 扣最大生命换 1 血）
- ✅ 猩红礼拜堂事件（门前 → 教堂 → 两件遗物 / 离开）
- ✅ 停滞的时钟（进房快照 + 点击回退）
- ✅ 立绘 / 图标 / pck（`PACKED 5 files`）
- ✅ **模型注册**（见下节）
- ✅ **事件进事件池**（见下节）
- ⬜ 概率权重（目前是「占事件池一个位置」，不是加权）
- ⬜ 富文本样式（变色 / 浮动）

---

## 五、模型注册（2026-12-07）

> ⚠️ **本节结论已被实测推翻：`ModelDb.Inject` + `InitIds` 会导致开局崩溃。见 §八。**

### 症状

```
> event EVENT.CRIMSON_CHAPEL
[!] Event 'EVENT.CRIMSON_CHAPEL' not found
> relic add RELIC.VAMPIRES_FANG
[!] Unable to create relic
```

### 根因

`ModelDb.AllAbstractModelSubtypes` 确实会枚举到模组里的类型（`ReflectionHelper.GetSubtypesInMods`），
但那只用于「列出有哪些类型」。真正被 `GetById` 查询的是 `_contentById` 字典，
它在游戏启动的 `ModelDb.Init()` 里一次性填好 —— **那时模组还没加载**。

### 采用

```csharp
ModelDb.Inject(type);   // 官方为模组留的入口，注释写着 "Should only be used in tests and mods"
ModelDb.InitIds();      // 让新实例拿到自己的 ModelId
```

`InitIds()` 不能省：本地化键和图标路径都依赖 `Id.Entry`，缺了文本会全空。

### 怎么验证

启动日志里每个模型一行 `[Model] <类名> → EVENT.CRIMSON_CHAPEL` 之类；
之后控制台 `event` / `relic add` 都能用。

---

## 六、事件怎么才「真的会出现」（2026-12-07）

### 问题

注入只让 `ModelDb.GetById` 查得到模型 —— 玩家在地图上遇到哪个事件与它无关。
事件由 `ActModel.GenerateRooms` 决定：

```csharp
List<EventModel> list = AllEvents.Concat(ModelDb.AllSharedEvents).ToList();
_rooms.events.AddRange(list.UnstableShuffle(rng));
```

而 `AllEvents` 是每一幕**写死**的列表（`Overgrowth` / `Underdocks` …），模组事件不在里面。

### 否掉的方案

- **补 `ActModel.AllEvents`** —— 那是 abstract 属性，没有方法体可以打补丁；
  要按每个具体幕类逐个挂，而且返回的是 `IEnumerable`，每次现造实例会污染 canonical 模型。
- **控制台手动 `event`** —— 只在调试时有意义，不算「已进入游戏」。

### 采用

`RunManager.GenerateRooms()` 的 Postfix：拿 `ActModel.GetRoomsDebug()` 暴露的
`_rooms.events`（`public readonly List<EventModel>`）**插入**一格，第 0、1 幕各一份。

- 位置由**真随机**决定：一律追加到末尾的话，它就永远是本幕最后一个事件，那是固定偏移；
- 不会重复：同幕插入前查 Id；跨幕靠 `RoomSet.EnsureNextEventIsValid` 跳过 `VisitedEventIds`；
- 只在**新开局**触发（继续存档时房间池从存档还原）。

### 怎么验证

启动日志 `[Pool] EVENT.CRIMSON_CHAPEL 已进入 2 幕的事件池（第 0-1 幕）。`

---

## 七、资产自检（2026-12-07）

pck 挂在 `res://` 根，路径对不上时游戏**不报错**，只会静默出空白图或显示原始本地化 key ——
这种失败光看画面分不清「缺文件」和「路径错」。所以启动时逐个报判据：

| 判据 | 含义 |
|---|---|
| `Godot.FileAccess.FileExists(res://…)` | 文件在不在 pck 里 |
| `Godot.ResourceLoader.Exists(res://…)` | Godot 认不认它是可加载资源 |
| `File.Exists(<模组目录>/…)` | 磁盘路径（本地化走这条，不进 pck） |

日志前缀 `[Asset]`，任一为真算就位，全假报 Error。

### 已知边界

- pck 里只有 5 个文件（3 张遗物图 + 2 张事件图）；`localization\` 是随 dll 放在模组目录的。
- 事件第二页立绘改不了：`EventModel` 只有一个 `InitialPortraitPath`（private 属性），
  页面插图由原版按页名拼路径，模组无法换后缀 → 现在靠 `crimson_chapel_chapel.png` 这种同名约定试。

---

## 八、修正：`ModelDb.Inject` 是错的（同日晚，实测）

### 症状

按 §五 的做法（Inject + InitIds）装进游戏后**开局直接崩**：

```
[ERROR] Encountered error on game startup!
 ---> DuplicateModelException: ModelDb already contains ID RELIC.HEART_OF_PULSE
      mapped to type CrimsonRelics.Relics.HeartOfPulse, but you are trying to map it
      to type CrimsonRelics.Relics.HeartOfPulse:
   at MegaCrit.Sts2.Core.Models.AbstractModel..ctor()   ← 构造函数自己会登记
   at CrimsonRelics.Relics.HeartOfPulse..ctor()
   at MegaCrit.Sts2.Core.Models.ModelDb.Init_Patch11(Type[] injectedModelTypes)
```

### 真相

1. **模组类型本来就有人注册。** `ModelDb.Init` 在这台机器上挂了 **11 个补丁**
   （`Init_Patch11`），它遍历到的子类型表**已经包含模组类型** —— 所以它会自己建实例。
   我们再 `Inject` 一次 = 同一 ID 建两次 → `AbstractModel..ctor` 抛 Duplicate。
2. `InitIds()` 那次调用还额外抛了
   `ModManager is not finished initializing! ReflectionHelper.ModTypes cannot be called before that`
   —— 说明它根本不该在模组初始化阶段被调用，而且异常被我的 catch 吞了，所以只有 Inject 那半边炸出来。
3. **当初的「not found」根本不是注册问题**，是**池子**问题：
   ```csharp
   // EventConsoleCmd
   IEnumerable<EventModel> Events => ModelDb.AllEvents.Concat(ModelDb.AllAncients);
   // RelicConsoleCmd.GetRelicById
   ModelDb.AllRelics.Where(r => r.Id.Entry.Contains(id))
   ```
   而 `AllEvents = Acts.SelectMany(a => a.AllEvents).Concat(AllSharedEvents)`，
   `AllSharedEvents` 是**写死的 19 个事件**；`AllRelics = 遗物池 + 角色初始遗物`。
   模组内容进了 `_contentById`（`GetById` 查得到），但不在这些名单里 → 查不到。

### 采用

`src/Patches/ModelPoolPatches.cs`：给 `ModelDb.AllSharedEvents` / `ModelDb.AllEvents` 两个 getter 加 Postfix，
把礼拜堂**追加进视图**（只换返回值，不动缓存字段）。

- 副作用正好是想要的：`ActModel.GenerateRooms` 用 `AllEvents.Concat(AllSharedEvents)` 建每一幕事件池，
  于是礼拜堂自然进入池子，再由 `EventModel.IsAllowed`（只放 0、1 幕）筛掉不该出现的幕；
- 原来那个「往 `_rooms.events` 里手插一格」的补丁（`EventPool.cs`）已删除 —— 一个机制就够。

### 遗物为什么不补进 AllRelics

补进去会让 `ModelDb.Preload` 去加载它们的图标，而实测 pck 里的 png 是
`file=True, resource=False`（Godot 不认它是可加载资源，缺 import 元数据）。
在图标这条路修好之前不碰，避免又炸一个启动路径。
**当前后果：遗物只能通过事件获得，`relic add` 不可用。**

### 验证

启动日志无 `DuplicateModelException`，能进主菜单；
`[TrueRandom] Patch self-check: …主种子覆盖… 已由 TrueRandom 挂上`，
`[CrimsonRelics] [Model] … → EVENT.CRIMSON_CHAPEL` 四行齐全。

---

## 九、待办（按优先级）

1. ~~**pck 里的 png 不是可加载资源**~~ —— **已修，见 §十**。
2. 遗物的 `relic add` 可用性（依赖 1，如今天然解锁，见 §十末）。
3. 事件概率权重（现在是「占池子一个位置」）。
4. 富文本样式（变色 / 浮动）。

---

## 十、pck 打包必须走导入管线（同日晚，已修）

### 症状

事件立绘、遗物图标全是空白，但本地化文字正常。

### 判据（启动自检直接给出，不用猜）

```
[Asset] relic icon vampires_fang: file=True, resource=False
```

`FileAccess.FileExists=True` 说明文件在 pck 里；
`ResourceLoader.Exists=False` 说明 Godot **不认它是可加载资源**。

### 根因

`PCKPacker` 直接塞原始 png，绕过了导入管线。导出构建里 png 不是资源本体 ——
它必须先被导入成 `.ctex`，并在旁边留一个 `xxx.png.import` 说明指向它。
两者都没有 → 运行时 `ResourceLoader` 取不到纹理 → 画面空白且**不报错**。

### 采用

`build.ps1` 的 pck 阶段改成三步：

1. 把 `assets\images` 拷进一个临时 Godot 工程 `pack\importproj`（只放最小 `project.godot`）；
2. `Godot --headless --path <proj> --import` → 生成 `images\*.png.import` + `.godot\imported\*.ctex`；
3. `pack.gd` **只打包白名单** `images/` 与 `.godot/imported/`（`project.godot`、编辑器缓存一律不收）。

构建脚本对第 2 步有硬断言：`.godot\imported` 为空就 `throw`，不允许再产出一个「看起来成功但纹理加载不了」的 pck。

### 验证

```
修复前: PACKED 5 files  → [Asset] … file=True, resource=False
修复后: PACKED 20 files（5 png + 5 .import + 10 .ctex，pck 9MB→15MB）
        [Asset] relic icon vampires_fang: file=True, resource=True
        [Asset] event art INITIAL:        file=True, resource=True
```

五张图全部 `resource=True`，启动无 `DuplicateModelException`，正常进主菜单。

### 顺带解锁

图标既然可加载了，`ModelPoolPatches` 里「故意不把遗物补进 `AllRelics`」那条限制可以放开 ——
但需要重新构建 + 重启验证，未做。

---

## 十一、路径必须写在模组自己的目录下（决定性修正，2026-12-07 深夜）

### 症状

事件永远打不开：控制台 `event EVENT.CRIMSON_CHAPEL` 之后游戏直接回主菜单，日志里没有托管异常。

### 根因（游戏源码）

```
MegaCrit.Sts2.Core.Modding/ModManager.cs:115
    string path = $"res://{current.manifest.id}/localization/{language}/{file}";
```

**模组本地化只从 pck 里的 `res://<模组id>/localization/<语言>/<表>.json` 读取。**
我把它放在 dll 旁边的磁盘目录里（`mods\CrimsonRelics\localization\zhs\...`），
游戏启动时只会把它当成「不像模组清单的 json」跳过 —— 那句日志早就写出来了：

```
Found mod manifest file …\localization\zhs\events.json
JSON file … does not look like a mod manifest; skipping it.
```

于是事件的文本 key 一个都没注册，而

```csharp
// EventOption.cs
Title = eventModel.GetOptionTitle(textKey) ?? throw new InvalidOperationException("Title for " + textKey + " not found!");
Description = eventModel.GetOptionDescription(textKey) ?? throw new InvalidOperationException("Description for " + textKey + " not found!");
```

**取不到就抛异常** → 生成初始选项时炸 → 事件房间起不来。
（顺便：这两个属性查的是 `textKey + ".title"` / `".description"`，所以表里必须是双层键，
单层 `...options.ENTER` 一样会抛。）

### 约定（社区文档一致）

- ModSmith《Directory structure》：**pck 把 `{ModId}/` 映射到 `res://{ModId}/`**，
  资源用 `Res.Mod("images/x.png")` → `res://YourMod/images/x.png`；
- ModSmith《Localization Keys》：本地化放在 `{ModId}/localization/<lang>/`，各模组的表会被合并；
- RitsuLib《Custom Events》：事件模板用 `EventAssetProfile` 显式给
  `LayoutScenePath` / `BackgroundScenePath`，选项 key 由 `InitialOptionKey(...)` 生成。

### 采用

1. **pck 结构**：`CrimsonRelics/images/{relics,events}/*.png` + `CrimsonRelics/localization/<lang>/*.json`
   + `.godot/imported/*`（导入产物）。
2. **遗物图标**：`CrimsonRelic` 把 `PackedIconPath` / `PackedIconOutlinePath` / `BigIconPath`
   全部指到 `res://CrimsonRelics/images/relics/<entry>.png`（原来指向 `res://images/relics/` ——
   那是游戏自己的命名空间）。
3. **事件立绘**：`EventModel.InitialPortraitPath` 是 private 且写死 `res://images/events/<entry>.png`，
   没有覆写入口 → 补它的 getter（`EventPortraitPatch`），只对 `CrimsonChapel` 换成模组路径。
   `PreloadManager.LoadRoomEventAssets` 读的也是这个属性，所以预载清单同样跟着变。
4. **不再往磁盘复制本地化**：游戏不读那份，留着只会在日志里制造误导。

### 验证

离线探针（Godot 挂 pck 后按游戏判据逐条查）：

```
[OK] res://CrimsonRelics/images/events/crimson_chapel.png        size=(2304,1728)
[OK] res://CrimsonRelics/images/relics/vampires_fang.png         size=(256,256)
[OK] res://CrimsonRelics/localization/zhs/events.json            keys=17
[OK] res://CrimsonRelics/localization/eng/relics.json            keys=9
结论: 全部符合游戏要求
```

游戏内启动日志：9 条 `[Asset]` 全部 `file=True, resource=True`，无 `DuplicateModelException`。

### 还没被证实的一步

「本地化被合并 → 事件能打开」这一环，只能在游戏里跑 `event EVENT.CRIMSON_CHAPEL` 才算数。
探针只证明「游戏会去读的那个路径确实存在且可解析」。

---

## 十二、控制台命令的参数格式（别再踩）

```csharp
// EventConsoleCmd.Process
string eventName = args[0].ToUpperInvariant();
EventModel eventModel = Events.FirstOrDefault(c => c.Id.Entry == eventName);   // 全等
```

`Id.Entry` 是 **`CRIMSON_CHAPEL`**，不带 `EVENT.` 前缀（那是 `ModelId.ToString()` 的形式）。
所以：

| 要做的事 | 正确命令 | 错误写法 |
|---|---|---|
| 进入事件 | `event CRIMSON_CHAPEL` | ~~`event EVENT.CRIMSON_CHAPEL`~~ |
| 添加遗物 | `relic add VAMPIRES_FANG` | ~~`relic add RELIC.VAMPIRES_FANG`~~ |

`relic` 允许子串（先 `Contains` 再全等），`event` 只认全等 —— 少一个字符都报
`Event '...' not found`。

> 教训：`not found` 的第一嫌疑是**参数格式**，不是注册。
> 我在这上面绕了好几轮，把「注册」当成根因，反而引出了 Inject 崩溃和路径改造两件多余的事。

---

## 十三、事件美术的三条硬事实（2026-12-07 深夜，反编译 + pck 实测）

### 1. 立绘几何：原版就顶在 UI 栏下，别动锚点

从游戏 pck 里把 `res://scenes/events/default_event_layout.tscn` 当**文本**读出来：

```
[node name="Portrait"]
anchor_left = anchor_top = anchor_right = anchor_bottom = 0.5
offset_left = -1280, offset_top = -556, offset_right = 1280, offset_bottom = 644
expand_mode = 1     # IgnoreSize
stretch_mode = 5    # KeepAspectCentered
```

运行时日志实测（`[Visual] 立绘几何`）：`parent=1920x1200` → 矩形 `(-320,44)-(2240,1244)`。
即 2560×1200 居中摆放，**上沿正好在 UI 栏下（44）**，下沿已经探出视口（1244 > 1200）。

> 所以「底部空带」不是矩形不够高。设成 FullRect 只会把上沿顶到 UI 栏上面去
> —— 玩家一眼就看出「图片往上窜了一截」。**锚点一个字都别改，只设 `KeepAspectCovered`。**

探针脚本：`pack/emptyscan/probe_scene.gd`（`GAME_PCK=<pck 路径>`，只读文本、不实例化）。

### 2. 标题颜色会被入场动画刷掉

```csharp
// NEventLayout.SetDescription → AnimateIn 内部：
_descriptionTween.TweenProperty(_title, "modulate", Colors.White, fast ? 0.25 : 0.5);
```

白色是**写死**的。外面设 `Modulate` 只能撑到 tween 跑起来，之后必被刷白
（这就是「红一下又变回去」）。Postfix 也没用 —— tween 在后续帧才执行。

正解：接管 `AnimateIn`（Harmony Prefix 返回 false，只对我们的事件），流程照抄，
只把那一句的终点色换成我们要的。见 `EventVisualPatches.AnimateInForUs`。

### 3. 自定义花字能加，只要生成桥存在

原版 `MegaRichTextLabel._textEffects` 15 个全是固定色加少数动效，**没有彩虹**。
自己写 `CrimsonRainbow : AbstractMegaRichTextEffect`（bbcode = `rainbow`）；
编译产物里出现 `InvokeGodotClassMethod` 就说明 Godot 源生成器把桥接代码生成了，
Godot 才会回调 `_ProcessCustomFX`（用 `Select-String` 扫 dll 的 ASCII 堆即可验证）。

挂法：`InstallEffectsIfNeeded` 之后把 `CustomEffects` 整份重设成「原版 15 个 + 我们的」。
注意 `CustomEffects` 的静态类型是 `Godot.Collections.Array`（不是 `Array<RichTextEffect>`）。

`[color=#rrggbb]` 可用（游戏内实测「渴望着鲜血」变暗红）；
`.title` 键一个标签都不能有 —— 标题是 `MegaLabel : Label`，不解析 BBCode。
