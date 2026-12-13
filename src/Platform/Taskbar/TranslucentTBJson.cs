using System;
using System.Text.RegularExpressions;
using TaskbarStyleSpec = GlassDesk.ThemeEngine.TaskbarStyleSpec;

namespace GlassDesk
{
    internal static class TranslucentTBJson
    {
        private static int FindMatchingBrace(string s, int openBraceIdx)
        {
            int depth = 0;
            bool inStr = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            for (int i = openBraceIdx; i < s.Length; i++)
            {
                char ch = s[i];
                char next = (i + 1 < s.Length) ? s[i + 1] : '\0';
                if (inLineComment)
                {
                    if (ch == '\n' || ch == '\r') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (ch == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inStr)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (ch == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') depth++;
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        private static string ReplaceTopLevelJsonProp(string blockBody, string propName, string valuePattern, string replacementValue)
        {
            // Only replace property at direct brace depth == 0 inside blockBody (never touches nested "rules": { ... })
            int depth = 0;
            bool inStr = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            string token = "\"" + propName + "\"";

            for (int i = 0; i < blockBody.Length; i++)
            {
                char ch = blockBody[i];
                char next = (i + 1 < blockBody.Length) ? blockBody[i + 1] : '\0';
                if (inLineComment)
                {
                    if (ch == '\n' || ch == '\r') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (ch == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inStr)
                {
                    if (ch == '\\') { i++; continue; }
                    if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (ch == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (ch == '{' || ch == '[') { depth++; continue; }
                if (ch == '}' || ch == ']') { depth--; continue; }

                if (ch == '"' && depth == 0 &&
                    i + token.Length <= blockBody.Length &&
                    string.Compare(blockBody, i, token, 0, token.Length, StringComparison.Ordinal) == 0)
                {
                    int colon = i + token.Length;
                    while (colon < blockBody.Length && char.IsWhiteSpace(blockBody[colon])) colon++;
                    if (colon < blockBody.Length && blockBody[colon] == ':')
                    {
                        int valStart = colon + 1;
                        while (valStart < blockBody.Length && char.IsWhiteSpace(blockBody[valStart])) valStart++;
                        Match vm = Regex.Match(blockBody.Substring(valStart), "^(?:" + valuePattern + ")");
                        if (vm.Success)
                        {
                            return blockBody.Substring(0, valStart) + replacementValue + blockBody.Substring(valStart + vm.Length);
                        }
                    }
                }
                if (ch == '"') inStr = true;
            }
            return blockBody;
        }

        private static bool IsBlockTopLevelEnabledTrue(string blockBody)
        {
            string probe = ReplaceTopLevelJsonProp(blockBody, "enabled", @"true", "__ENABLED_TRUE__");
            return !string.Equals(probe, blockBody, StringComparison.Ordinal);
        }

        private static string PatchTtbAppearanceBlock(string content, string blockName, TaskbarStyleSpec spec, bool onlyIfEnabled)
        {
            Match m = Regex.Match(content, "\"" + Regex.Escape(blockName) + "\"\\s*:\\s*\\{");
            if (!m.Success) return content;

            int openIdx = m.Index + m.Length - 1;
            int closeIdx = FindMatchingBrace(content, openIdx);
            if (closeIdx <= openIdx) return content;

            string inner = content.Substring(openIdx + 1, closeIdx - openIdx - 1);
            if (onlyIfEnabled && !IsBlockTopLevelEnabledTrue(inner))
            {
                return content;
            }

            string updated = inner;
            updated = ReplaceTopLevelJsonProp(updated, "accent", @"""[a-zA-Z_]+""", "\"" + spec.TtbAccent + "\"");
            updated = ReplaceTopLevelJsonProp(updated, "color", @"""#[0-9A-Fa-f]{3,8}""", "\"" + spec.TtbColor + "\"");
            updated = ReplaceTopLevelJsonProp(updated, "show_line", @"true|false", spec.TtbShowLine ? "true" : "false");
            updated = ReplaceTopLevelJsonProp(
                updated,
                "blur_radius",
                @"[0-9]+(?:\.[0-9]+)?",
                spec.TtbBlurRadius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));

            if (string.Equals(updated, inner, StringComparison.Ordinal)) return content;
            return content.Substring(0, openIdx + 1) + updated + content.Substring(closeIdx);
        }

        internal static string Patch(string content, TaskbarStyleSpec spec)
        {
            if (string.IsNullOrEmpty(content) || spec == null) return content;
            string updated = content;
            updated = PatchTtbAppearanceBlock(updated, "desktop_appearance", spec, false);
            updated = PatchTtbAppearanceBlock(updated, "visible_window_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "maximized_window_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "start_opened_appearance", spec, true);
            updated = PatchTtbAppearanceBlock(updated, "search_opened_appearance", spec, true);
            return updated;
        }
    }
}
