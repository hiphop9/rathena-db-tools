using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    /// <summary>packageitem.lub 의 구성품 한 줄.</summary>
    public sealed class PackageEntry
    {
        public int Id;
        public int Prob;      // → rAthena Rate
        public int Group;     // → rAthena SubGroup
        public string Name = "";
    }

    /// <summary>
    /// probabilityinfo/packageitem.lub 파서.
    ///
    /// 구조:
    ///   tbl = {
    ///     [상자아이템ID] = {
    ///       { id = 6636, prob = 100, name = "힘의스톤(상단)", group = 1 },
    ///       ...
    ///     },
    ///   }
    ///
    /// 상자 설명문을 파싱해서 구성품을 추측할 필요가 없어진다. 확률(prob)과
    /// 서브그룹(group)까지 그대로 들어 있어 item_group_db.yml 을 정확히 만들 수 있다.
    /// </summary>
    public static class PackageItem
    {
        private static readonly Regex ReBox = new Regex(@"^\s*\[(\d+)\]\s*=\s*\{", RegexOptions.Multiline | RegexOptions.Compiled);

        public static Dictionary<int, List<PackageEntry>> Parse(string path)
        {
            string text = LuaItemInfo.ReadSource(path);
            var result = new Dictionary<int, List<PackageEntry>>();

            foreach (Match m in ReBox.Matches(text))
            {
                int boxId;
                if (!int.TryParse(m.Groups[1].Value, out boxId)) continue;

                int open = text.IndexOf('{', m.Index);
                if (open < 0) continue;
                int close = MatchBrace(text, open);
                if (close < 0) continue;

                string body = text.Substring(open, close - open + 1);
                var list = new List<PackageEntry>();

                foreach (Match e in Regex.Matches(body, @"\{([^{}]*)\}"))
                {
                    string inner = e.Groups[1].Value;
                    int id = ReadInt(inner, "id", -1);
                    if (id < 0) continue;
                    list.Add(new PackageEntry
                    {
                        Id = id,
                        Prob = ReadInt(inner, "prob", 0),
                        Group = ReadInt(inner, "group", 1),
                        Name = ReadStr(inner, "name"),
                    });
                }

                if (list.Count > 0) result[boxId] = list;
            }
            return result;
        }

        private static int MatchBrace(string s, int open)
        {
            int depth = 0;
            bool inStr = false;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) return i; }
            }
            return -1;
        }

        private static int ReadInt(string s, string key, int def)
        {
            var m = Regex.Match(s, @"\b" + key + @"\s*=\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : def;
        }

        private static string ReadStr(string s, string key)
        {
            var m = Regex.Match(s, @"\b" + key + @"\s*=\s*""((?:[^""\\]|\\.)*)""");
            return m.Success ? LuaItemInfo.StripColor(m.Groups[1].Value) : "";
        }
    }
}
