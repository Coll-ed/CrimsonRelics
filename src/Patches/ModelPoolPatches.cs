using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using CrimsonRelics.Events;

namespace CrimsonRelics.Core;

/// <summary>
///     把猩红礼拜堂补进「事件池视图」。
///
/// ## 为什么不是 ModelDb.Inject
///     走过一次弯路：以为控制台 `not found` 是没注册，于是调了 `ModelDb.Inject` + `InitIds`，
///     结果**开局直接崩**（`DuplicateModelException`）——
///     模组类型的注册本来就由 `ModelDb.Init` 负责，再 Inject 一次就是同一 ID 建两次。
///
/// ## 控制台 `not found` 的真实原因
///     两个：
///       1. `EventConsoleCmd` 拿 `Id.Entry` 做**全等**比较，
///          而 `Id.Entry` 是 `CRIMSON_CHAPEL`（不带 `EVENT.` 前缀）—— 命令写错就永远找不到；
///       2. 它查的是 `ModelDb.AllEvents`，而
///          `AllEvents = Acts.SelectMany(a =&gt; a.AllEvents).Concat(AllSharedEvents)`，
///          `AllSharedEvents` 是写死的 19 个事件 —— 模组事件不在里面。
///
///     所以这里补的是**视图**：给两个 getter 加 Postfix 追加，只换返回值、不动缓存字段。
///     副作用正好是想要的：`ActModel.GenerateRooms` 用 `AllEvents.Concat(AllSharedEvents)` 建
///     每一幕的事件池，于是礼拜堂自然进入池子，再由 `IsAllowed`（只放 0、1 幕）筛掉不该出现的幕。
///
/// ## 遗物不走这里
///     遗物有游戏自带的注册入口：`ModHelper.AddModelToPool&lt;EventRelicPool, T&gt;()`
///     （见 <see cref="ModEntry.RegisterRelicPool" />）。走官方入口后
///     `AllRelics` / 图鉴 / `relic add` / 悬浮提示全部自动正确，不需要改 ModelDb 的集合。
/// </summary>
internal static class EventPoolView
{
    private static EventModel? _chapel;
    private static bool _warned;

    internal static EventModel? Chapel()
    {
        if (_chapel != null) return _chapel;
        try
        {
            _chapel = ModelDb.GetById<EventModel>(ModelDb.GetId<CrimsonChapel>());
        }
        catch (Exception ex)
        {
            if (!_warned)
            {
                _warned = true;
                ModEntry.Logger.Error("[Pool] 取不到礼拜堂模型，事件不会进入任何事件池: " + ex.Message, 1);
            }
        }

        return _chapel;
    }

    /// <summary>原集合没有礼拜堂就在末尾追加一份，已有则原样返回。</summary>
    internal static IEnumerable<EventModel> Append(IEnumerable<EventModel>? raw)
    {
        if (raw == null) return Array.Empty<EventModel>();

        var model = Chapel();
        if (model == null) return raw;

        return raw.Any(e => e != null && e.Id.Entry == model.Id.Entry)
            ? raw
            : raw.Concat(new[] { model });
    }
}

/// <summary><c>ModelDb.AllSharedEvents</c> —— 不属于任何一幕的公共事件名单。</summary>
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllSharedEvents), MethodType.Getter)]
internal static class AllSharedEventsPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref IEnumerable<EventModel> __result)
    {
        try
        {
            __result = EventPoolView.Append(__result);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Pool] AllSharedEvents 追加失败: " + ex.Message, 1);
        }
    }
}

/// <summary>
///     <c>ModelDb.AllEvents</c> —— 控制台 <c>event &lt;id&gt;</c> 就是从这里找的。
///     这个属性有缓存字段，所以即使 <see cref="AllSharedEvents" /> 变了，缓存里也可能还是旧的；
///     在这里再补一次，保证控制台也能查到。
/// </summary>
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllEvents), MethodType.Getter)]
internal static class AllEventsPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref IEnumerable<EventModel> __result)
    {
        try
        {
            __result = EventPoolView.Append(__result);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Pool] AllEvents 追加失败: " + ex.Message, 1);
        }
    }
}
