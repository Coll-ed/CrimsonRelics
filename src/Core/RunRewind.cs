using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace CrimsonRelics.Core;

/// <summary>
///     把这一局回退到「刚进入这个房间的那一刻」。
///
/// ## 走的正是游戏自己的「继续游戏」流程
///     主菜单的继续是：<c>RunState.FromSerializable(save)</c> → <c>SetUpSavedSingleplayer</c> →
///     淡出 → <c>LoadRun</c> → 淡入。这里逐句照搬，只是把 save 换成我们进房时拍的那份快照。
///     这样做的结果是：**房间状态、牌组、血量、遗物全部回到进房那一刻**，
///     而不是「重开这场战斗」。
///
/// ## 为什么先 CleanUp
///     继续游戏是从「没有 run 在跑」的状态开始的。我们是从战斗中途插进去，必须先拆掉当前 run，
///     否则两套状态叠在一起会直接崩。失败时清理并放弃，玩家按正常死亡流程处理。
/// </summary>
internal static class RunRewind
{
    private static bool _running;

    internal static bool Busy => _running;

    internal static async Task<bool> PerformAsync()
    {
        if (_running) return false;

        var snapshot = RoomSnapshot.Peek;
        if (snapshot == null)
        {
            ModEntry.Logger.Error("[Clock] 没有房间快照，回退取消。", 1);
            return false;
        }

        _running = true;
        try
        {
            var game = NGame.Instance;
            if (game == null)
            {
                ModEntry.Logger.Error("[Clock] NGame 不可用，回退取消。", 1);
                return false;
            }

            var runState = RunState.FromSerializable(snapshot);

            var before = RunManager.Instance.DebugOnlyGetState();
            ModEntry.Logger.Info(
                $"[Clock] 回退前：幕 {before?.CurrentActIndex} 层 {before?.TotalFloor}；" +
                $"快照：幕 {runState.CurrentActIndex} 层 {runState.TotalFloor}；" +
                $"PreFinishedRoom={(snapshot.PreFinishedRoom == null ? "null" : "有")}", 1);

            // 黑屏（伴随时钟声在调用方播放）
            try
            {
                await game.Transition.FadeOut(0.8f, runState.Players[0].Character.CharacterSelectTransitionPath);
            }
            catch (Exception ex)
            {
                ModEntry.Logger.Warn("[Clock] 淡出失败，直接切换: " + ex.Message, 1);
            }

            RunManager.Instance.CleanUp();
            await RunManager.Instance.SetUpSavedSingleplayer(runState, snapshot);

            game.ReactionContainer.InitializeNetworking(
                new MegaCrit.Sts2.Core.Multiplayer.NetSingleplayerGameService());

            await game.LoadRun(runState, snapshot.PreFinishedRoom);
            await game.Transition.FadeIn();

            ModEntry.Logger.Info("[Clock] 已回退到进入本房间时的状态。", 1);
            var after = RunManager.Instance.DebugOnlyGetState();
            ModEntry.Logger.Info($"[Clock] 回退后：幕 {after?.CurrentActIndex} 层 {after?.TotalFloor}", 1);
            return true;
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Clock] 回退失败: " + ex, 1);
            try
            {
                RunManager.Instance.CleanUp();
            }
            catch
            {
                // 已经尽力了。
            }

            return false;
        }
        finally
        {
            _running = false;
        }
    }
}
