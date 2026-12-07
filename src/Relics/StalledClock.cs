using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Relics;
using CrimsonRelics.Core;

namespace CrimsonRelics.Relics;

/// <summary>
///     停滞的时钟 —— 事件遗物（高风险件）
///
///     受到致死伤害时不会死：整局回退到「刚进入这个房间的那一刻」。
///     触发后本层（本幕）不能再使用，下一幕恢复。永世沙漏的 Boss 战里失效。
///
/// ## 回退是什么
///     不是「重开这场战斗」，而是把整局状态（牌组、血量、遗物、地图进度）恢复到进房快照。
///     实现见 <see cref="RunRewind" />：逐句复用游戏自己的「继续游戏」流程。
///
/// ## 死亡拦截
///     同 <see cref="HeartOfPulse" />：<c>ShouldDie</c> 答「不该死」，<c>AfterPreventingDeath</c> 里做善后。
///     用 <c>_saving</c> 标记避免同一次死亡判定被问多次时答案不一致。
///
/// ## 没有主动触发
///     只有在「会致死」的那一刻自动回退。触发一次后**本层失效**，进入下一层自动恢复
///     （<see cref="IsUsedUp" /> 按 <c>TotalFloor</c> 判定）。
/// </summary>
public sealed class StalledClock : CrimsonRelic
{
    private int _usedFloor = -1;

    private bool _saving;

    public override RelicRarity Rarity => RelicRarity.Event;
    /// <summary>本幕是否已经用过。换幕自然恢复。</summary>
    /// <summary>不再用字段记状态：用掉之后这枚遗物会被换成「流动的秒表」，本层再问就是「没有时钟」。</summary>
    public override bool IsUsedUp => false;

    internal bool CanUse => !RunRewind.Busy && RoomSnapshot.Peek != null;

    private int CurrentActIndex
    {
        get
        {
            try
            {
                return Owner?.RunState?.CurrentActIndex ?? -1;
            }
            catch
            {
                return -1;
            }
        }
    }

    /// <summary>当前层（<c>TotalFloor</c>）。「一次一层」是按它算的：上一层用过，下一层自动恢复。</summary>
    private int CurrentFloor
    {
        get
        {
            try
            {
                return Owner?.RunState?.TotalFloor ?? -1;
            }
            catch
            {
                return -1;
            }
        }
    }

    public override bool ShouldDie(Creature creature)
    {
        if (_saving) return true;

        var owner = Owner;
        if (owner == null || creature != owner.Creature) return true;
        if (!CanUse) return true;
        if (IsTimeEaterFight()) return true;

        _saving = true;

        // 先把血同步补回 1：游戏判定「还能不能死」看的就是 CurrentHp，
        // 只要它 > 0，死亡动画 / 死亡音效就不会起。
        // CurrentHp 只有 getter，写入口是 public 的 SetCurrentHpInternal(decimal)。
        try
        {
            if (creature.CurrentHp < 1) creature.SetCurrentHpInternal(1m);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Clock] 补血失败（死亡表现可能仍会出现）: " + ex.Message, 1);
        }

        ModEntry.Logger.Info("[Clock] 挡下致死伤害 → 立刻开始回退。", 1);
        Trigger();

        return false;
    }

    /// <summary>起回退（只有挡死这一条路径）。</summary>
    internal void Trigger()
    {
        if (RoomSnapshot.Peek == null)
        {
            ModEntry.Logger.Info("[Clock] 没有房间快照，无法回退。", 1);
            return;
        }

        // 状态靠遗物身份承载（换遗物），这里不需要再记层号。

        try
        {
            // Flash() 会走 Player.OnRelicFlashed：自己放 FlashSfx，并在角色身上生成 NRelicFlashVfx。
            // 不要再单独 SfxCmd.Play，否则一次触发响两遍。
            Flash();
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Clock] 激活动画失败: " + ex.Message, 1);
        }

        ModEntry.Logger.Info("[Clock] 开始回退。", 1);
        TaskHelper.RunSafely(RewindThenSwapAsync());
    }

    /// <summary>回退，然后把这枚遗物换成「流动的秒表」（必须等回退结束：回退会整局重建）。</summary>
    private async Task RewindThenSwapAsync()
    {
        var ok = await RunRewind.PerformAsync();
        if (!ok)
        {
            ModEntry.Logger.Warn("[Clock] 回退没成功，保持停滞的时钟原样。", 1);
            return;
        }

        await ClockSwap.ToStopwatchAsync();
    }

    /// <summary>永世沙漏战里失效 —— 按 encounter id 判断，避免和具体怪物类耦合。</summary>
    private static bool IsTimeEaterFight()
    {
        try
        {
            var combat = CombatManager.Instance.DebugOnlyGetState();
            var id = combat?.Encounter?.Id.Entry ?? string.Empty;
            return id.Contains("TIME_EATER", StringComparison.OrdinalIgnoreCase)
                   || id.Contains("TIMEEATER", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}



