using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemReformGenerator
{
    public sealed class ReformOptions
    {
        public string RathenaRoot = "";
        public string ReformLua = "";      // itemreformsystem.lub
        public string NameTblLua = "";     // itemdbnametbl.lub
        public string GrfPath = "";        // 지정하면 위 둘을 여기서 찾는다
        public bool Backup = true;
        public bool DryRun = true;
    }

    public sealed class ReformResult
    {
        public readonly List<string> Log = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public string? Output;
        public string? OutPath;
        public bool Failed;
        public void L(string s) => Log.Add(s);
        public void W(string s) { Warnings.Add(s); Log.Add("  [주의] " + s); }
    }

    /// <summary>
    /// itemreformsystem.lub → db/re/item_reform.yml
    ///
    /// 기존 파일을 통째로 다시 쓰지 않는다. 이미 있는 리폼권(Item:)은 손대지 않고
    /// 빠져 있는 것만 파일 끝에 덧붙인다.
    ///
    /// 서버 item_db 에 아직 없는 아이템을 그대로 쓰면 rAthena 가 로딩에 실패하므로,
    /// 그런 항목은 버리지 않고 '#' 로 주석 처리해서 남긴다. 나중에 아이템을 넣고
    /// 주석만 풀면 바로 살아난다.
    /// </summary>
    public sealed class ReformGenerator
    {
        private readonly ReformOptions _o;
        private readonly ReformResult _r = new ReformResult();

        public ReformGenerator(ReformOptions o) { _o = o; }

        public static string? Validate(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return "rAthena 폴더가 존재하지 않습니다.";
            if (!File.Exists(Path.Combine(root, "db", "re", "item_reform.yml")))
                return "db/re/item_reform.yml 이 없습니다.";
            return null;
        }

        public ReformResult Run()
        {
            try { return RunCore(); }
            catch (Exception ex)
            {
                _r.Failed = true;
                _r.L("");
                _r.L("!!! 예외: " + ex.Message);
                _r.L(ex.StackTrace ?? "");
                return _r;
            }
        }

        private ReformResult RunCore()
        {
            _r.L("=== Item Reform Generator ===");
            _r.L("rAthena : " + _o.RathenaRoot);
            _r.L(_o.DryRun ? "모드    : 미리보기" : "모드    : 적용");
            _r.L("");

            if (!string.IsNullOrWhiteSpace(_o.GrfPath)) PullFromGrf();

            if (!File.Exists(_o.ReformLua))
            { _r.Failed = true; _r.L("!!! itemreformsystem 을 찾지 못했습니다."); return _r; }
            if (!File.Exists(_o.NameTblLua))
            { _r.Failed = true; _r.L("!!! itemdbnametbl 을 찾지 못했습니다."); return _r; }

            _r.L("[1/4] 클라이언트 자료 읽는 중...");
            var name2id = ReformParser.ParseNameTable(_o.NameTblLua);
            Dictionary<int, ReformEntry> info;
            List<KeyValuePair<string, List<int>>> lists;
            ReformParser.ParseReform(_o.ReformLua, out info, out lists);
            _r.L($"      이름표 {name2id.Count:N0}건 / 레시피 {info.Count:N0}건 / 리폼권 {lists.Count:N0}종");

            _r.L("[2/4] 서버 item_db 에서 AegisName 표 구성...");
            string dbRe = Path.Combine(_o.RathenaRoot, "db", "re");
            var id2aegis = new Dictionary<int, string>();
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                var db = YamlBlockDb.LoadItemDb(p);
                foreach (string k in db.Keys)
                {
                    string? a = db.GetField(k, "AegisName");
                    int id;
                    if (!string.IsNullOrEmpty(a) && int.TryParse(k, out id)) id2aegis[id] = a!;
                }
            }
            var known = new HashSet<string>(id2aegis.Values, StringComparer.OrdinalIgnoreCase);
            _r.L($"      아이템 {id2aegis.Count:N0}건");

            _r.L("[3/4] item_reform.yml 대조...");
            string outPath = Path.Combine(dbRe, "item_reform.yml");
            string text = File.ReadAllText(outPath, LuaItemInfo.Cp949).Replace("\r\n", "\n");
            var have = new HashSet<string>(
                Regex.Matches(text, @"^  - Item: (\S+)", RegexOptions.Multiline)
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);
            _r.L($"      기존 리폼권 {have.Count}종");

            var live = new StringBuilder();     // 바로 쓸 수 있는 것
            var dead = new StringBuilder();     // 아이템이 없어 주석 처리한 것
            int added = 0, skipped = 0, commented = 0, partial = 0;

            foreach (var kv in lists)
            {
                string ticket = kv.Key;
                string ticketAegis = Aegis(ticket, name2id, id2aegis) ?? ticket;
                if (have.Contains(ticketAegis)) { skipped++; continue; }

                bool ticketKnown = known.Contains(ticketAegis);

                var body = new StringBuilder();
                int okCount = 0, badCount = 0;

                foreach (int n in kv.Value)
                {
                    ReformEntry? e;
                    if (!info.TryGetValue(n, out e)) continue;

                    string? bas = Aegis(e.BaseItem, name2id, id2aegis);
                    string? res = Aegis(e.ResultItem, name2id, id2aegis);

                    // 못 찾은 건 클라이언트 원래 이름을 그대로 적어두고 주석 처리한다
                    bool bad = (bas == null || res == null);
                    string prefix = (bad && ticketKnown) ? "#" : "";
                    if (bad) badCount++; else okCount++;

                    var one = new StringBuilder();
                    one.Append("      - BaseItem: ").Append(bas ?? e.BaseItem).Append('\n');
                    if (e.NeedRefineMin > 0)
                        one.Append("        MinimumRefine: ").Append(e.NeedRefineMin).Append('\n');
                    if (e.NeedRefineMax > 0)
                        one.Append("        MaximumRefine: ").Append(e.NeedRefineMax).Append('\n');
                    if (e.NeedOptionNumMin > 0)
                        one.Append("        RequiredRandomOptions: ").Append(e.NeedOptionNumMin).Append('\n');
                    if (e.IsEmptySocket)
                        one.Append("        CardsAllowed: false\n");

                    if (e.Material.Count > 0)
                    {
                        var mats = new StringBuilder();
                        foreach (var m in e.Material)
                        {
                            string? ma = Aegis(m.Key, name2id, id2aegis);
                            mats.Append("          - Material: ").Append(ma ?? m.Key).Append('\n');
                            if (m.Value != 1) mats.Append("            Amount: ").Append(m.Value).Append('\n');
                        }
                        one.Append("        Materials:\n").Append(mats);
                    }

                    one.Append("        ResultItem: ").Append(res ?? e.ResultItem).Append('\n');
                    if (e.ChangeRefineValue != 0)
                        one.Append("        ChangeRefine: ").Append(e.ChangeRefineValue).Append('\n');

                    string grp = MapOptionGroup(e.RandomOptionCode);
                    if (grp.Length > 0)
                        one.Append("        RandomOptionGroup: ").Append(grp).Append('\n');

                    if (!e.PreserveSocketItem) one.Append("        ClearSlots: true\n");
                    if (!e.PreserveGrade) one.Append("        RemoveEnchantgrade: true\n");

                    body.Append(prefix.Length > 0 ? Comment(one.ToString()) : one.ToString());
                }

                if (okCount == 0 && badCount == 0) continue;

                var block = new StringBuilder();
                block.Append("  - Item: ").Append(ticketAegis).Append('\n');
                block.Append("    BaseItems:\n").Append(body);

                if (!ticketKnown)
                {
                    // 리폼권 자체가 없으면 블록 전체를 주석 처리
                    dead.Append("  # TODO ").Append(ticketAegis)
                        .Append(" 이(가) item_db 에 없어 주석 처리함. 아이템 추가 후 '#' 만 지우면 된다.\n");
                    dead.Append(Comment(block.ToString()));
                    commented++;
                }
                else
                {
                    if (badCount > 0)
                    {
                        live.Append("  # 아래 리폼권에서 ").Append(badCount)
                            .Append("개 레시피는 대상 아이템이 item_db 에 없어 주석 처리함\n");
                        partial++;
                    }
                    live.Append(block);
                    added++;
                }
            }

            _r.L($"      리폼권 추가 {added} / 이미있음 {skipped} / 통째 주석 {commented}"
                 + (partial > 0 ? $" / 일부 레시피만 주석 {partial}" : ""));

            _r.L("[4/4] 저장");
            if (added == 0 && commented == 0) { _r.L("      추가할 내용이 없습니다."); return _r; }

            if (!text.EndsWith("\n")) text += "\n";
            var outp = new StringBuilder(text);
            outp.Append(live);
            if (dead.Length > 0)
            {
                outp.Append('\n');
                outp.Append("# ─────────────────────────────────────────────────────────────\n");
                outp.Append("# 아래는 리폼권 아이템이 item_db 에 아직 없어 주석 처리한 것들이다.\n");
                outp.Append("# 해당 아이템을 추가한 뒤 각 줄 앞의 '#' 를 지우면 그대로 동작한다.\n");
                outp.Append("# ─────────────────────────────────────────────────────────────\n");
                outp.Append(dead);
            }
            _r.Output = outp.ToString();
            _r.OutPath = outPath;

            if (_o.DryRun) { _r.L("      미리보기 - 저장하지 않았습니다."); return _r; }

            if (_o.Backup)
            {
                string bak = outPath + ".bak";
                for (int i = 1; File.Exists(bak); i++) bak = outPath + ".bak" + i;
                File.Copy(outPath, bak);
            }
            File.WriteAllText(outPath, _r.Output, LuaItemInfo.Cp949);
            _r.L("      저장: db/re/item_reform.yml");
            return _r;
        }

        /// <summary>여러 줄을 통째로 YAML 주석으로 만든다.</summary>
        private static string Comment(string block)
        {
            var sb = new StringBuilder();
            foreach (string line in block.Split('\n'))
            {
                if (line.Length == 0) continue;
                sb.Append('#').Append(line).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>클라이언트 내부 이름 → 아이템 ID → 서버 AegisName.</summary>
        private static string? Aegis(string clientName,
                                     Dictionary<string, int> name2id,
                                     Dictionary<int, string> id2aegis)
        {
            if (clientName.Length == 0) return null;
            int id;
            if (!name2id.TryGetValue(clientName, out id)) return null;
            string? a;
            return id2aegis.TryGetValue(id, out a) ? a : null;
        }

        /// <summary>
        /// 클라이언트 RandomOptionCode → rAthena RandomOptionGroup.
        /// 기존 item_reform.yml 이 쓰고 있는 이름을 그대로 따른다 (Group_0 / NSU / BP).
        /// </summary>
        private static string MapOptionGroup(string code)
        {
            switch (code)
            {
                case "": return "";
                case "G0": return "Group_0";
                default: return code;
            }
        }

        private void PullFromGrf()
        {
            _r.L("[0/4] GRF 에서 lua 찾는 중...");
            string tmp = Path.Combine(Path.GetTempPath(), "ReformGen_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            using (var src = LubSource.Open(_o.GrfPath))
            {
                _o.ReformLua = Pull(src, tmp, "itemreformsystem.lub") ?? _o.ReformLua;
                _o.NameTblLua = Pull(src, tmp, "itemdbnametbl.lub") ?? _o.NameTblLua;
            }
        }

        private string? Pull(LubSource src, string dir, string fileName)
        {
            string? found;
            byte[]? data = src.Read(fileName, out found);
            if (data == null) { _r.W($"GRF 에서 {fileName} 을 찾지 못했습니다."); return null; }
            string p = Path.Combine(dir, fileName);
            File.WriteAllBytes(p, data);
            _r.L($"      {fileName,-24} {found}  ({data.Length:N0} bytes)");
            return p;
        }
    }
}
