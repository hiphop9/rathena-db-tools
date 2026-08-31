using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GRF.FileFormats.LubFormat;

namespace RuneDbGenerator
{
    // ─────────────────────────────────────────────────────────────────────
    // 아이템 리스트 항목
    // ─────────────────────────────────────────────────────────────────────
    public record ItemEntry(int ItemId, int Amount);

    // ─────────────────────────────────────────────────────────────────────
    // 세트 정보
    // ─────────────────────────────────────────────────────────────────────
    public class SetInfo
    {
        public string  Res         { get; set; } = "";
        public int?    Active      { get; set; }
        public List<int> SlotList      { get; set; } = new();
        public List<int> UpgradeList   { get; set; } = new();
        public int?    Pct         { get; set; }
        public int?    PctFail     { get; set; }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 룬 조각 정보
    // ─────────────────────────────────────────────────────────────────────
    public class RuneInfo
    {
        public string Res    { get; set; } = "";
        public int?   Active { get; set; }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 파서 메인 클래스
    // ─────────────────────────────────────────────────────────────────────
    public class LuaParser
    {
        public Dictionary<string, int>              TagTable   { get; } = new();
        public Dictionary<string, int>              SetIdTable { get; } = new();
        public Dictionary<string, int>              RuneIdTable{ get; } = new();
        public Dictionary<int, string>              RTag       { get; } = new();
        public Dictionary<int, string>              RSetId     { get; } = new();
        public Dictionary<int, string>              RRuneId    { get; } = new();
        public Dictionary<int, List<int>>           GradeTable     { get; } = new();
        public Dictionary<int, List<int>>           GradeTableFail { get; } = new();
        public Dictionary<int, Dictionary<int, SetInfo>>  SetInfo  { get; } = new();
        public Dictionary<int, Dictionary<int, List<int>>> Rewards { get; } = new();
        public Dictionary<int, List<ItemEntry>>     ItemList   { get; } = new();
        public Dictionary<int, Dictionary<int, RuneInfo>>  RuneInfo { get; } = new();
        public Dictionary<int, string>              ItemMap    { get; } = new();

        // ── 파싱 진입점 ──────────────────────────────────────────────────
        public void ParseAll(string luaDir, string dbDir, Action<string> log)
        {
            log("runesystemid.lub 파싱 중...");
            ParseIdTables(Path.Combine(luaDir, "runesystemid.lub"));
            log($"  태그={TagTable.Count}  세트={SetIdTable.Count}  룬={RuneIdTable.Count}");

            log("runeset_info.lub 파싱 중...");
            ParseRunesetInfo(Path.Combine(luaDir, "runeset_info.lub"));
            int totalSets = 0;
            foreach (var v in SetInfo.Values) totalSets += v.Count;
            log($"  세트 합계={totalSets}  GradeTable 타입={GradeTable.Count}");

            log("runeset_reward.lub 파싱 중...");
            ParseRewards(Path.Combine(luaDir, "runeset_reward.lub"));

            log("runeSystem_table.lub 파싱 중...");
            ParseItemList(Path.Combine(luaDir, "runeSystem_table.lub"));
            log($"  아이템 리스트 항목={ItemList.Count}");

            log("rune_info.lub 파싱 중...");
            ParseRuneInfo(Path.Combine(luaDir, "rune_info.lub"));
            int totalRunes = 0;
            foreach (var v in RuneInfo.Values) totalRunes += v.Count;
            log($"  룬 조각 합계={totalRunes}");

            log("item_db 에서 아이템 ID 맵 구성 중...");
            BuildItemMap(dbDir);
            int dbCount = ItemMap.Count;
            log($"  item_db 아이템 수={dbCount}");

            log("itemInfo_true.lub 에서 신규 아이템 이름 보완 중...");
            BuildItemMapFromLua(luaDir);
            log($"  lua 추가 아이템 수={ItemMap.Count - dbCount}  총합={ItemMap.Count}");
        }

        // ── 루아 파일 읽기 (주석 제거, 컴파일된 바이너리면 자동 디컴파일) ──
        private static string ReadLua(string path)
        {
            // Lua 5.1 바이트코드 매직: 0x1B 'L' 'u' 'a'
            byte[] hdr = new byte[4];
            using (var fs = File.OpenRead(path))
                fs.Read(hdr, 0, 4);

            string src = (hdr[0] == 0x1B)
                ? DecompileWithGrf(path)
                : File.ReadAllText(path, Encoding.UTF8);

            return Regex.Replace(src, @"--[^\n]*", " ");
        }

        // ── GRF.dll 로 .lub 바이트코드 디컴파일 (Java 불필요) ─────────────
        private static string DecompileWithGrf(string path)
        {
            try
            {
                var lub = new Lub(path);
                string result = lub.Decompile();
                if (string.IsNullOrEmpty(result))
                    throw new Exception("디컴파일 결과가 비어있습니다.");
                return result;
            }
            catch (Exception ex)
            {
                throw new Exception($"'{Path.GetFileName(path)}' 디컴파일 실패: {ex.Message}", ex);
            }
        }

        // ── 중괄호 추출 ──────────────────────────────────────────────────
        private static string ExtractBraces(string text, int start)
        {
            int depth = 0;
            for (int i = start; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') { depth--; if (depth == 0) return text.Substring(start, i - start + 1); }
            }
            throw new Exception($"Unmatched brace at {start}");
        }

        private static int FindAssignment(string text, string name)
        {
            var m = Regex.Match(text, $@"\b{Regex.Escape(name)}\s*=\s*\{{");
            return m.Success ? m.Index + m.Length - 1 : -1;
        }

        // ── 단순 키=값 테이블 파싱 ───────────────────────────────────────
        private static Dictionary<string, int> ParseFlatKv(string text, string name)
        {
            int i = FindAssignment(text, name);
            if (i < 0) return new();
            string body = ExtractBraces(text, i);
            var result = new Dictionary<string, int>();
            foreach (Match m in Regex.Matches(body, @"(\w+)\s*=\s*(\d+)"))
                result[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            return result;
        }

        // ── 변수 참조 치환 ───────────────────────────────────────────────
        private static string Resolve(string text, params (string name, Dictionary<string, int> tbl)[] tables)
        {
            foreach (var (name, tbl) in tables)
                foreach (var kv in tbl)
                    text = text.Replace($"{name}.{kv.Key}", kv.Value.ToString());
            return text;
        }

        // ── 정수 배열 필드 파싱 ──────────────────────────────────────────
        private static List<int> ParseFieldList(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*\{{([^}}]*)}}");
            if (!m.Success) return new();
            var result = new List<int>();
            foreach (Match nm in Regex.Matches(m.Groups[1].Value, @"\d+"))
                result.Add(int.Parse(nm.Value));
            return result;
        }

        private static int? ParseFieldInt(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*(\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : (int?)null;
        }

        private static string? ParseFieldStr(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*""([^""]*)""");
            return m.Success ? m.Groups[1].Value : null;
        }

        // ── runesystemid.lub ─────────────────────────────────────────────
        private void ParseIdTables(string path)
        {
            var text = ReadLua(path);
            foreach (var kv in ParseFlatKv(text, "RUNETAGIDTBL"))  { TagTable[kv.Key]   = kv.Value; RTag[kv.Value]   = kv.Key; }
            foreach (var kv in ParseFlatKv(text, "RUNESETIDTBL"))  { SetIdTable[kv.Key] = kv.Value; RSetId[kv.Value] = kv.Key; }
            foreach (var kv in ParseFlatKv(text, "RUNEIDTBL"))     { RuneIdTable[kv.Key]= kv.Value; RRuneId[kv.Value]= kv.Key; }
        }

        // ── GradeTable 파싱 ──────────────────────────────────────────────
        private static Dictionary<int, List<int>> ParseGradeTableInner(string text, string name)
        {
            int i = FindAssignment(text, name);
            if (i < 0) return new();
            string outer = ExtractBraces(text, i);
            var result = new Dictionary<int, List<int>>();
            int pos = 1;
            while (pos < outer.Length)
            {
                var m = Regex.Match(outer.Substring(pos), @"\[(\d+)\]\s*=\s*\{");
                if (!m.Success) break;
                int key = int.Parse(m.Groups[1].Value);
                int bs = pos + m.Index + m.Length - 1;
                string inner = ExtractBraces(outer, bs);
                var vals = new List<int>();
                foreach (Match nm in Regex.Matches(inner.Substring(1, inner.Length - 2), @"\d+"))
                    vals.Add(int.Parse(nm.Value));
                result[key] = vals;
                pos = bs + inner.Length;
            }
            return result;
        }

        // ── runeset_info.lub ─────────────────────────────────────────────
        private void ParseRunesetInfo(string path)
        {
            var text = ReadLua(path);
            text = Resolve(text, ("RUNETAGIDTBL", TagTable), ("RUNESETIDTBL", SetIdTable), ("RUNEIDTBL", RuneIdTable));

            foreach (var kv in ParseGradeTableInner(text, "GradeTable"))     GradeTable[kv.Key]     = kv.Value;
            foreach (var kv in ParseGradeTableInner(text, "GradeTable_Fail"))GradeTableFail[kv.Key] = kv.Value;

            int i = FindAssignment(text, "RuneSettbl_info");
            if (i < 0) return;
            string outer = ExtractBraces(text, i);

            int pos = 1;
            while (pos < outer.Length)
            {
                var tm = Regex.Match(outer.Substring(pos), @"\[(\d+)\]\s*=\s*\{");
                if (!tm.Success) break;
                int tagId = int.Parse(tm.Groups[1].Value);
                int tb = pos + tm.Index + tm.Length - 1;
                string tagBody = ExtractBraces(outer, tb);
                SetInfo[tagId] = new();

                int spos = 1;
                while (spos < tagBody.Length)
                {
                    var sm = Regex.Match(tagBody.Substring(spos), @"\[(\d+)\]\s*=\s*\{");
                    if (!sm.Success) break;
                    int setId = int.Parse(sm.Groups[1].Value);
                    int sb = spos + sm.Index + sm.Length - 1;
                    string setBody = ExtractBraces(tagBody, sb);
                    SetInfo[tagId][setId] = new SetInfo
                    {
                        Res         = ParseFieldStr(setBody, "RuneSetRes") ?? "",
                        Active      = ParseFieldInt(setBody, "RuneSetActiveList"),
                        SlotList    = ParseFieldList(setBody, "RuneSet_SlotList"),
                        UpgradeList = ParseFieldList(setBody, "RuneSet_UpGradeList"),
                        Pct         = ParseFieldInt(setBody, "RuneSet_UpGrade_Percentage_table"),
                        PctFail     = ParseFieldInt(setBody, "RuneSet_UpGrade_Percentage_table_Fail"),
                    };
                    spos = sb + setBody.Length;
                }
                pos = tb + tagBody.Length;
            }
        }

        // ── runeset_reward.lub ───────────────────────────────────────────
        private void ParseRewards(string path)
        {
            var text = ReadLua(path);
            text = Resolve(text, ("RUNETAGIDTBL", TagTable), ("RUNESETIDTBL", SetIdTable));

            int i = FindAssignment(text, "RuneSettbl_Reward");
            if (i < 0) return;
            string outer = ExtractBraces(text, i);

            int pos = 1;
            while (pos < outer.Length)
            {
                var tm = Regex.Match(outer.Substring(pos), @"\[(\d+)\]\s*=\s*\{");
                if (!tm.Success) break;
                int tagId = int.Parse(tm.Groups[1].Value);
                int tb = pos + tm.Index + tm.Length - 1;
                string tagBody = ExtractBraces(outer, tb);
                Rewards[tagId] = new();

                int spos = 1;
                while (spos < tagBody.Length)
                {
                    var sm = Regex.Match(tagBody.Substring(spos), @"\[(\d+)\]\s*=\s*\{([^{}]*)\}");
                    if (!sm.Success) break;
                    int setId = int.Parse(sm.Groups[1].Value);
                    var vals = new List<int>();
                    foreach (Match nm in Regex.Matches(sm.Groups[2].Value, @"\d+"))
                        vals.Add(int.Parse(nm.Value));
                    Rewards[tagId][setId] = vals;
                    spos += sm.Index + sm.Length;
                }
                pos = tb + tagBody.Length;
            }
        }

        // ── runeSystem_table.lub ─────────────────────────────────────────
        private void ParseItemList(string path)
        {
            var text = ReadLua(path);
            int i = FindAssignment(text, "RuneTable_itemList");
            if (i < 0) return;
            string outer = ExtractBraces(text, i);

            int pos = 1;
            while (pos < outer.Length)
            {
                var km = Regex.Match(outer.Substring(pos), @"\[(\d+)\]\s*=\s*\{");
                if (!km.Success) break;
                int key = int.Parse(km.Groups[1].Value);
                int kb = pos + km.Index + km.Length - 1;
                string group = ExtractBraces(outer, kb);
                var pairs = new List<ItemEntry>();
                foreach (Match pm in Regex.Matches(group, @"\{\s*(\d+)\s*,\s*(\d+)\s*\}"))
                    pairs.Add(new ItemEntry(int.Parse(pm.Groups[1].Value), int.Parse(pm.Groups[2].Value)));
                ItemList[key] = pairs;
                pos = kb + group.Length;
            }
        }

        // ── rune_info.lub ────────────────────────────────────────────────
        private void ParseRuneInfo(string path)
        {
            var text = ReadLua(path);
            text = Resolve(text, ("RUNETAGIDTBL", TagTable), ("RUNEIDTBL", RuneIdTable));

            int i = FindAssignment(text, "Runetbl_info");
            if (i < 0) return;
            string outer = ExtractBraces(text, i);

            int pos = 1;
            while (pos < outer.Length)
            {
                var tm = Regex.Match(outer.Substring(pos), @"\[(\d+)\]\s*=\s*\{");
                if (!tm.Success) break;
                int tagId = int.Parse(tm.Groups[1].Value);
                int tb = pos + tm.Index + tm.Length - 1;
                string tagBody = ExtractBraces(outer, tb);
                RuneInfo[tagId] = new();

                int spos = 1;
                while (spos < tagBody.Length)
                {
                    var rm = Regex.Match(tagBody.Substring(spos), @"\[(\d+)\]\s*=\s*\{");
                    if (!rm.Success) break;
                    int runeId = int.Parse(rm.Groups[1].Value);
                    int rb = spos + rm.Index + rm.Length - 1;
                    string runeBody = ExtractBraces(tagBody, rb);
                    RuneInfo[tagId][runeId] = new RuneInfo
                    {
                        Res    = ParseFieldStr(runeBody, "Rune_Res") ?? "",
                        Active = ParseFieldInt(runeBody, "Rune_ActiveList"),
                    };
                    spos = rb + runeBody.Length;
                }
                pos = tb + tagBody.Length;
            }
        }

        // ── item_db YAML → ID 맵 ────────────────────────────────────────
        private void BuildItemMap(string dbDir)
        {
            string reDir = Path.Combine(dbDir, "re");
            if (!Directory.Exists(reDir)) return;
            foreach (var yml in Directory.GetFiles(reDir, "item_db*.yml"))
            {
                var text = File.ReadAllText(yml, Encoding.UTF8);
                foreach (Match m in Regex.Matches(text,
                    @"^\s*-?\s*Id:\s*(\d+)\s*\n\s+AegisName:\s*(\S+)",
                    RegexOptions.Multiline))
                {
                    int id = int.Parse(m.Groups[1].Value);
                    if (!ItemMap.ContainsKey(id))
                        ItemMap[id] = m.Groups[2].Value;
                }
            }
        }

        // ── system/itemInfo_true.lub → ID 맵 보완 (신규 아이템) ──────────
        private void BuildItemMapFromLua(string luaDir)
        {
            // system/ 폴더는 run/ 폴더의 상위 디렉토리에 있음
            string parent    = Path.GetDirectoryName(luaDir) ?? luaDir;
            string lubPath   = Path.Combine(parent, "system", "itemInfo_true.lub");
            if (!File.Exists(lubPath)) return;

            var text = ReadLua(lubPath);
            // [id] = { ... identifiedResourceName = "Name" ... }
            // description 배열({...})도 처리하기 위해 중첩 한 단계까지 허용
            foreach (Match m in Regex.Matches(text,
                @"\[(\d+)\]\s*=\s*\{(?:[^{}]|\{[^{}]*\})*?identifiedResourceName\s*=\s*""([^""]+)""",
                RegexOptions.Singleline))
            {
                int id = int.Parse(m.Groups[1].Value);
                if (!ItemMap.ContainsKey(id))
                    ItemMap[id] = m.Groups[2].Value;
            }
        }

        public string IName(int itemId)
        {
            if (itemId == 0) return "";
            return ItemMap.TryGetValue(itemId, out var n) ? n : $"aegis_{itemId}";
        }
    }
}
