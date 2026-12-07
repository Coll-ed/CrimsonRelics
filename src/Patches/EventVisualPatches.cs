using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.addons.mega_text;
using CrimsonRelics.Events;

namespace CrimsonRelics.Core;

/// <summary>
///     事件画面：翻页换图、每页换标题（文字 + 颜色 + 动效）、花字效果装好。
///
/// ## 立绘几何：一个字都别改
///     从游戏 pck 里读出来的 `default_event_layout.tscn` 真实几何：
///         anchor 全 0.5；offset (-1280,-556)-(1280,644)；expand_mode=1；stretch_mode=5
///     运行时实测：parent=1920x1200 → 矩形 (-320,44)-(2240,1244)。
///     也就是 2560×1200 的矩形居中摆，**上沿正好顶在 UI 栏下（44）**，下沿已经探出视口。
///     锚点一动，上沿就会顶到 UI 栏上面去。所以这里只设 `KeepAspectCovered`，几何不动。
///
/// ## 标题为什么不能在外面着色
///     `SetDescription` 内部会调 `AnimateIn()`，里面有一句写死的
///         _descriptionTween.TweenProperty(_title, "modulate", Colors.White, …)
///     外面设的颜色必被它刷掉（Postfix 也不行，tween 在后续帧才跑）。
///     所以接管 `AnimateIn`（只对我们的礼拜堂），把终点色换成该页该有的颜色。
///
/// ## 每页的标题 / 颜色 / 动效
///     INITIAL  猩红礼拜堂   暗红      静
///     CHAPEL   抉择，抉择   血色循环  抖动
///     LEAVE    猩红礼拜堂   正常      静
///     FANG     吸血鬼的复苏 鲜血色    静
///     CLOCK    停滞的时间   蓝色      静
///     HEART    快，再快点   棕红色    浮动跳动（心跳式双跳）
///     颜色走 `font_color` 主题覆盖，**不能走 `Modulate`**：Modulate 是乘法，
///     原色 × 目标色只会更暗更脏（要蓝、乘出来是深绿）。标题是 `MegaLabel : Label`，不解析 BBCode。
///
/// ## 花字
///     `_description` 是 `MegaRichTextLabel`。`SetTextAutoSize` 只在文本真的变了时才
///     调 `InstallEffectsIfNeeded`，所以每次换页补装一次，并把自定义 `[rainbow]` 挂上。
/// </summary>
internal static class EventVisuals
{
    internal const string ImageRoot = "res://CrimsonRelics/images/events/";
    private const string Table = "events";

    private static readonly Color Crimson = new("b3122b");
    private static readonly Color Blood = new("b00a16");
    private static readonly Color Brown = new("9c3b22");
    private static readonly Color SkyBlue = new("87ceeb");
    private static readonly Color Normal = new(1f, 1f, 1f);

    /// <summary>「抉择，抉择」的变色色环 —— 血色族，不是彩虹（彩虹留给怀表）。</summary>
    private static readonly Color[] HotCycle =
    {
        new("ff2b2b"), new("6d0a16"), new("ff5a3c"), new("b3122b")
    };

    private const float CycleStep = 0.32f;

    private static readonly AccessTools.FieldRef<NEventLayout, EventModel> EventField =
        AccessTools.FieldRefAccess<NEventLayout, EventModel>("_event");

    private static readonly AccessTools.FieldRef<NEventLayout, TextureRect> PortraitField =
        AccessTools.FieldRefAccess<NEventLayout, TextureRect>("_portrait");

    private static readonly AccessTools.FieldRef<NEventLayout, Label> TitleField =
        AccessTools.FieldRefAccess<NEventLayout, Label>("_title");

    private static readonly AccessTools.FieldRef<NEventLayout, MegaRichTextLabel> DescField =
        AccessTools.FieldRefAccess<NEventLayout, MegaRichTextLabel>("_description");

    private static readonly AccessTools.FieldRef<NEventLayout, MegaLabel> SharedField =
        AccessTools.FieldRefAccess<NEventLayout, MegaLabel>("_sharedEventLabel");

    private static readonly ConditionalWeakTable<NEventLayout, TitleAnim> Anims = new();

    private static readonly MethodInfo? InstallEffects =
        typeof(MegaRichTextLabel).GetMethod("InstallEffectsIfNeeded",
            BindingFlags.Instance | BindingFlags.NonPublic);


    private sealed class TitleAnim
    {
        public Tween? Motion;
        public Tween? Cycle;
        public Tween? Fade;
        public Vector2 BasePos;
        public bool Settled;
        public string MotionKind = "";
        public string SyncedPage = "";
    }

    private static TitleAnim AnimOf(NEventLayout layout)
    {
        return Anims.GetValue(layout, _ => new TitleAnim());
    }

    internal static bool IsOurs(NEventLayout layout)
    {
        return EventField(layout) is CrimsonChapel;
    }

    private static string PageOf(NEventLayout layout)
    {
        return EventField(layout) is CrimsonChapel chapel
            ? chapel.CurrentPage
            : CrimsonChapel.PageInitial;
    }

    /// <summary>该页标题（本地化 `CRIMSON_CHAPEL.pages.X.title`，缺了就用中文兜底）。</summary>
    private static string TitleFor(string page)
    {
        switch (page)
        {
            case CrimsonChapel.PageChapel: return Lookup("CRIMSON_CHAPEL.pages.CHAPEL.title", "抉择，抉择");
            case CrimsonChapel.PageFang: return Lookup("CRIMSON_CHAPEL.pages.FANG.title", "吸血鬼的复苏");
            case CrimsonChapel.PageClock: return Lookup("CRIMSON_CHAPEL.pages.CLOCK.title", "停滞的时间");
            case CrimsonChapel.PageHeart: return Lookup("CRIMSON_CHAPEL.pages.HEART.title", "快，再快点");
            default: return Lookup("CRIMSON_CHAPEL.pages.INITIAL.title", "猩红礼拜堂");
        }
    }

    private static string Lookup(string key, string fallback)
    {
        try
        {
            var text = new LocString(Table, key).GetFormattedText();
            // 查不到时游戏可能把 key 原样回给你，别把 "CRIMSON_CHAPEL.pages.FANG.title" 摆到标题上。
            if (string.IsNullOrWhiteSpace(text) || text.Contains("CRIMSON_CHAPEL.")) return fallback;
            return text;
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>该页标题的颜色。</summary>
    private static Color TintFor(string page)
    {
        switch (page)
        {
            case CrimsonChapel.PageChapel: return HotCycle[0];
            case CrimsonChapel.PageLeave: return Normal;
            case CrimsonChapel.PageFang: return Blood;
            case CrimsonChapel.PageClock: return SkyBlue;
            case CrimsonChapel.PageHeart: return Brown;
            default: return Crimson;
        }
    }

    /// <summary>
    ///     立绘：左沿贴屏幕左边，右边超出部分裁掉。
    ///
    ///     原版是 2560×1200 居中摆在 1920×1200 的可视区里 → **左右各切 12.5%**。
    ///     这里把控件右移到屏幕左边（左沿 = 0），于是：
    ///         · 左边一点都不切，源图 0% 就是屏幕 0%
    ///         · 右边切掉 25%（2560 宽只露出 1920）
    ///     换算：屏幕位置% = 源图位置% × 4/3。
    ///     顶部仍保持原版位置（正好贴 UI 栏下沿），高度不变。
    /// </summary>
    internal static void DressPortrait(NEventLayout layout)
    {
        var rect = PortraitField(layout);
        if (rect == null) return;

        rect.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        rect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;

        var parent = rect.GetParentControl();
        var pw = parent?.Size.X ?? 0f;
        var ph = parent?.Size.Y ?? 0f;
        if (pw <= 1f || ph <= 1f) return;

        // 先按当前几何折成父坐标的绝对像素（反复调用结果一致）。
        var left = pw * rect.AnchorLeft + rect.OffsetLeft;
        var top = ph * rect.AnchorTop + rect.OffsetTop;
        var right = pw * rect.AnchorRight + rect.OffsetRight;
        var bottom = ph * rect.AnchorBottom + rect.OffsetBottom;

        var width = right - left;
        var height = bottom - top;
        if (width <= 1f || height <= 1f) return;

        rect.AnchorLeft = 0f;
        rect.AnchorTop = 0f;
        rect.AnchorRight = 0f;
        rect.AnchorBottom = 0f;
        rect.OffsetLeft = 0f;
        rect.OffsetTop = top;
        rect.OffsetRight = width;          // 宽度不变 = 比例不变
        rect.OffsetBottom = top + height;  // 高度不变
    }

    /// <summary>刷新整页。</summary>
    internal static void ApplyPage(NEventLayout layout)
    {
        if (EventField(layout) is not CrimsonChapel chapel) return;

        var desc = DescField(layout);
        var anim = AnimOf(layout);

        // 页以**画面上的正文**为准：存档恢复出来的结算页带的是旧串，
        // 光看 CurrentPage 会永远停在 INITIAL。
        var page = ResolvePage(desc?.Text, chapel.CurrentPage);
        if (page != chapel.CurrentPage) chapel.SetDisplayPage(page);

        SyncDescription(layout, desc, page, anim);

        try
        {
            DressPortrait(layout);

            var file = page == CrimsonChapel.PageChapel
                ? "crimson_chapel_chapel.png"
                : "crimson_chapel.png";
            var tex = PreloadManager.Cache.GetTexture2D(ImageRoot + file);
            if (tex != null) layout.SetPortrait(tex);
            else ModEntry.Logger.Error($"[Visual] 取不到立绘 {file}", 1);

            DressPortrait(layout);
            layout.SetTitle(TitleFor(page));

            var probe = PortraitField(layout);
            ModEntry.Logger.Info(
                $"[Visual] 立绘 rect={probe?.Size.ToString() ?? "-"} stretch={probe?.StretchMode} " +
                $"expand={probe?.ExpandMode} tex={probe?.Texture?.GetSize().ToString() ?? "-"}", 1);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Visual] 立绘/标题失败: " + ex.Message, 1);
        }

        try
        {
            ApplyTitle(layout, page);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Visual] 标题颜色失败: " + ex.Message, 1);
        }

        try
        {
            if (desc != null)
            {
                ApplyEffects(desc);
                ModEntry.Logger.Info(
                    $"[Visual] 花字已装 page={page} fx={desc.CustomEffects.Count}", 1);
            }
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Visual] 花字效果安装失败: " + ex.Message, 1);
        }
    }

    /// <summary>按正文里出现的词反推是哪一页（存档里的页号是不可信的）。</summary>
    private static string ResolvePage(string? text, string fallback)
    {
        if (string.IsNullOrEmpty(text)) return fallback;
        if (text.Contains("心跳")) return CrimsonChapel.PageHeart;
        if (text.Contains("转动")) return CrimsonChapel.PageClock;
        if (text.Contains("鲜血")) return CrimsonChapel.PageFang;
        if (text.Contains("松了口气")) return CrimsonChapel.PageLeave;
        if (text.Contains("骷髅") || text.Contains("教堂")) return CrimsonChapel.PageChapel;
        return fallback;
    }

    private static string DescriptionKey(string page)
    {
        switch (page)
        {
            case CrimsonChapel.PageChapel: return "CRIMSON_CHAPEL.pages.CHAPEL.description";
            case CrimsonChapel.PageLeave: return "CRIMSON_CHAPEL.pages.LEAVE.description";
            case CrimsonChapel.PageFang: return "CRIMSON_CHAPEL.pages.FANG.description";
            case CrimsonChapel.PageClock: return "CRIMSON_CHAPEL.pages.CLOCK.description";
            case CrimsonChapel.PageHeart: return "CRIMSON_CHAPEL.pages.HEART.description";
            default: return "CRIMSON_CHAPEL.pages.INITIAL.description";
        }
    }

    private static bool _syncingText;

    /// <summary>
    ///     把画面正文校正成定稿文字 —— **每页只做一次**（不靠字符串比较，
    ///     `RichTextLabel.Text` 在不同路径下拿到的未必是带标签的原串）。
    ///     事件中途退出时，结算页的描述会被存进存档；重新进游戏读到的就是当时的旧串，
    ///     新加的颜色/动效标签一条都不在里面 —— 表现出来就是「怀表、心脏那里没做」。
    /// </summary>
    private static void SyncDescription(NEventLayout layout, MegaRichTextLabel? desc, string page, TitleAnim anim)
    {
        if (desc == null || _syncingText) return;
        if (anim.SyncedPage == page) return;

        var want = Lookup(DescriptionKey(page), "");
        if (string.IsNullOrEmpty(want))
        {
            anim.SyncedPage = page;
            return;
        }

        var current = desc.Text ?? "";
        ModEntry.Logger.Info(
            $"[Visual] 正文 page={page} fx={desc.CustomEffects.Count} 当前={Head(current)}", 1);

        anim.SyncedPage = page;
        if (current == want) return;

        _syncingText = true;
        try
        {
            ModEntry.Logger.Info($"[Visual] 正文校正为定稿：{page}", 1);
            layout.SetDescription(want);
        }
        finally
        {
            _syncingText = false;
        }
    }

    private static string Head(string text)
    {
        var one = text.Replace("\n", " ");
        return one.Length <= 48 ? one : one.Substring(0, 48) + "…";
    }

    /// <summary>颜色 + 动效。淡入动画正在跑时先不抢 modulate，交给动画收尾。</summary>
    private static void ApplyTitle(NEventLayout layout, string page)
    {
        var title = TitleField(layout);
        if (title == null) return;

        var anim = AnimOf(layout);
        var fading = anim.Fade != null && anim.Fade.IsValid() && anim.Fade.IsRunning();

        if (!fading) SetTitleColor(title, TintFor(page));

        StopMotion(title, anim);

        if (page == CrimsonChapel.PageChapel) StartShake(title, anim);
        else if (page == CrimsonChapel.PageHeart) StartBeat(title, anim);

        if (page == CrimsonChapel.PageChapel)
        {
            if (!fading && anim.Settled) StartCycle(title, anim);
        }
        else
        {
            StopCycle(title, anim);
        }
    }

    /// <summary>接管 `AnimateIn`：原版流程照抄，唯一区别是标题终点色由我们给。</summary>
    internal static void AnimateInForUs(NEventLayout layout)
    {
        var anim = AnimOf(layout);
        anim.Settled = false;

        var desc = DescField(layout);
        var title = TitleField(layout);
        var shared = SharedField(layout);
        var fast = SaveManager.Instance.PrefsSave.FastMode == FastModeType.Fast;
        var page = PageOf(layout);
        var target = TintFor(page);

        if (shared != null) shared.Modulate = StsColors.transparentWhite;
        if (title != null) SetTitleColor(title, target);
        if (desc == null) return;

        desc.Modulate = StsColors.transparentWhite;

        anim.Fade?.Kill();
        var tween = layout.CreateTween().SetParallel();
        anim.Fade = tween;

        tween.TweenInterval(fast ? 0.2f : 0.5f);
        tween.Chain();
        if (title != null) tween.TweenProperty(title, "modulate", Colors.White, fast ? 0.25f : 0.5f);
        tween.TweenProperty(desc, "modulate", Colors.White, fast ? 0.5f : 1.0f).SetDelay(0.25f);
        tween.TweenProperty(desc, "visible_ratio", 1f, fast ? 0.5f : 1.0f).SetDelay(0.25f)
            .From(0f)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Sine);
        if (shared != null)
            tween.TweenProperty(shared, "modulate", Colors.White, fast ? 0.25f : 0.5f).SetDelay(0.25f);

        tween.Finished += () =>
        {
            try
            {
                anim.Settled = true;
                var t = TitleField(layout);
                if (t == null) return;
                var now = PageOf(layout);
                if (now == CrimsonChapel.PageChapel) StartCycle(t, anim);
                else
                {
                    StopCycle(t, anim);
                    SetTitleColor(t, TintFor(now));
                }
            }
            catch (Exception ex)
            {
                ModEntry.Logger.Warn("[Visual] 淡入收尾失败: " + ex.Message, 1);
            }
        };
    }

    /// <summary>
    ///     原版 15 个效果重装一遍。
    ///     （自定义 `RichTextEffect` 在模组程序集里不会被 Godot 回调 —— 实测装上去了但一次都没调用，
    ///     [rainbow] 这类自定义效果因此不可用，花字只用原版那 15 个。）
    /// </summary>
    private static void ApplyEffects(MegaRichTextLabel desc)
    {
        InstallEffects?.Invoke(desc, null);
    }


    /// <summary>
    ///     改标题颜色。
    ///     **不能用 `Modulate`** —— 那是乘法：底色乘上想要的色只会更暗更脏
    ///     （实测「停滞的时间」要蓝，乘完是深绿）。直接改 Label 的 font_color。
    /// </summary>
    private static void SetTitleColor(Label title, Color color)
    {
        title.AddThemeColorOverride("font_color", color);
    }

    private static void StopMotion(Label title, TitleAnim anim)
    {
        if (anim.Motion == null) return;
        anim.Motion.Kill();
        anim.Motion = null;
        anim.MotionKind = "";
        title.Position = anim.BasePos;
    }

    /// <summary>「抉择，抉择」：左右高频抖动。</summary>
    private static void StartShake(Label title, TitleAnim anim)
    {
        if (anim.Motion != null && anim.MotionKind == "shake") return;
        StopMotion(title, anim);

        anim.BasePos = title.Position;
        var tween = title.CreateTween();
        tween.SetLoops();
        tween.TweenProperty(title, "position", anim.BasePos + new Vector2(2.5f, 0f), 0.045);
        tween.TweenProperty(title, "position", anim.BasePos - new Vector2(2.5f, 0f), 0.045);
        anim.Motion = tween;
        anim.MotionKind = "shake";
    }

    /// <summary>「快，再快点」：浮动 + 心跳式双跳（上、回、上、回，停一下）。</summary>
    private static void StartBeat(Label title, TitleAnim anim)
    {
        if (anim.Motion != null && anim.MotionKind == "beat") return;
        StopMotion(title, anim);

        anim.BasePos = title.Position;
        var tween = title.CreateTween();
        tween.SetLoops();
        tween.TweenProperty(title, "position", anim.BasePos + new Vector2(0f, -7f), 0.10);
        tween.TweenProperty(title, "position", anim.BasePos, 0.10);
        tween.TweenProperty(title, "position", anim.BasePos + new Vector2(0f, -4f), 0.10);
        tween.TweenProperty(title, "position", anim.BasePos, 0.12);
        tween.TweenInterval(0.72);
        anim.Motion = tween;
        anim.MotionKind = "beat";
    }

    /// <summary>血色循环变色（主题色改不了 tween，只能按拍子回调换色）。</summary>
    private static void StartCycle(Label title, TitleAnim anim)
    {
        if (anim.Cycle != null) return;

        SetTitleColor(title, HotCycle[0]);
        var tween = title.CreateTween();
        tween.SetLoops();
        foreach (var color in HotCycle)
        {
            var c = color;
            tween.TweenCallback(Callable.From(() => SetTitleColor(title, c)));
            tween.TweenInterval(CycleStep);
        }

        anim.Cycle = tween;
    }

    private static void StopCycle(Label title, TitleAnim anim)
    {
        if (anim.Cycle == null) return;
        anim.Cycle.Kill();
        anim.Cycle = null;
    }

    /// <summary>
    ///     立绘刚设好时先挂上该页颜色 —— 这时正文还没来（ApplyPage 还没跑），
    ///     不能在这里调 ApplyPage：ApplyPage 内部会再调 SetPortrait，直接递归。
    /// </summary>
    internal static void PreTintTitle(NEventLayout layout)
    {
        if (!IsOurs(layout)) return;
        var title = TitleField(layout);
        if (title != null) SetTitleColor(title, TintFor(PageOf(layout)));
    }
}

/// <summary>描述更新（= 翻页）后刷新整页视觉。</summary>
[HarmonyPatch(typeof(NEventLayout), nameof(NEventLayout.SetDescription))]
internal static class EventPageVisualPatch
{
    [HarmonyPostfix]
    private static void Postfix(NEventLayout __instance)
    {
        try
        {
            EventVisuals.ApplyPage(__instance);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Visual] SetDescription 后刷新失败: " + ex.Message, 1);
        }
    }
}

/// <summary>
///     接管入场动画 —— 原版会把标题刷成白色，我们的颜色活不过那一步。
///     只接管我们自己的事件。
/// </summary>
[HarmonyPatch(typeof(NEventLayout), "AnimateIn")]
internal static class EventAnimateInPatch
{
    [HarmonyPrefix]
    private static bool Prefix(NEventLayout __instance)
    {
        try
        {
            if (!EventVisuals.IsOurs(__instance)) return true;
            EventVisuals.AnimateInForUs(__instance);
            return false;
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Visual] 接管 AnimateIn 失败: " + ex.Message, 1);
            return true;
        }
    }
}

/// <summary>
///     立绘一出现就得是对的位置。
///     只在 `SetDescription` 之后再摆，玩家会先看到原版居中版、再看到它跳过去 ——
///     观感就是「图片先缩小再放大」。所以：
///       · `_Ready`（节点进树）先摆一次
///       · `SetPortrait` 的 Prefix **在贴图赋上去之前**摆一次
///       · `SetPortrait` 的 Postfix 再兜一次 + 标题着色
/// </summary>
[HarmonyPatch(typeof(NEventLayout), nameof(NEventLayout.SetPortrait))]
internal static class EventPortraitFillPatch
{
    [HarmonyPrefix]
    private static void Prefix(NEventLayout __instance)
    {
        try
        {
            if (EventVisuals.IsOurs(__instance)) EventVisuals.DressPortrait(__instance);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Visual] 立绘预摆放失败: " + ex.Message, 1);
        }
    }

    [HarmonyPostfix]
    private static void Postfix(NEventLayout __instance)
    {
        try
        {
            if (EventVisuals.IsOurs(__instance)) EventVisuals.DressPortrait(__instance);
            EventVisuals.PreTintTitle(__instance);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Error("[Visual] SetPortrait 后处理失败: " + ex.Message, 1);
        }
    }
}

/// <summary>事件布局进树时先摆好立绘，别等第一帧再跳。</summary>
[HarmonyPatch(typeof(NEventLayout), "_Ready")]
internal static class EventLayoutReadyPatch
{
    [HarmonyPostfix]
    private static void Postfix(NEventLayout __instance)
    {
        try
        {
            if (EventVisuals.IsOurs(__instance)) EventVisuals.DressPortrait(__instance);
        }
        catch (Exception ex)
        {
            ModEntry.Logger.Warn("[Visual] 布局就绪时摆放立绘失败: " + ex.Message, 1);
        }
    }
}



