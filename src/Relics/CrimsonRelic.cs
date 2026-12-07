using MegaCrit.Sts2.Core.Models;

namespace CrimsonRelics.Relics;

/// <summary>
///     本模组三件事件遗物的共同基类。
///
/// ## 路径必须写在模组自己的目录下
///     游戏要求的约定是：pck 把 `CrimsonRelics/` 映射到 `res://CrimsonRelics/`
///     （见 `ModManager.cs` 里本地化那条 `res://{manifest.id}/localization/...`）。
///     原版默认路径是 `res://images/relics/&lt;entry&gt;.png` —— 那是**游戏自己的**命名空间，
///     模组往那里写等于挤占别人的目录，也不符合约定。
///     所以这里把三个图标路径全部指到 `res://CrimsonRelics/images/relics/`：
///       · <c>PackedIconPath</c>：小图标（遗物栏/背包）。默认是图集 `.tres`，
///         模组 id 不在固定图集里，必然取不到，必须覆写；
///       · <c>PackedIconOutlinePath</c>：选中描边，同样指到同一张图；
///       · <c>BigIconPath</c>：大图标（查看遗物时的立绘），默认 `res://images/relics/...` 也要改。
/// </summary>
public abstract class CrimsonRelic : RelicModel
{
    internal const string ImageRoot = "res://CrimsonRelics/images/relics/";

    public override bool IsAllowedInShops => false;

    private string Entry => Id.Entry.ToLowerInvariant();

    /// <summary>
    ///     小图标（遗物栏 / 背包 / 悬浮提示）。原版这个位置是图集里约 **80px 的紧贴内容框**，
    ///     直接拿 256px 竖版图去填就会被容器裁掉两块。所以单独出一张 80×80 的版本：
    ///     内容等比装进方框、四周留透明，不裁任何东西。
    /// </summary>
    public override string PackedIconPath => ImageRoot + Entry + "_small.png";

    protected override string PackedIconOutlinePath => PackedIconPath;

    /// <summary>大图标（查看遗物详情）。256×256，同样等比装入、不裁切。</summary>
    protected override string BigIconPath => ImageRoot + Entry + ".png";
}
