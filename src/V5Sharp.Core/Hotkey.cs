using System.Globalization;

namespace V5Sharp.Core;

/// <summary>
/// 全局快捷键文本解析/格式化（如 "Ctrl+Alt+R"）。
/// 规则与参考实现一致：快捷键至少要包含 Ctrl、Alt、Win 之一；
/// 主键支持字母 A-Z、数字 0-9、F1-F12。
/// </summary>
public static class HotkeyParser
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;

    public static bool TryParse(string? text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control": modifiers |= MOD_CONTROL; break;
                case "alt": modifiers |= MOD_ALT; break;
                case "shift": modifiers |= MOD_SHIFT; break;
                case "win":
                case "meta":
                case "super": modifiers |= MOD_WIN; break;
                default: return false;
            }
        }

        // 至少要有一个"系统级"修饰键：单 Shift 或单键不作为全局快捷键
        if ((modifiers & (MOD_CONTROL | MOD_ALT | MOD_WIN)) == 0) return false;

        string key = parts[^1].ToUpperInvariant();
        if (key.Length == 1)
        {
            char c = key[0];
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                vk = c;
                return true;
            }
            return false;
        }
        if (key.Length is 2 or 3 && key[0] == 'F')
        {
            if (!int.TryParse(key[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return false;
            if (n < 1 || n > 12) return false;
            vk = (uint)(0x70 + n - 1);
            return true;
        }
        return false;
    }

    public static string Format(uint modifiers, uint vk)
    {
        if (vk == 0) return "";
        var parts = new List<string>();
        if ((modifiers & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((modifiers & MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & MOD_SHIFT) != 0) parts.Add("Shift");
        if ((modifiers & MOD_WIN) != 0) parts.Add("Win");

        string key;
        if (vk >= 'A' && vk <= 'Z') key = ((char)vk).ToString();
        else if (vk >= '0' && vk <= '9') key = ((char)vk).ToString();
        else if (vk >= 0x70 && vk <= 0x7B) key = "F" + (vk - 0x70 + 1);
        else return "";

        parts.Add(key);
        return string.Join("+", parts);
    }

    /// <summary>规范化文本：合法返回标准写法（如 ctrl+alt+r → Ctrl+Alt+R），非法返回空串</summary>
    public static string Normalize(string? text) =>
        TryParse(text, out uint mods, out uint vk) ? Format(mods, vk) : "";

    /// <summary>把程序化拿到的按键表示成快捷键文本；不合法返回空串</summary>
    public static string Compose(bool ctrl, bool alt, bool shift, bool win, int virtualKey)
    {
        uint mods = 0;
        if (ctrl) mods |= MOD_CONTROL;
        if (alt) mods |= MOD_ALT;
        if (shift) mods |= MOD_SHIFT;
        if (win) mods |= MOD_WIN;
        if ((mods & (MOD_CONTROL | MOD_ALT | MOD_WIN)) == 0) return "";
        return Format(mods, (uint)virtualKey);
    }
}
