using System;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using CrimsonRelics.Relics;

namespace CrimsonRelics.Core;

/// <summary>
///     时钟的两种形态互换 —— 完全照原版石之剑（<c>SwordOfStone</c>）的写法：
///
///         // SwordOfStone.AfterCombatVictory
///         await RelicCmd.Replace(this, ModelDb.Relic&lt;SwordOfJade&gt;().ToMutable());
///
///     关键就是这三件：`RelicCmd.Replace(原, 新)` + `ModelDb.Relic&lt;T&gt;()` + `ToMutable()`。
///     替换是把遗物栏里那一格**原地换掉**：图标、悬浮提示、描述、计数器全部跟着重建，
///     不需要任何人手动刷新 UI（这就是之前染色那套失败的原因：状态变了没人调 UpdateTexture）。
///
///     停滞的时钟 --受致死伤害、回退完成后--> 流动的秒表
///     流动的秒表 --进入下一层-->             停滞的时钟
/// </summary>
internal static class ClockSwap
{
    /// <summary>回退完成后调用：时钟 → 秒表。</summary>
    internal static async Task ToStopwatchAsync()
    {
        var player = CurrentPlayer();
        if (player == null) return;

        var clock = player.Relics.OfType<StalledClock>().FirstOrDefault();
        if (clock == null)
        {
            ModEntry.Logger.Warn("[Clock] 回退后找不到停滞的时钟，无法换成秒表。", 1);
            return;
        }

        await RelicCmd.Replace(clock, ModelDb.Relic<FlowingStopwatch>().ToMutable());
        ModEntry.Logger.Info("[Clock] 已变为「流动的秒表」。", 1);
    }

    /// <summary>进入新的一层时调用：秒表 → 时钟。</summary>
    internal static async Task ToClockAsync()
    {
        var player = CurrentPlayer();
        if (player == null) return;

        var watch = player.Relics.OfType<FlowingStopwatch>().FirstOrDefault();
        if (watch == null) return;

        await RelicCmd.Replace(watch, ModelDb.Relic<StalledClock>().ToMutable());
        ModEntry.Logger.Info("[Clock] 新的一层：已恢复为「停滞的时钟」。", 1);
    }

    /// <summary>玩家身上是不是秒表形态。</summary>
    internal static bool HoldsStopwatch()
    {
        var player = CurrentPlayer();
        return player != null && player.Relics.OfType<FlowingStopwatch>().Any();
    }

    private static Player? CurrentPlayer()
    {
        try
        {
            return RunManager.Instance.DebugOnlyGetState()?.Players.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Clock] 取当前玩家失败: " + ex.Message, 1);
            return null;
        }
    }
}
