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

    public static string Outcome(ActOutcome result) => result switch
    {
        ActOutcome.Full => Pick("Full", "完整拼接", "完整拼接"),
        ActOutcome.MapOnly => Pick("Map only", "仅地图", "僅地圖"),
        ActOutcome.RelicFallback => Pick("Relic fallback", "遗物降级", "遺物降級"),
        ActOutcome.MapOnlyRelicFallback => Pick("Map + old queue", "仅地图·遗物降级", "僅地圖·遺物降級"),
        ActOutcome.RestoreFailed => Pick("RNG error", "随机流恢复失败", "隨機流恢復失敗"),
        ActOutcome.LegacyStitched => Pick("Rooms switched", "房间已切换", "房間已切換"),
        ActOutcome.RunSeed => Pick("Run seed", "本局种子", "本局種子"),
        _ => Pick("Unplayed", "未进入", "未進入")
    };

    public static string LaterMapsOnly =>
        Pick("Later maps only", "后续仅地图", "後續僅地圖");

    public static string Input(string? seed) =>
        Pick("Input  ", "输入　", "輸入　") + (seed switch
        {
            null => Pick("Unknown", "未知", "未知"),
            "" => Pick("Blank", "留空", "留空"),
            _ => seed
        });

    public static string RecordLabel(RecordNotice notice) => notice switch
    {
        RecordNotice.Missing => Pick("Record missing", "分幕记录缺失", "分幕記錄缺失"),
        RecordNotice.Corrupt => Pick("Unreadable record", "分幕记录损坏", "分幕記錄損壞"),
        RecordNotice.Mismatch => Pick("Save mismatch", "分幕记录不匹配", "分幕記錄不符"),
        RecordNotice.Incompatible => Pick("Wrong version", "记录版本不兼容", "記錄版本不相容"),
        RecordNotice.RestoreFailed => Pick("Restore failed", "恢复失败", "恢復失敗"),
        RecordNotice.WriteFailed => Pick("Save error", "分幕写入失败", "分幕寫入失敗"),
        RecordNotice.RecoveredMissing => Pick("Missing · recovered", "记录缺失·已恢复", "記錄缺失·已恢復"),
        RecordNotice.RecoveredCorrupt => Pick("Damaged · recovered", "记录损坏·已恢复", "記錄損壞·已恢復"),
        _ => ""
    };

    public static string RecordMessage(RecordNotice notice) => notice switch
    {
        RecordNotice.None => "",
        RecordNotice.WriteFailed => Pick(
            "Could not save the per-act record or backup. Continue may lose the seeds.",
            "分幕记录或备份写入失败。继续游戏时可能无法恢复种子。",
            "分幕記錄或備份寫入失敗。繼續遊戲時可能無法恢復種子。"),
        RecordNotice.RecoveredMissing or RecordNotice.RecoveredCorrupt =>
            RecordLabel(notice) + Pick(" from the matching backup.", "（已使用匹配的备份）", "（已使用相符的備份）"),
        _ => RecordLabel(notice) + Pick(
            ". Stitching stopped. Saved rooms and RNG streams may use different seeds. Check the log.",
            "。拼接已停止，存档中的房间和随机流可能来自不同种子。详情见日志。",
            "。拼接已停止，存檔中的房間和隨機流可能來自不同種子。詳情見日誌。")
    };
}
