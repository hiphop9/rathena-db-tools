using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 7단계 — 아이템 리폼(조율) → db/re/item_reform.yml
    ///
    /// 클라이언트 itemreform/itemreformsystem.lub 에 표 두 개가 들어 있다.
    ///
    ///   ReformInfo     = { [번호] = { BaseItem=..., ResultItem=..., ... } }
    ///   ReformItemList = { ["조율아이템_AegisName"] = { 번호, 번호, ... } }
    ///
    /// 이름은 itemdbnametbl 의 키라서 그걸로 아이템 ID 를 찾고,
    /// 다시 서버 item_db 의 AegisName 으로 바꿔 쓴다.
    ///
    /// 필드 대응은 이미 들어있는 리폼 아이템 131개(항목 954개)로 대조해서 확인했다.
    /// BaseItem·ResultItem·MinimumRefine·MaximumRefine·ChangeRefine·
    /// CardsAllowed·ClearSlots·RemoveEnchantgrade 전부 954/954 로 일치했다.
    ///
    /// 한 가지 규칙이 있다. 클라이언트는 "제련도 제한 없음" 을 20 으로 적는데
    /// rAthena 는 0 으로 쓴다. 그대로 20 을 넣으면 +20 까지만 되는 셈이 된다.
    /// (그 규칙을 넣기 전 368/954 → 넣은 뒤 954/954)
    ///
    /// 이미 있는 - Item: 항목은 손대지 않는다. 없는 것만 파일 끝에 덧붙인다.
    /// </summary>
    public static class ReformStage
    {
        private static readonly string[] Names =
            { "itemreformsystem.lub", "itemreformsystem.lua" };

        private static readonly string[] NameTbl =
            { "itemdbnametbl.lub", "itemdbnametbl.lua" };

        private const char NL = (char)10;

        private sealed class Entry
        {
            public string BaseItem = "", ResultItem = "", OptionCode = "";
            public int RefMin, RefMax, OptMin, ChangeRef;
            public bool EmptySocket, KeepSocket, KeepGrade;
            public readonly List<KeyValuePair<string, int>> Material =
                new List<KeyValuePair<string, int>>();
        }

        public static void Run(string rathenaRoot, string container, string explicitPath,
                               string nameTblPath, bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  7단계 — 아이템 리폼 (item_reform.yml)             ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string target = Path.Combine(dbRe, "item_reform.yml");
            if (!File.Exists(target))
            {
                warn.Add("리폼: db/re/item_reform.yml 이 없어 건너뜁니다.");
                return;
            }

            string? found;
            byte[]? data = SourceFile.Read(explicitPath, container, Names, out found);
            if (data == null)
            {
                warn.Add("리폼: itemreformsystem.lub 를 찾지 못했습니다. " + SourceFile.LastError);
                return;
            }
            log.Add($"      {Path.GetFileName(found)}  ({data.Length:N0} bytes)");
            string lua = LubText.Read(data);

            // ── 이름 → 아이템 ID ──
            byte[]? ntData = SourceFile.Read(nameTblPath, container, NameTbl, out _);
            if (ntData == null)
            {
                warn.Add("리폼: itemdbnametbl 이 없어 이름을 ID 로 못 바꿉니다. 건너뜁니다.");
                return;
            }
            var name2id = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(LubText.Read(ntData),
                         @"(?m)^\s*(?:\[""([^""]+)""\]|([^\s=\[\]]+))\s*=\s*(\d+)\s*,?\s*$"))
                name2id[m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value] =
                    int.Parse(m.Groups[3].Value);
            log.Add($"      이름표 {name2id.Count:N0}건");

            // ── 서버 아이템 ID → AegisName ──
            var id2aegis = new Dictionary<int, string>();
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml",
                                         "item_db_usable.yml", "item_db.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(p, LuaItemInfo.Cp949),
                             @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(\S+)"))
                    id2aegis[int.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
            }

            // ── ReformInfo ──
            int listAt = lua.IndexOf("ReformItemList", StringComparison.Ordinal);
            string infoPart = listAt > 0 ? lua.Substring(0, listAt) : lua;
            var info = new Dictionary<int, Entry>();
            foreach (Match m in Regex.Matches(infoPart, @"(?m)^\t\[(\d+)\]\s*=\s*\{"))
            {
                int open = infoPart.IndexOf('{', m.Index);
                int close = MatchBrace(infoPart, open);
                if (close < 0) continue;
                info[int.Parse(m.Groups[1].Value)] =
                    ParseEntry(infoPart.Substring(open, close - open + 1));
            }
            log.Add($"      리폼 항목 {info.Count:N0}건");

            // ── ReformItemList ──
            var list = new List<KeyValuePair<string, List<int>>>();
            if (listAt > 0)
                foreach (Match m in Regex.Matches(lua.Substring(listAt),
                             @"\[""([^""]+)""\]\s*=\s*\{([^{}]*)\}"))
                {
                    var idx = new List<int>();
                    foreach (Match n in Regex.Matches(m.Groups[2].Value, @"\d+"))
                        idx.Add(int.Parse(n.Value));
                    if (idx.Count > 0) list.Add(new KeyValuePair<string, List<int>>(m.Groups[1].Value, idx));
                }
            log.Add($"      리폼 아이템 {list.Count:N0}개");
            if (list.Count == 0) { warn.Add("리폼: ReformItemList 를 못 읽었습니다."); return; }

            // ── 이미 있는 것 ──
            string text = DbText.Read(target).Replace("\r\n", "\n");
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(text, @"(?m)^  - Item: (\S+)\s*$"))
                have.Add(m.Groups[1].Value);

            var sb = new StringBuilder();
            int added = 0, skipped = 0, unresolved = 0;

            foreach (var kv in list)
            {
                // 조율 아이템 자체의 AegisName. 서버에 그 이름이 있어야 쓸 수 있다.
                int toolId;
                string? tool = null;
                if (name2id.TryGetValue(kv.Key, out toolId)) id2aegis.TryGetValue(toolId, out tool);
                if (tool == null) tool = kv.Key;

                if (have.Contains(tool)) { skipped++; continue; }

                var rows = new StringBuilder();
                int made = 0;
                foreach (int idx in kv.Value)
                {
                    Entry? e;
                    if (!info.TryGetValue(idx, out e)) continue;
                    string? bi = Resolve(e.BaseItem, name2id, id2aegis);
                    string? ri = Resolve(e.ResultItem, name2id, id2aegis);
                    if (bi == null || ri == null) { unresolved++; continue; }

                    rows.Append("      - BaseItem: ").Append(bi).Append(NL);
                    if (e.RefMin > 0)
                        rows.Append("        MinimumRefine: ").Append(e.RefMin).Append(NL);
                    // 클라이언트의 20 은 "제한 없음" 이다. rAthena 는 0 으로 쓴다.
                    int refMax = e.RefMax >= 20 ? 0 : e.RefMax;
                    rows.Append("        MaximumRefine: ").Append(refMax).Append(NL);
                    if (e.OptMin > 0)
                        rows.Append("        MinimumOptions: ").Append(e.OptMin).Append(NL);
                    if (e.EmptySocket)
                        rows.Append("        CardsAllowed: false").Append(NL);
                    if (e.Material.Count > 0)
                    {
                        rows.Append("        Materials:").Append(NL);
                        foreach (var mt in e.Material)
                        {
                            string? ma = Resolve(mt.Key, name2id, id2aegis);
                            if (ma == null) { unresolved++; continue; }
                            rows.Append("          - Material: ").Append(ma).Append(NL);
                            if (mt.Value > 1)
                                rows.Append("            Amount: ").Append(mt.Value).Append(NL);
                        }
                    }
                    rows.Append("        ResultItem: ").Append(ri).Append(NL);
                    if (e.ChangeRef != 0)
                        rows.Append("        ChangeRefine: ").Append(e.ChangeRef).Append(NL);
                    // 랜덤옵션 그룹은 클라이언트 코드와 rAthena 그룹명이 다르다.
                    // 아는 것만 바꾸고 나머지는 주석으로 남긴다.
                    if (e.OptionCode.Length > 0)
                    {
                        string? g = OptionGroup(e.OptionCode);
                        if (g != null)
                            rows.Append("        RandomOptionGroup: ").Append(g).Append(NL);
                        else
                            rows.Append("        #RandomOptionGroup: ").Append(e.OptionCode)
                                .Append("  # 클라이언트 코드. rAthena 그룹명을 아직 모른다").Append(NL);
                    }
                    if (!e.KeepSocket)
                        rows.Append("        ClearSlots: true").Append(NL);
                    if (!e.KeepGrade)
                        rows.Append("        RemoveEnchantgrade: true").Append(NL);
                    made++;
                }

                if (made == 0) continue;
                sb.Append("  - Item: ").Append(tool).Append(NL);
                sb.Append("    BaseItems:").Append(NL);
                sb.Append(rows);
                added++;
            }

            log.Add($"      추가 {added}개 / 이미 있음 {skipped}개" +
                    (unresolved > 0 ? $" / 이름 못 찾은 항목 {unresolved}개 제외" : ""));
            if (added == 0) { log.Add("      변경 없음."); return; }
            if (dryRun)
            {
                log.Add("      (미리보기 - 저장 안 함)");
                if (unresolved > 0)
                    log.Add("      ※ 미리보기라 2단계가 아직 아이템을 저장하지 않았습니다."
                          + " 리폼 재료·결과물이 아직 DB 에 없어 제외된 것이 있습니다."
                          + " [적용] 으로 돌리면 더 많이 들어갑니다.");
                return;
            }

            if (backup)
            {
                string bak = target + ".bak";
                for (int i = 1; File.Exists(bak); i++) bak = target + ".bak" + i;
                File.Copy(target, bak);
            }
            if (!text.EndsWith("\n")) text += "\n";
            DbText.Write(target, text + sb.ToString());
            log.Add("      저장: item_reform.yml");
        }

        private static string? Resolve(string name, Dictionary<string, int> name2id,
                                       Dictionary<int, string> id2aegis)
        {
            if (string.IsNullOrEmpty(name)) return null;
            int id;
            if (!name2id.TryGetValue(name, out id)) return null;
            string? a;
            return id2aegis.TryGetValue(id, out a) ? a : null;
        }

        private static Entry ParseEntry(string body)
        {
            var e = new Entry();
            e.BaseItem = Str(body, "BaseItem");
            e.ResultItem = Str(body, "ResultItem");
            e.OptionCode = Str(body, "RandomOptionCode");
            e.RefMin = Int(body, "NeedRefineMin");
            e.RefMax = Int(body, "NeedRefineMax");
            e.OptMin = Int(body, "NeedOptionNumMin");
            e.ChangeRef = Int(body, "ChangeRefineValue");
            e.EmptySocket = Bool(body, "IsEmptySocket");
            e.KeepSocket = Bool(body, "PreserveSocketItem");
            e.KeepGrade = Bool(body, "PreserveGrade");

            var m = Regex.Match(body, @"Material\s*=\s*\{(.*?)\}", RegexOptions.Singleline);
            if (m.Success)
                foreach (Match x in Regex.Matches(m.Groups[1].Value,
                             @"(?:\[""([^""]+)""\]|([^\s={,]+))\s*=\s*(\d+)"))
                    e.Material.Add(new KeyValuePair<string, int>(
                        x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value,
                        int.Parse(x.Groups[3].Value)));
            return e;
        }

        private static string Str(string b, string k)
        {
            var m = Regex.Match(b, k + @"\s*=\s*""([^""]*)""");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static int Int(string b, string k)
        {
            var m = Regex.Match(b, k + @"\s*=\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        private static bool Bool(string b, string k)
        {
            var m = Regex.Match(b, k + @"\s*=\s*(true|false)");
            return m.Success && m.Groups[1].Value == "true";
        }

        private static int MatchBrace(string s, int open)
        {
            int d = 0;
            for (int i = open; i < s.Length; i++)
            {
                if (s[i] == '{') d++;
                else if (s[i] == '}') { d--; if (d == 0) return i; }
            }
            return -1;
        }

        /// <summary>
        /// 클라이언트 RandomOptionCode → rAthena 랜덤옵션 그룹명.
        ///
        /// 클라이언트에는 코드 문자열만 있고 그 안에 뭐가 들었는지는 없다.
        /// (itemreformsystem.lub 에서 NSU·BP·G0 는 전부 RandomOptionCode 값으로만
        ///  나오고, 내용을 정의한 표는 클라이언트 어디에도 없다.)
        ///
        /// 그래서 이미 채워져 있는 rAthena 항목과 대조해서 알아냈다.
        ///   G0  → Group_0   207건 일치, 반례 0건
        /// Group_0 은 rAthena 가 일부러 비워둔 그룹이다. 리폼할 때 기존 랜덤옵션을
        /// 지우는 용도라고 주석에 적혀 있다. 클라이언트의 "G0"(그룹 0)와 뜻이 같다.
        ///
        /// NSU(168건)·BP(3건)는 대응하는 그룹이 rAthena 에 아예 없다. 옵션 목록과
        /// 확률을 지어낼 수는 없으니 주석으로 남긴다. rAthena 원본도 같은 상태다.
        /// </summary>
        private static string? OptionGroup(string code)
        {
            switch (code)
            {
                case "G0": return "Group_0";
                default: return null;
            }
        }
    }
}
