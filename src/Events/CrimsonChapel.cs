using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using CrimsonRelics.Relics;

namespace CrimsonRelics.Events;

/// <summary>
///     猩红礼拜堂 —— 一二层事件，概率略低。
///
///     两页结构：
///       INITIAL（墙里的门）── 推门进入 ──▶ CHAPEL（破败教堂 + 骷髅）
///                                   └─ 离开 → 事件结束
///       CHAPEL 里从骷髅身上取走一件遗物，事件结束。
///
/// ## 翻页怎么写
///     <c>GenerateInitialOptions()</c> 只产出第一页的选项；
///     选项被选中后调用 <c>SetEventState(描述, 新选项集)</c> 换页 —— 与 <c>DollRoom</c> 同一套写法。
///     结束用 <c>SetEventFinished(描述)</c>。
///
/// ## 掉率
///     <see cref="IsAllowed" /> 只负责「哪些局允许出现」（这里限制在前两层）。
///     具体权重属于事件池的抽取逻辑，不在事件类里 —— 见 NOTES.md 的待办。
/// </summary>
public sealed class CrimsonChapel : EventModel
{
    internal const string PageInitial = "INITIAL";
    internal const string PageChapel = "CHAPEL";

    /// <summary>离开：标题恢复白色，正文里「松了口气」浮起来。</summary>
    internal const string PageLeave = "LEAVE";

    internal const string PageFang = "FANG";
    internal const string PageClock = "CLOCK";
    internal const string PageHeart = "HEART";

    /// <summary>
    ///     当前页。翻页本身不换立绘（<c>EventModel</c> 只有一个 <c>InitialPortraitPath</c>），
    ///     所以由 <c>EventVisualPatches</c> 读这个值决定画哪张图。
    /// </summary>
    internal string CurrentPage { get; private set; } = PageInitial;

    /// <summary>
    ///     让画面上认定的页回写进模型。
    ///     事件中途退出游戏时，结算页的正文是**存进存档**的旧串；重新进入以后
    ///     <see cref="CurrentPage" /> 早已回到 INITIAL，视觉层只能从「画面上是什么字」反推页。
    /// </summary>
    internal void SetDisplayPage(string page)
    {
        CurrentPage = page;
    }

    /// <summary>一二层：<c>CurrentActIndex</c> 从 0 开始。三层及以后不再出现。</summary>
    public override bool IsAllowed(IRunState runState)
    {
        try
        {
            return runState.CurrentActIndex <= 1;
        }
        catch
        {
            return false;
        }
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        return new[]
        {
            new EventOption(this, Enter, "CRIMSON_CHAPEL.pages.INITIAL.options.ENTER"),
            new EventOption(this, Leave, "CRIMSON_CHAPEL.pages.INITIAL.options.LEAVE")
        };
    }

    private async Task Enter()
    {
        var options = new List<EventOption>
        {
            new EventOption(this, TakeFang, "CRIMSON_CHAPEL.pages.CHAPEL.options.FANG",
                HoverTipFactory.FromRelic<VampiresFang>()),
            new EventOption(this, TakeClock, "CRIMSON_CHAPEL.pages.CHAPEL.options.CLOCK",
                HoverTipFactory.FromRelic<StalledClock>()),
            new EventOption(this, TakeHeart, "CRIMSON_CHAPEL.pages.CHAPEL.options.HEART",
                HoverTipFactory.FromRelic<HeartOfPulse>())
        };

        // 先改页标记再换状态：SetDescription 的 Postfix 会据此把立绘换成教堂那张。
        CurrentPage = PageChapel;
        SetEventState(L10NLookup("CRIMSON_CHAPEL.pages.CHAPEL.description"), options);
        await Task.CompletedTask;
    }

    private async Task Leave()
    {
        // 先改页标记再结束：SetEventFinished 内部会走 SetEventState → SetDescription，
        // 视觉补丁在那一刻读 CurrentPage 决定标题颜色。
        CurrentPage = PageLeave;
        SetEventFinished(L10NLookup("CRIMSON_CHAPEL.pages.LEAVE.description"));
        await Task.CompletedTask;
    }

    private async Task TakeFang()
    {
        CurrentPage = PageFang;
        if (Owner != null) await RelicCmd.Obtain<VampiresFang>(Owner);
        SetEventFinished(L10NLookup("CRIMSON_CHAPEL.pages.FANG.description"));
    }

    private async Task TakeHeart()
    {
        CurrentPage = PageHeart;
        if (Owner != null) await RelicCmd.Obtain<HeartOfPulse>(Owner);
        SetEventFinished(L10NLookup("CRIMSON_CHAPEL.pages.HEART.description"));
    }

    private async Task TakeClock()
    {
        CurrentPage = PageClock;
        if (Owner != null) await RelicCmd.Obtain<StalledClock>(Owner);
        SetEventFinished(L10NLookup("CRIMSON_CHAPEL.pages.CLOCK.description"));
    }
}
