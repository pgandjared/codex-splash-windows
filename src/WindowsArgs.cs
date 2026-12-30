using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace CodexSplash
{
    internal static class WindowsArgs
    {
        // Follow the Windows argv escaping rules, including backslashes before the closing quote.
        internal static string Quote(string value)
        {
            if (value.Length > 0 && value.IndexOfAny(new[] {' ', '\t', '\n', '\r', '"'}) < 0) return value;
            StringBuilder result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') result.Append('\\', slashes + 1);
                result.Append('\\', slashes).Append(c);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        internal static bool IsBatch(string path)
        {
            string type = Path.GetExtension(path).ToLowerInvariant();
            return type == ".cmd" || type == ".bat";
        }
        internal static void CheckBatch(IEnumerable<string> values)
        {
            if (values.Any(a => a.IndexOfAny(new[] {'"', '%', '!', '&', '|', '<', '>', '^', '\r', '\n'}) >= 0))
                throw new InvalidDataException("批处理路径或参数含保留字符，请直接配置 CLI 的 .exe 路径。");
        }
    }
}
