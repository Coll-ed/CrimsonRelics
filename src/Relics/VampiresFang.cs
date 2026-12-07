using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace CrimsonRelics.Relics;

/// <summary>
///     吸血鬼的长牙 —— 事件遗物
///
///     自己造成伤害时，回复等量生命；作为代价，整场战斗**无法通过卡牌获得格挡**。
///
/// ## 为什么不用原版 <c>NoBlockPower</c>
///     它是 <c>sealed</c>，而且 <c>AfterSideTurnEnd</c> 里每回合递减一层 —— 做不到「整场战斗永久」。
///     所以这里直接覆写遗物自己的 <c>ModifyBlockMultiplicative</c>：
///     遗物本身是 <c>AbstractModel</c> 且 <c>ShouldReceiveCombatHooks => true</c>，
///     每一笔格挡都会问它一次，返回 0 即彻底禁掉，**天然永久、不占 buff 栏**。
///
/// ## 禁的是「卡牌给的格挡」
///     与 <c>NoBlockPower</c> 保持同一语义：<c>cardSource == null</c> 或 <c>ValueProp.Unpowered</c> 时放行，
///     这样药水、遗物、能力给的格挡照旧 —— 否则会连原版机制一起改掉。
///
/// ## 回血取 <c>UnblockedDamage</c>
///     <c>DamageResult.TotalDamage</c> 含被格挡掉的部分，那不是「你造成的伤害」；
///     <c>UnblockedDamage</c> 才是真正落到对方生命上的数值。
/// </summary>
public sealed class VampiresFang : CrimsonRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;
    public override decimal ModifyBlockMultiplicative(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        var owner = Owner;
        if (owner == null || target != owner.Creature) return 1m;
        if (props.HasFlag(ValueProp.Unpowered)) return 1m;
        if (cardSource == null) return 1m;
        return 0m;
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        var owner = Owner;
        if (owner == null || dealer == null || target == null) return;
        if (dealer != owner.Creature) return;
        if (target == owner.Creature) return;
        if (owner.Creature.IsDead) return;

        var dealt = result?.UnblockedDamage ?? 0;
        if (dealt <= 0) return;

        await CreatureCmd.Heal(owner.Creature, dealt);

        // 原版遗物激活特效：Player.OnRelicFlashed 会放 FlashSfx 并在角色身上生成 NRelicFlashVfx。
        Flash();
    }
}

