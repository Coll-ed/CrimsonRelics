# 猩红遗物 (Crimson Relics) — Slay the Spire 2 模组

新增一个事件「猩红礼拜堂」与三件事件遗物。

> **单人模组。与联机（多人）不兼容** —— 房间回滚与遗物互换都是本地状态，没有做联机同步。

创意工坊：<https://steamcommunity.com/sharedfiles/filedetails/?id=3852264886>

---

## 内容

### 事件：猩红礼拜堂

一层极小概率出现，二层小概率出现。推开教堂的门进去，可以从骷髅身上取走三件遗物中的一件。

稀有度不是权重，是**判定**：原版事件池是 `UnstableShuffle` 后按序取，没有可调的数字，
所以在 `ActModel.GenerateRooms` 建池之后掷一次骰子（一层 5%、二层 30%），没中就从本幕事件池里摘掉；
中了才把它挪到事件池前几条，保证这一局真能走到。日志会写 `[Event] 幕 N：…`。

### 遗物

| 遗物 | 效果 |
|---|---|
| 吸血鬼的长牙 | 你无法获得格挡，每次攻击回复等额生命值 |
| 搏动的心脏 | 当受到致死伤害时，扣除生命上限抵挡伤害（只扣伤害超出当前生命的那部分） |
| 停滞的时钟 | 受到致死伤害时，将回滚游戏，每层只能使用一次 |

停滞的时钟用过之后会变成「流动的秒表」（一件无效果的遗物），进入下一层重新凝固成「停滞的时钟」——
道具从不消失，变化是**换模型**（`RelicCmd.Replace`，与「石之剑」同一套做法），不是改图标贴色。

---

## 安装

- 创意工坊订阅后自动出现在 `mods\` 下；
- 或把 `dist\CrimsonRelics\` 整个目录放进 `<游戏目录>\mods\CrimsonRelics\`。

需要与原版同版本（当前针对 v0.114.0 编译）。

---

## 构建

```powershell
pwsh -File build.ps1
```

流程：`dotnet build` → 组装 `dist\CrimsonRelics\` → 用 Godot 的导入管线（`--import`）把 `assets\`
编成 `.ctex` 后 `PCKPacker` 打包成 `CrimsonRelics.pck`。

> 素材必须走 Godot 导入管线。直接把原始 png 塞进 pck 的话，
> 游戏里 `FileAccess.FileExists=True` 但 `ResourceLoader.Exists=False`，立绘与图标全是空白。

依赖：.NET 9 SDK、Godot 4.5.1 mono（路径在 `build.ps1` 顶部）。

---

## 目录

```
src/Events/        事件模型（翻页、选项、IsAllowed）
src/Relics/        四件遗物模型
src/Patches/       事件池视图、稀有度闸门、立绘/配色/抖动、死亡音效抑制
src/Core/          房间快照与回滚、秒表互换
localization/zhs/  中文文本（事件正文与遗物描述）
localization/eng/  英文文本
assets/images/     立绘与图标
```

---

## 已知边界

- **联机（多人）不兼容。** 回滚、遗物互换都按单人写：本地改状态、不做网络同步。
- 事件立绘按 1920×1200 设计比例绘制，画面上左贴边显示；原版立绘框更宽，所以右侧不可见区被裁掉。
- 「搏动的心脏」只在**致死**那一下触发，普通伤害不触发。
- 「停滞的时钟」走房间级回滚（回到进入本房间时的状态）。

---

## 许可

代码与文本：随本仓库。立绘与图标由作者绘制，未经许可请勿单独转载。
