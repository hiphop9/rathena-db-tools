using System.Text;
using System.Text.RegularExpressions;
using GRF.FileFormats.LubFormat;

namespace CostumeDbGenerator
{
    /// <summary>itemInfo*.lua / .lub 한 항목.</summary>
    public sealed class LuaItem
    {
        public int Id;
        public string DisplayName = "";
        public string ResourceName = "";
        public List<string> Description = new List<string>();
        public int SlotCount;
        public int ClassNum;
        public bool Costume;

        /// <summary>설명문을 한 줄로 이은 것 (컬러코드 제거됨).</summary>
        public string DescJoined => string.Join(" | ", Description);
    }

    /// <summary>
    /// itemInfo lua 파서.
    /// 클라이언트 itemInfo 는 CP949(EUC-KR) 로 저장되므로 기본 인코딩을 949 로 잡는다.
    /// </summary>
    public static class LuaItemInfo
    {
        private static readonly Regex ReColor = new Regex(@"\^[0-9a-fA-F]{6}", RegexOptions.Compiled);
        private static readonly Regex ReEntry = new Regex(@"\[(\d+)\]\s*=\s*\{", RegexOptions.Compiled);

        public static Encoding Cp949 => Encoding.GetEncoding(949);

        public static string StripColor(string s) => ReColor.Replace(s, "");

        /// <summary>
        /// .lua 는 CP949 평문으로, .lub(Lua 5.1 바이트코드)는 GRF.dll 로 디컴파일해서 읽는다.
        /// </summary>
        public static string ReadSource(string path)
        {
            var hdr = new byte[4];
            using (var fs = File.OpenRead(path))
            {
                if (fs.Read(hdr, 0, 4) < 4) return "";
            }

            // Lua 5.1 바이트코드 매직: 0x1B 'L' 'u' 'a'
            if (hdr[0] == 0x1B && hdr[1] == 'L' && hdr[2] == 'u' && hdr[3] == 'a')
            {
                var lub = new Lub(path);
                string src = lub.Decompile();
                if (string.IsNullOrEmpty(src))
                    throw new Exception($"'{Path.GetFileName(path)}' 디컴파일 결과가 비어 있습니다.");
                return src;
            }
            return File.ReadAllText(path, Cp949);
        }

        public static Dictionary<int, LuaItem> Parse(string path)
        {
            string text = ReadSource(path);
            var result = new Dictionary<int, LuaItem>();

            foreach (Match m in ReEntry.Matches(text))
            {
                int id;
                if (!int.TryParse(m.Groups[1].Value, out id)) continue;

                int open = m.Index + m.Length - 1;      // '{' 위치
                int close = MatchBrace(text, open);
                if (close < 0) continue;

                string body = text.Substring(open, close - open + 1);
                var item = new LuaItem { Id = id };

                item.DisplayName  = StripColor(ReadString(body, "identifiedDisplayName")  ?? "").Trim();
                item.ResourceName = StripColor(ReadString(body, "identifiedResourceName") ?? "").Trim();
                item.SlotCount    = ReadInt(body, "slotCount");
                item.ClassNum     = ReadInt(body, "ClassNum");
                item.Costume      = Regex.IsMatch(body, @"costume\s*=\s*true");
                item.Description  = ReadStringList(body, "identifiedDescriptionName");

                // 같은 ID 가 여러 번 나오면 마지막 정의가 이긴다 (lua 테이블 동작과 동일)
                result[id] = item;
            }

            return result;
        }

        /// <summary>문자열 리터럴을 건너뛰면서 짝이 맞는 '}' 를 찾는다.</summary>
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
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        // "identifiedDisplayName" 은 "unidentifiedDisplayName" 안에 통째로 들어있다.
        // 그냥 찾으면 미감정 쪽이 먼저 걸려서 엉뚱한 값을 읽는다. (?<!un) 으로 막는다.
        private static string Key(string key) => @"(?<!un)" + Regex.Escape(key);

        private static string? ReadString(string body, string key)
        {
            var m = Regex.Match(body, Key(key) + @"\s*=\s*""((?:[^""\\]|\\.)*)""");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static int ReadInt(string body, string key)
        {
            var m = Regex.Match(body, Key(key) + @"\s*=\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        private static List<string> ReadStringList(string body, string key)
        {
            var list = new List<string>();
            var mk = Regex.Match(body, Key(key));
            if (!mk.Success) return list;
            int open = body.IndexOf('{', mk.Index);
            if (open < 0) return list;
            int close = MatchBrace(body, open);
            if (close < 0) return list;

            string inner = body.Substring(open, close - open + 1);
            foreach (Match m in Regex.Matches(inner, @"""((?:[^""\\]|\\.)*)"""))
                list.Add(StripColor(m.Groups[1].Value));
            return list;
        }
    }
}
