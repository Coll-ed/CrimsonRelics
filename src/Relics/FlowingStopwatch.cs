using MegaCrit.Sts2.Core.Entities.Relics;

namespace CrimsonRelics.Relics;

/// <summary>
///     流动的秒表 —— 「停滞的时钟」用掉之后的形态（照石之剑的做法：换遗物，不刷图标）。
///
///     它**没有任何效果**：挡死、回退都在 <see cref="StalledClock" /> 上，这里只是一个实物标记，
///     告诉玩家「本层已经倒转过一次」。进入下一层时由 <see cref="ClockSwap" /> 换回停滞的时钟。
/// </summary>
public sealed class FlowingStopwatch : CrimsonRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;
}
