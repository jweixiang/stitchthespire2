using MegaCrit.Sts2.Core.Localization;

namespace StitchtheSpire2.Core;

internal enum UiLanguage
{
    English,
    SimplifiedChinese,
    TraditionalChinese
}

/// <summary>
/// The handful of strings this mod draws itself. The mod deliberately does not
/// ship a pck/localization table: everything it adds is a label, a placeholder
/// or a status line, so a tiny three-language table is enough and stays
/// dependency-free. The game's own labels (the seed label, the screen title)
/// keep using the game's localization.
///
/// The language is read from <see cref="LocManager.Language"/> (three-letter
/// codes: eng, zhs, zht, ...). Any other language falls back to English.
/// </summary>
internal static class L10n
{
    public const string English = "eng";
    public const string SimplifiedChinese = "zhs";
    public const string TraditionalChinese = "zht";

    private static string? _override;

    /// <summary>Test hook: forces a language code without a live LocManager.</summary>
    internal static void SetLanguageOverrideForTest(string? language)
    {
        _override = language;
    }

    public static UiLanguage Language
    {
        get
        {
            string code = _override ?? ReadLanguageCode();
            return code switch
            {
                SimplifiedChinese => UiLanguage.SimplifiedChinese,
                TraditionalChinese => UiLanguage.TraditionalChinese,
                _ => UiLanguage.English
            };
        }
    }

    private static string ReadLanguageCode()
    {
        try
        {
            return LocManager.Instance?.Language ?? English;
        }
        catch
        {
            return English;
        }
    }

    private static string Pick(string english, string simplified, string traditional)
    {
        return Language switch
        {
            UiLanguage.SimplifiedChinese => simplified,
            UiLanguage.TraditionalChinese => traditional,
            _ => english
        };
    }

    /// <summary>The label in front of an act's seed field.</summary>
    public static string ActLabel(int act)
    {
        return act switch
        {
            0 => Pick("ACT1", "第1幕", "第1幕"),
            1 => Pick("ACT2", "第2幕", "第2幕"),
            _ => Pick("ACT3", "第3幕", "第3幕")
        };
    }

    /// <summary>Placeholder for an empty field.</summary>
    public static string Placeholder(int act)
    {
        return act == 0
            ? Pick("Random", "随机", "隨機")
            : Pick("Optional", "可选", "可選");
    }

    public static string ToggleHint(bool expanded)
    {
        return expanded
            ? Pick(
                "Hide the per-act seed box (vanilla Custom Run)",
                "收起每幕种子（恢复原版自定义模式）",
                "收起每幕種子（恢復原版自訂模式）")
            : Pick(
                "Show the per-act seed box",
                "展开每幕种子",
                "展開每幕種子");
    }

    /// <summary>
    /// Prefix for the banner body. The reason itself stays English because it
    /// names patches and reflected fields; it is what the log shows too.
    /// </summary>
    public static string DisabledReason =>
        Pick("Reason: {0}", "原因：{0}", "原因：{0}");

    public static string DisabledTitle =>
        Pick(
            "Stitch the Spire 2 is disabled",
            "Stitch the Spire 2 已停用",
            "Stitch the Spire 2 已停用");

    public static string StatusReplayUnavailable =>
        Pick(
            "Room replay is off for this run: only the map follows the per-act seeds. " +
            "Events, encounters, bosses and Ancients stay vanilla. See the log for details.",
            "本局的房间回放已停用：只有地图跟随每幕种子，事件、遭遇、首领和先古之民保持原版。" +
            "详情见日志。",
            "本局的房間回放已停用：只有地圖跟隨每幕種子，事件、遭遇、首領和先古之民保持原版。" +
            "詳情見日誌。");

    public static string StatusRecordRejected =>
        Pick(
            "The saved per-act run was not restored: {0}. Act 2/3 stay vanilla for this run.",
            "未能恢复上次的拼接记录：{0}。本局第 2/3 幕保持原版。",
            "未能恢復上次的拼接記錄：{0}。本局第 2/3 幕保持原版。");
}
