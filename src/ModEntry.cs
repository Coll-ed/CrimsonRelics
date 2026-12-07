using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;
using CrimsonRelics.Core;

namespace CrimsonRelics;

/// <summary>
///     模组入口。
///
///     遗物与事件本身是 <c>AbstractModel</c> 子类，<c>ModelDb.AllAbstractModelSubtypes</c>
///     会通过 <c>ReflectionHelper.GetSubtypesInMods</c> 自动收录 —— 那部分不需要注册、也不需要补丁。
///     这里只做两件额外的事：
///       1. 订阅 <c>RunManager.RoomEntered</c>，进房时给怀表拍一份整局快照；
///       2. 挂一个补丁，让怀表在背包里点得动（原版遗物没有主动使用接口）。
/// </summary>
[ModInitializer("Initialize")]
public static class ModEntry
{
    internal const string ModId = "CrimsonRelics";

    internal static Logger Logger { get; } = new Logger(ModId, (LogType)0);

    internal static string ModDirectory { get; private set; } = ".";

    public static void Initialize()
    {
        ModDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

        var assembly = typeof(ModEntry).Assembly;
        Logger.Info($"Loaded {ModId} v{assembly.GetName().Version}", 1);

        ReportModel(typeof(Relics.VampiresFang));
        ReportModel(typeof(Relics.HeartOfPulse));
        ReportModel(typeof(Relics.StalledClock));
        ReportModel(typeof(Events.CrimsonChapel));

        RegisterRelicPool();
        VerifyAssets();

        // 进房快照：只有玩家持有怀表时才真的序列化整局。事件订阅失败不该拦住其它功能。
        try
        {
            RunManager.Instance.RoomEntered += OnRoomEntered;
            Logger.Info("[Clock] 已订阅 RunManager.RoomEntered（房间快照 + 秒表还原）。", 1);
        }
        catch (Exception ex)
        {
            Logger.Error("[Clock] 订阅 RoomEntered 失败，怀表将无法回退: " + ex.Message, 1);
        }

        var harmony = new Harmony(ModId);        try
        {
            harmony.PatchAll(assembly);
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(ModId);
            Logger.Error($"{ModId} 补丁安装失败（已回滚，事件与遗物仍然可用，只有怀表的回退失效）: {ex}", 1);
            return;
        }

        // 怀表没有主动触发，只在挡死时回退；这里不再检查点击补丁。
    }

    /// <summary>
    ///     进房回调：拍一份整局快照；如果玩家身上是「流动的秒表」形态，
    ///     说明已经进到新的一层 —— 换回「停滞的时钟」（照石之剑的 RelicCmd.Replace 写法）。
    /// </summary>
    private static void OnRoomEntered()
    {
        RoomSnapshot.Capture();

        try
        {
            if (Core.ClockSwap.HoldsStopwatch())
            {
                MegaCrit.Sts2.Core.Helpers.TaskHelper.RunSafely(Core.ClockSwap.ToClockAsync());
            }
        }
        catch (Exception ex)
        {
            Logger.Error("[Clock] 秒表还原失败: " + ex.Message, 1);
        }
    }

    private static void ReportModel(Type type)
    {
        try
        {
            Logger.Info($"[Model] {type.Name} → {MegaCrit.Sts2.Core.Models.ModelDb.GetId(type)}", 1);
        }
        catch (Exception ex)
        {
            Logger.Error($"[Model] {type.Name} 取 Id 失败: {ex.Message}", 1);
        }
    }

    /// <summary>
    ///     把三件遗物注册进 <c>EventRelicPool</c>（游戏官方为模组留的入口）。
    ///
    /// ## 为什么必须进池子
    ///     <c>RelicModel.Pool = ModelDb.AllRelicPools.First(p =&gt; p.AllRelicIds.Contains(Id))</c>，
    ///     不在任何池里就抛 `Sequence contains no matching element` —— 而这句会被
    ///     悬浮提示（`HoverTip` → `DynamicDescription` → `EnergyIconHelper.GetPool`）踩到，
    ///     表现为「点了事件的选项什么也没发生」：
    ///     <code>
    ///     System.InvalidOperationException: Sequence contains no matching element
    ///        at RelicModel.get_Pool()
    ///        at HoverTipFactory.FromRelic[T]()
    ///        at CrimsonRelics.Events.CrimsonChapel.Enter()
    ///     </code>
    ///
    /// ## 为什么用 AddModelToPool 而不是自己补集合
    ///     这是游戏自带的机制：<c>RelicPoolModel.AllRelics</c> 内部就有
    ///     <c>ModHelper.ConcatModelsFromMods(this, _relics)</c>。
    ///     走官方入口后，`AllRelics`、图鉴、`relic add`、能量图标、悬浮提示全部自动正确，
    ///     不需要我再去改 `ModelDb` 的任何只读集合。
    ///
    /// ## 时机
    ///     必须在池子「冻结」之前调用（冻结发生在首次访问该池的 `AllRelics` 时，
    ///     也就是游戏初始化 Preload 阶段）。模组初始化早于那一步，所以放在这里。
    ///     太晚调用会抛 "it's too late! You must add content before the game is initialized."
    /// </summary>
    private static void RegisterRelicPool()
    {
        var types = new[]
        {
            typeof(Relics.VampiresFang), typeof(Relics.HeartOfPulse), typeof(Relics.StalledClock),
            typeof(Relics.FlowingStopwatch)
        };

        foreach (var type in types)
        {
            try
            {
                MegaCrit.Sts2.Core.Modding.ModHelper.AddModelToPool(
                    typeof(MegaCrit.Sts2.Core.Models.RelicPools.EventRelicPool), type);
                Logger.Info($"[Pool] {type.Name} 已注册进 EventRelicPool", 1);
            }
            catch (Exception ex)
            {
                Logger.Error($"[Pool] {type.Name} 注册进遗物池失败（悬浮提示与描述会不可用）: {ex.Message}", 1);
            }
        }
    }
    ///
    ///     为什么要这么较真：pck 挂在 res:// 根，路径对不上时游戏**不会报错**，
    ///     只会静默画出一张空白图或者显示原始本地化 key —— 那种失败光看画面很难判断是「缺文件」还是「路径错」。
    ///     这里同时报两个判据：
    ///       · <c>FileAccess.FileExists</c>：文件在不在 pck 里；
    ///       · <c>ResourceLoader.Exists</c>：Godot 认不认它是一个可加载资源（png 能不能当 Texture2D 用）。
    ///     两者都真才算「资产就位」。
    /// </summary>
    private static void VerifyAssets()
    {
        var relics = new[]
        {
            typeof(Relics.VampiresFang), typeof(Relics.HeartOfPulse), typeof(Relics.StalledClock)
        };

        foreach (var type in relics)
        {
            string entry;
            try
            {
                entry = MegaCrit.Sts2.Core.Models.ModelDb.GetId(type).Entry.ToLowerInvariant();
            }
            catch
            {
                continue;
            }

            ReportAsset($"relic icon {entry}", $"res://{ModId}/images/relics/{entry}.png");
        }

        ReportAsset("event art INITIAL", $"res://{ModId}/images/events/crimson_chapel.png");
        ReportAsset("event art CHAPEL", $"res://{ModId}/images/events/crimson_chapel_chapel.png");

        // 本地化只认 res://<modId>/localization/<lang>/<表>.json（ModManager.cs:115）。
        foreach (var lang in new[] { "zhs", "eng" })
        {
            foreach (var table in new[] { "relics", "events" })
            {
                ReportAsset($"loc {lang}/{table}", $"res://{ModId}/localization/{lang}/{table}.json");
            }
        }
    }

    /// <summary>
    ///     报一条资产检查结果。<paramref name="diskPath" /> 给定时，任一判据为真即视为就位
    ///     （本地化读磁盘、图标读 <c>res://</c>，两条路都存在）。
    /// </summary>
    private static void ReportAsset(string what, string path, string? diskPath = null)
    {
        try
        {
            var file = Godot.FileAccess.FileExists(path);
            var resource = Godot.ResourceLoader.Exists(path);
            var disk = diskPath != null && File.Exists(diskPath);

            var line = $"[Asset] {what}: file={file}, resource={resource}" +
                       (diskPath != null ? $", disk={disk}" : "") + $"  {path}";

            if (file || resource || disk)
            {
                Logger.Info(line, 1);
            }
            else
            {
                Logger.Error(line, 1);
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"[Asset] {what} 检查失败: {ex.Message}  {path}", 1);
        }
    }
}
