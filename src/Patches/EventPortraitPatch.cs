using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using CrimsonRelics.Events;

namespace CrimsonRelics.Core;

/// <summary>
///     事件立绘路径接管。
///
///     <c>EventModel.InitialPortraitPath</c> 是 **private** 且写死成
///     `res://images/events/&lt;entry&gt;.png` —— 那是游戏自己的命名空间，模组按约定不该往那里写
///     （pck 的 `CrimsonRelics/` 对应 `res://CrimsonRelics/`）。
///     属性没有可覆写的入口，所以补它的 getter：只对本模组的事件替换路径，其它事件原样。
///
///     `PreloadManager.LoadRoomEventAssets` 收集预载清单时读的也是这个属性，
///     所以补在这里，进入事件房间前预载的就已经是我们的图了。
/// </summary>
[HarmonyPatch(typeof(EventModel), "get_InitialPortraitPath")]
internal static class EventPortraitPatch
{
    internal const string EventImageRoot = "res://CrimsonRelics/images/events/";

    [HarmonyPostfix]
    private static void Postfix(EventModel __instance, ref string __result)
    {
        try
        {
            if (__instance == null) return;
            if (!(__instance is CrimsonChapel)) return;
            __result = EventImageRoot + __instance.Id.Entry.ToLowerInvariant() + ".png";
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Portrait] 替换事件立绘路径失败: " + ex.Message, 1);
        }
    }
}
