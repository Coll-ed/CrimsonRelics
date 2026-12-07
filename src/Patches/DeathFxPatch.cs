using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using CrimsonRelics.Core;

namespace CrimsonRelics.Patches;

/// <summary>
///     回退过程中不要播玩家的死亡音效。
///
///     时钟挡下致死伤害时会把血同步补回 1，正常不会再走死亡表现；
///     但伤害结算的那一帧有可能已经把死亡音效排进队列，
///     这里在音效真正播放前再挡一次：只要回退在跑，就不播。
/// </summary>
[HarmonyPatch(typeof(SfxCmd), nameof(SfxCmd.PlayDeath), new[] { typeof(Player) })]
internal static class DeathSfxSuppressPatch
{
    [HarmonyPrefix]
    private static bool Prefix()
    {
        return !RunRewind.Busy;
    }
}
