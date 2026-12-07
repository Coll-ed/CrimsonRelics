using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CrimsonRelics.Relics;

/// <summary>
///     搏动的心脏 —— 事件遗物
///
///     受到致死伤害时不会死：把「把生命补回 1 需要的量」从**最大生命**里扣掉，并保留 1 点生命。
///     没有「触发后失效」：只要最大生命还大于 1 就一直能挡；降到 1、无法再降时再受致死伤害就真会死。
///
/// ## 为什么不能直接读 CurrentHp（这就是之前的 bug）
///     `AfterPreventingDeath` 被调用时，生命**已经被打到 ≤ 0**（游戏会夹到 0），
///     所以 `deficit = 1 - CurrentHp` 永远等于 1 —— 表现出来就是「每次只扣 1 点最大生命」。
///     而「能只扣 1 点」本身就是错的：那一击该扣多少，取决于它打掉了多少。
///
/// ## 正确的取数
///     在 `ModifyHpLostBeforeOsty`（生命真正被扣之前）记下**这一击之前**的生命和**这一击的扣血量**：
///     之后的生命 = 之前 - 扣血，于是
///         缺口 = 1 - (之前 - 扣血)
///     这就是把生命补回 1 所需的确切数值，跟格挡 / 生命 / buff 削减后的实际扣血一致。
/// </summary>
public sealed class HeartOfPulse : CrimsonRelic
{
    private bool _saving;

    /// <summary>这一击之前自己有多少生命（在扣血回调里抓）。</summary>
    private decimal _hpBeforeHit = -1m;

    /// <summary>这一击实际扣掉的生命。</summary>
    private decimal _hpLost = 0m;

    public override RelicRarity Rarity => RelicRarity.Event;

    /// <summary>永远不「用完」—— 只受最大生命的下限约束。</summary>
    public override bool IsUsedUp => false;

    /// <summary>
    ///     生命要被扣之前抓样本。**只记录，不改数值**（返回原 amount）。
    ///     时机在扣血之前，所以此刻的 `CurrentHp` 就是挨打前的生命。
    /// </summary>
    public override decimal ModifyHpLostBeforeOsty(
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        try
        {
            var owner = Owner;
            if (owner != null && target == owner.Creature && amount > 0m)
            {
                _hpBeforeHit = target.CurrentHp;
                _hpLost = amount;
            }
        }
        catch
        {
            // 取不到就维持上一次的值，不影响扣血本身。
        }

        return amount;
    }

    public override bool ShouldDie(Creature creature)
    {
        if (_saving) return true;

        var owner = Owner;
        if (owner == null || creature != owner.Creature) return true;

        // 最大生命已经到 1，没有可扣的余地了 —— 这一下挡不住。
        if (creature.MaxHp <= 1m) return true;

        _saving = true;
        return false;
    }

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (!_saving) return;
        _saving = false;

        var owner = Owner;
        if (owner == null || creature != owner.Creature) return;

        try
        {
            var deficit = CostOfThisHit(creature);
            var newMax = Math.Max(1m, creature.MaxHp - deficit);
            await CreatureCmd.SetMaxHp(creature, newMax);

            if (creature.CurrentHp < 1m)
            {
                await CreatureCmd.Heal(creature, 1m - creature.CurrentHp);
            }

            // 原版遗物激活特效：Player.OnRelicFlashed 会放 FlashSfx 并在角色上生成 NRelicFlashVfx。
            Flash();
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error($"[HeartOfPulse] 免死善后失败: {ex.Message}", 1);
        }
        finally
        {
            _hpBeforeHit = -1m;
            _hpLost = 0m;
        }
    }

    /// <summary>
    ///     这一击的代价 = 把生命补回 1 所差的量。
    ///     有抓样本就按样本算；抓不到（例如反伤 / 脚本直接设 HP）就退回「至少 1 点」。
    /// </summary>
    private decimal CostOfThisHit(Creature creature)
    {
        if (_hpBeforeHit >= 0m && _hpLost > 0m)
        {
            var hpAfterHit = _hpBeforeHit - _hpLost;
            return Math.Max(1m, 1m - hpAfterHit);
        }

        // 兜底：按当前生命算（会被夹到 0，所以至少 1）。
        return Math.Max(1m, 1m - creature.CurrentHp);
    }
}
