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

    public static string OptionsTitle => Pick("Settings", "设置", "設定");
    public static string BackToSeeds => Pick("Back", "返回", "返回");
    public static string StreamHeading => Pick("Random streams", "随机流", "隨機流");
    public static string ChangePolicy => Pick("Select to cycle through three modes.",
        "点击切换三种模式。", "點選切換三種模式。");

    public static string PolicyName(StreamPolicy policy) => policy switch
    {
        StreamPolicy.Reset => Pick("Reset each act", "每幕重置", "每幕重設"),
        StreamPolicy.Continue => Pick("Continue on same seed", "同种子延续", "同種子延續"),
        _ => Pick("Continue and restore", "延续并恢复", "延續並恢復")
    };

    public static string PolicyHint(StreamPolicy policy) => policy switch
    {
        StreamPolicy.Reset => Pick("Restart each stitched act’s streams, even if the seed stays the same.",
            "每次拼接都重置随机流，即使种子相同。", "每次拼接都重設隨機流，即使種子相同。"),
        StreamPolicy.Continue => Pick("Keep progress across acts until the seed changes. Then start fresh.",
            "相邻两幕种子相同就延续随机流，换种子则从头开始。", "相鄰兩幕種子相同就延續隨機流，換種子則從頭開始。"),
        _ => Pick("Keep progress on the same seed. Returning to the run seed restores its progress.",
            "同种子延续随机流。回到本局种子时，从离开时的进度继续。", "同種子延續隨機流。回到本局種子時，從離開時的進度繼續。")
    };

    public static string AncientOption(bool enabled) => enabled
        ? Pick("Avoid repeat Ancients · On", "避免先古之民重复 · 开", "避免先古之民重複 · 開")
        : Pick("Avoid repeat Ancients · Off", "避免先古之民重复 · 关", "避免先古之民重複 · 關");

    public static string AncientHint => Pick("If an Ancient appeared in an earlier act, choose another when possible.",
        "尽量选择之前各幕中未出现过的先古之民。",
        "盡量選擇之前各幕中未出現過的先古之民。");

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

    public static string Input(string? seed) =>
        Pick("Input  ", "输入　", "輸入　") + (seed switch
        {
            null => Pick("Unknown", "未知", "未知"),
            _ when string.IsNullOrWhiteSpace(seed) => Pick("Blank", "留空", "留空"),
            _ => seed
        });

    public static string RecordLabel(RecordNotice notice) => notice switch
    {
        RecordNotice.Missing => Pick("Record missing", "分幕记录缺失", "分幕記錄缺失"),
        RecordNotice.Corrupt => Pick("Unreadable record", "分幕记录损坏", "分幕記錄損壞"),
        RecordNotice.UnexpectedAct => Pick("Unexpected act", "幕次异常", "幕次異常"),
        RecordNotice.Mismatch => Pick("Save mismatch", "分幕记录不匹配", "分幕記錄不符"),
        RecordNotice.Incompatible => Pick("Wrong version", "记录版本不兼容", "記錄版本不相容"),
        RecordNotice.RestoreFailed => Pick("Restore failed", "恢复失败", "恢復失敗"),
        RecordNotice.WriteFailed => Pick("Save error", "分幕写入失败", "分幕寫入失敗"),
        RecordNotice.Busy => Pick("Record in use", "分幕记录被占用", "分幕記錄被佔用"),
        RecordNotice.RecoveredMissing => Pick("Missing · recovered", "记录缺失·已恢复", "記錄缺失·已恢復"),
        RecordNotice.RecoveredCorrupt => Pick("Damaged · recovered", "记录损坏·已恢复", "記錄損壞·已恢復"),
        _ => ""
    };

    public static string RecordMessage(RecordNotice notice) => notice switch
    {
        RecordNotice.None => "",
        RecordNotice.Busy => Pick(
            "The seed record is locked. Close the other program and reload the save to resume stitching.",
            "其他程序正在占用分幕记录。请解除占用后重新读档，恢复拼接。",
            "其他程式正在佔用分幕記錄。請解除佔用後重新讀檔，恢復拼接。"),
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
