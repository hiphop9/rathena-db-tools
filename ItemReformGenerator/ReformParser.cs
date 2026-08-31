using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemReformGenerator
{
    /// <summary>itemreformsystem.lub 의 ReformInfo 한 줄.</summary>
    public sealed class ReformEntry
    {
        public string BaseItem = "";
        public string ResultItem = "";
        public int NeedRefineMin, NeedRefineMax, NeedOptionNumMin, ChangeRefineValue;
        public bool IsEmptySocket, PreserveSocketItem, PreserveGrade;
        public string RandomOptionCode = "";
        public readonly List<KeyValuePair<string, int>> Material = new List<KeyValuePair<string, int>>();
    }

    /// <summary>
    /// itemreformsystem.lub / itemdbnametbl.lub 파서.
    ///
    ///   ReformItemList = { ["리폼권이름"] = { 1, 2, 3 } }   ← 리폼권 → 레시피 번호들
    ///   ReformInfo     = { [1] = { BaseItem = "...", ... } } ← 레시피 본문
    ///   ItemDBNameTbl  = { C힐윈드_마스크 = 20300 }          ← 클라 내부이름 → 아이템ID
    ///
    /// 클라이언트는 아이템을 AegisName 이 아니라 "내부 이름 문자열" 로 참조하므로
    /// ItemDBNameTbl 을 거쳐 ID 로 바꾼 뒤, 서버 item_db 에서 AegisName 을 찾아야 한다.
    /// </summary>
    public static class ReformParser
    {
        public static Dictionary<string, int> ParseNameTable(string path)
        {
            string t = LuaItemInfo.ReadSource(path);
            var map = new Dictionary<string, int>(StringComparer.Ordinal);

            int at = t.IndexOf("ItemDBNameTbl", StringComparison.Ordinal);
            if (at < 0) return map;
            int open = t.IndexOf('{', at);
            int close = MatchBrace(t, open);
            if (close < 0) return map;

            foreach (Match m in Regex.Matches(t.Substring(open, close - open + 1),
                                              @"([^\s=,{}]+)\s*=\s*(\d+)"))
                map[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            return map;
        }

        public static void ParseReform(string path,
                                       out Dictionary<int, ReformEntry> info,
                                       out List<KeyValuePair<string, List<int>>> lists)
        {
            string t = LuaItemInfo.ReadSource(path);
            info = new Dictionary<int, ReformEntry>();
            lists = new List<KeyValuePair<string, List<int>>>();

            // ── ReformInfo ────────────────────────────────────────────────
            int at = IndexOfTable(t, "ReformInfo");
            if (at >= 0)
            {
                int open = t.IndexOf('{', at);
                int close = MatchBrace(t, open);
                string body = t.Substring(open, close - open + 1);

                foreach (Match m in Regex.Matches(body, @"\[(\d+)\]\s*=\s*\{", RegexOptions.None))
                {
                    int id = int.Parse(m.Groups[1].Value);
                    int o = body.IndexOf('{', m.Index + m.Length - 1);
                    int c = MatchBrace(body, o);
                    if (c < 0) continue;
                    info[id] = ParseEntry(body.Substring(o, c - o + 1));
                }
            }

            // ── ReformItemList ────────────────────────────────────────────
            at = IndexOfTable(t, "ReformItemList");
            if (at >= 0)
            {
                int open = t.IndexOf('{', at);
                int close = MatchBrace(t, open);
                string body = t.Substring(open + 1, close - open - 1);

                foreach (Match m in Regex.Matches(body, @"\[""([^""]+)""\]\s*=\s*\{"))
                {
                    int o = body.IndexOf('{', m.Index + m.Length - 1);
                    int c = MatchBrace(body, o);
                    if (c < 0) continue;
                    var nums = Regex.Matches(body.Substring(o, c - o + 1), @"\d+")
                                    .Cast<Match>().Select(x => int.Parse(x.Value)).ToList();
                    lists.Add(new KeyValuePair<string, List<int>>(m.Groups[1].Value, nums));
                }
            }
        }

        private static ReformEntry ParseEntry(string b)
        {
            var e = new ReformEntry();
            e.BaseItem   = Str(b, "BaseItem");
            e.ResultItem = Str(b, "ResultItem");
            e.NeedRefineMin      = Num(b, "NeedRefineMin");
            e.NeedRefineMax      = Num(b, "NeedRefineMax");
            e.NeedOptionNumMin   = Num(b, "NeedOptionNumMin");
            e.ChangeRefineValue  = Num(b, "ChangeRefineValue");
            e.IsEmptySocket      = Bool(b, "IsEmptySocket");
            e.PreserveSocketItem = Bool(b, "PreserveSocketItem");
            e.PreserveGrade      = Bool(b, "PreserveGrade");
            e.RandomOptionCode   = Str(b, "RandomOptionCode");

            var m = Regex.Match(b, @"Material\s*=\s*\{");
            if (m.Success)
            {
                int o = b.IndexOf('{', m.Index + m.Length - 1);
                int c = MatchBrace(b, o);
                if (c > o)
                    foreach (Match mm in Regex.Matches(b.Substring(o, c - o + 1), @"([^\s=,{}]+)\s*=\s*(\d+)"))
                        e.Material.Add(new KeyValuePair<string, int>(mm.Groups[1].Value, int.Parse(mm.Groups[2].Value)));
            }
            return e;
        }

        /// <summary>최상위 "NAME = {" 위치. 다른 테이블 안의 같은 이름은 건너뛴다.</summary>
        private static int IndexOfTable(string t, string name)
        {
            var m = Regex.Match(t, @"^" + Regex.Escape(name) + @"\s*=\s*\{", RegexOptions.Multiline);
            return m.Success ? m.Index : -1;
        }

        private static string Str(string b, string key)
        {
            var m = Regex.Match(b, Regex.Escape(key) + @"\s*=\s*""((?:[^""\\]|\\.)*)""");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static int Num(string b, string key)
        {
            var m = Regex.Match(b, Regex.Escape(key) + @"\s*=\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        private static bool Bool(string b, string key)
        {
            var m = Regex.Match(b, Regex.Escape(key) + @"\s*=\s*(true|false)");
            return m.Success && m.Groups[1].Value == "true";
        }

        private static int MatchBrace(string s, int open)
        {
            if (open < 0 || open >= s.Length || s[open] != '{') return -1;
            int depth = 0; bool inStr = false;
            for (int i = open; i < s.Length; i++)
            {
                char ch = s[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') depth++;
                else if (ch == '}') { depth--; if (depth == 0) return i; }
            }
            return -1;
        }
    }
}
