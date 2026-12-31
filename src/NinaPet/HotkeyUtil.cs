using System;
using System.Text;
using System.Windows.Input;

namespace NinaPet
{
    internal static class HotkeyUtil
    {
        public const string DefaultSummonHotkey = "Ctrl+Alt+P";

        public static bool TryParse(string text, out uint modifiers, out uint virtualKey, out string normalized)
        {
            modifiers = 0;
            virtualKey = 0;
            normalized = "";
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] parts = text.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;
            string keyToken = parts[parts.Length - 1].Trim();
            if (keyToken.Length == 0) return false;

            bool ctrl = false, alt = false, shift = false, win = false;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string token = parts[i].Trim().ToLowerInvariant();
                if (token == "ctrl" || token == "control")
                {
                    if (ctrl) return false;
                    ctrl = true;
                    modifiers |= 0x0002;
                }
                else if (token == "alt")
                {
                    if (alt) return false;
                    alt = true;
                    modifiers |= 0x0001;
                }
                else if (token == "shift")
                {
                    if (shift) return false;
                    shift = true;
                    modifiers |= 0x0004;
                }
                else if (token == "win" || token == "windows")
                {
                    if (win) return false;
                    win = true;
                    modifiers |= 0x0008;
                }
                else
                {
                    return false;
                }
            }
            if (!ctrl && !alt && !shift && !win) return false;

            Key key;
            if (!TryParseKey(keyToken, out key)) return false;
            int vk = KeyInterop.VirtualKeyFromKey(key);
            if (vk <= 0) return false;
            virtualKey = (uint)vk;

            var sb = new StringBuilder();
            if (ctrl) sb.Append("Ctrl+");
            if (alt) sb.Append("Alt+");
            if (shift) sb.Append("Shift+");
            if (win) sb.Append("Win+");
            sb.Append(DisplayKey(key, keyToken));
            normalized = sb.ToString();
            return true;
        }

        private static bool TryParseKey(string token, out Key key)
        {
            key = Key.None;
            if (token.Length == 1 && token[0] >= '0' && token[0] <= '9')
            {
                key = (Key)((int)Key.D0 + (token[0] - '0'));
                return true;
            }
            try
            {
                key = (Key)Enum.Parse(typeof(Key), token, true);
                return key != Key.None;
            }
            catch
            {
                return false;
            }
        }

        private static string DisplayKey(Key key, string originalToken)
        {
            if ((int)key >= (int)Key.D0 && (int)key <= (int)Key.D9)
                return ((char)('0' + ((int)key - (int)Key.D0))).ToString();
            if ((int)key >= (int)Key.A && (int)key <= (int)Key.Z)
                return ((char)('A' + ((int)key - (int)Key.A))).ToString();
            try
            {
                return key.ToString().ToUpperInvariant();
            }
            catch
            {
                return originalToken.ToUpperInvariant();
            }
        }
    }
}
