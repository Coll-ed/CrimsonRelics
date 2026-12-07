using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using CrimsonRelics.Events;

namespace CrimsonRelics.Patches;

/// <summary>
///     事件稀有度闸门：一层极小概率、二层小概率。
///
/// ## 原版事件池是怎么建的（_decompile/ActModel.cs:339-368）
///     List&lt;EventModel&gt; list = AllEvents.Concat(ModelDb.AllSharedEvents).ToList();
///     list.RemoveAll(...)                                  // 只按 Epoch 解锁过滤
///     _rooms.events.AddRange(list.UnstableShuffle(rng));   // 洗牌，**没有权重**
/// 取的时候是 <c>_rooms.NextEvent =&gt; events[eventsVisited % events.Count]</c>，
/// 也就是「洗好牌按顺序发」。原版池子里二十多个事件，进池即均匀 —— 想让某个事件
/// 少见，**只能在建池这一步动手**，抽取那一步没有可以调的数字。
///
/// ## 为什么不在 PullNextEvent 上掷骰
///     拉取的顺序已经固定，只有在「轮到它」的时候才掷一次；而玩家一层通常只走过
///     三四个问号节点，排在十几位的事件根本走不到。那样算出来的出现率 = 骰子概率 ×
///     走到的概率，远远低于设定的数字。所以判定必须在建池时做完，一次一幕：
///
///     幕 0（一层）：5% 放行
///     幕 1（二层）：30% 放行
///     其它幕     ：不放行
///
///     放行时把它挪到事件池**前几个位置**（<see cref="EarlyWindow" /> 内随机），
///     保证「放行」真的等于「这一局能看见」；否则 5% 会退化成几乎为零。
///     不放行就直接从本幕事件池里摘掉 —— 本局这一幕彻底不出现。
///
/// ## 证据
///     开局建池时写日志（每个模组事件一行）：
///       放行  [Event] 幕 1：猩红礼拜堂放行（判定 12.3% &lt; 30%），事件池位置 2/24
///       不放行 [Event] 幕 0：猩红礼拜堂未放行（判定 74.1% ≥ 5%），已从本幕事件池移除，剩 23 条
///     想核对就从存档开局后的 godot.log 里搜 <c>[Event] 幕</c>。
/// </summary>
[HarmonyPatch(typeof(ActModel), nameof(ActModel.GenerateRooms), new[] { typeof(RunState) })]
internal static class EventRarityGatePatch
{
    /// <summary>各幕放行概率（键是幕序号，从 0 开始；不在表里 = 不放行）。</summary>
    private static readonly Dictionary<int, double> KeepChance = new()
    {
        [0] = 0.05, // 一层：极小概率
        [1] = 0.30  // 二层：小概率
    };

    /// <summary>放行后落位范围：事件池前几条。一层的问号节点通常不超过这个数。</summary>
    private const int EarlyWindow = 4;

    [HarmonyPostfix]
    private static void Postfix(ActModel __instance, RunState runState)
    {
        try
        {
            if (runState == null) return;

            var act = ActIndexOf(runState, __instance);
            var events = __instance.GetRoomsDebug().events;
            var at = events.FindIndex(e => e is CrimsonChapel);
            if (at < 0)
            {
                ModEntry.Logger.Info("[Event] 猩红礼拜堂不在本幕事件池里（注册缺失？）", 1);
                return;
            }

            // 池子里可能不止一份：GenerateRooms 是 `AllEvents.Concat(AllSharedEvents)`，
            // 而 chapel 同时挂在两个视图上，公共事件在池里本来就会出现两遍（原版公共事件同样如此）。
            // 所以「不放行」必须删干净，删一条的话另一条还会照常出现。
            var copies = events.Count(e => e is CrimsonChapel);
            var chance = KeepChance.TryGetValue(act, out var c) ? c : 0.0;

            // 三层及以后：直接摘掉，不留一条永远被 IsAllowed 跳过的死条目。
            if (chance <= 0.0)
            {
                events.RemoveAll(e => e is CrimsonChapel);
                ModEntry.Logger.Info(
                    $"[Event] 幕 {act}：不在前两层，猩红礼拜堂已从事件池移除（{copies} 份），剩 {events.Count} 条。", 1);
                return;
            }

            var roll = Random.Shared.NextDouble();
            if (roll >= chance)
            {
                events.RemoveAll(e => e is CrimsonChapel);
                ModEntry.Logger.Info(
                    $"[Event] 幕 {act}：猩红礼拜堂未放行（判定 {roll:P1} ≥ {chance:P0}，池中共 {copies} 份），已全部移除，剩 {events.Count} 条。", 1);
                return;
            }

            // 放行：挪到前几个位置，保证玩家真能走到。
            var target = Math.Min(events.Count - 1, Random.Shared.Next(0, EarlyWindow));
            if (at != target)
            {
                var chapel = events[at];
                events.RemoveAt(at);
                events.Insert(target, chapel);
            }

            ModEntry.Logger.Info(
                $"[Event] 幕 {act}：猩红礼拜堂放行（判定 {roll:P1} < {chance:P0}），事件池位置 {target}/{events.Count}。", 1);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Event] 稀有度闸门异常（本次按原样放行）: " + ex.Message, 1);
        }
    }

    /// <summary>这个 ActModel 在 runState.Acts 里的下标（拿不到就退回当前幕）。</summary>
    private static int ActIndexOf(RunState runState, ActModel act)
    {
        var acts = runState.Acts;
        for (var i = 0; i < acts.Count; i++)
        {
            if (ReferenceEquals(acts[i], act)) return i;
        }
        return runState.CurrentActIndex;
    }
}
