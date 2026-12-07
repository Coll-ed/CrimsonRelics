using System;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace CrimsonRelics.Core;

/// <summary>
///     房间快照：每次进入房间时，把当前 <see cref="RunState" /> 序列化成一份
///     <see cref="SerializableRun" /> 留在内存里。
///
///     这就是「回到刚进入这个房间的那一刻」所需要的全部数据 —— 与游戏自己写
///     <c>current_run.save</c> 用的是同一个入口（<c>RunManager.ToSave</c>）。
///
///     **只在玩家真的持有怀表时才拍快照**：序列化整局不便宜，没这遗物就不该付这个成本。
/// </summary>
internal static class RoomSnapshot
{
    private static SerializableRun? _snapshot;

    internal static SerializableRun? Peek => _snapshot;

    /// <summary>进入房间时调用。失败只记日志，绝不影响正常游戏。</summary>
    internal static void Capture()
    {
        try
        {
            var runState = RunManager.Instance.DebugOnlyGetState();
            if (runState == null) return;

            var owns = false;
            foreach (var player in runState.Players)
            {
                foreach (var relic in player.Relics)
                {
                    if (relic is Relics.StalledClock) { owns = true; break; }
                }
                if (owns) break;
            }

            if (!owns)
            {
                _snapshot = null;
                return;
            }

            _snapshot = RunManager.Instance.ToSave(null);
            ModEntry.Logger.Info($"[Clock] 已记录房间快照（幕 {runState.CurrentActIndex}，层 {runState.TotalFloor}）", 1);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Clock] 房间快照失败: " + ex.Message, 1);
        }
    }

    internal static void Clear()
    {
        _snapshot = null;
    }
}
