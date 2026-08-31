using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// gnjoy 랜덤옵션 확률표로 item_randomopt_group.yml 을 채운다.
    ///
    /// 라피네 업그레이드 상자는 "장비에 랜덤옵션을 붙여주는" 물건이다.
    /// laphine_upgrade.yml 의 RandomOptionGroup 이 비어 있으면 창은 열리지만
    /// 옵션이 하나도 안 붙는다. 서버는 아무 말도 안 한다.
    ///
    /// 옵션 목록과 확률은 서버 자료라 클라이언트에 없다. 대신 공식 확률표에 있다.
    ///     https://probability.gnjoy.com/RO/RANDOMOPTION/RANDOMOPTION/0001
    ///
    /// 문제는 그 표가 한글 이름("MHP + %")으로 적혀 있다는 것이다.
    /// rAthena 는 상수(VAR_MAXHPPERCENT)를 쓴다. 둘을 잇는 다리가
    /// 클라이언트 addrandomoptionnametable.lub 다.
    ///
    ///     NameTable_VAR = {
    ///         [EnumVAR.VAR_MAXHPAMOUNT[1]]  = "MHP + %d",
    ///         [EnumVAR.VAR_MAXHPPERCENT[1]] = "MHP + %d%%",
    ///     }
    ///
    /// 서식 문자를 gnjoy 표기로 바꾸면 그대로 맞는다.
    ///     %d%% → "%"      %d → "증가" 또는 빈 문자
    /// 이 규칙으로 gnjoy 옵션명 189종이 전부 상수에 붙었고, 그 상수는 모두
    /// item_randomopt_db.yml 에 실재한다.
    ///
    /// 맞는지도 확인했다. 이미 그룹이 있는 상자 14개와 대조해 7개가 옵션 구성까지
    /// 완전히 같았고, 나머지 7개도 gnjoy 쪽이 서버의 부분집합이었다(어긋난 항목 0).
    ///
    /// 대소문자만 다른 이름이 겹치듯, 한글이 같은데 상수가 갈리는 것이 11종 있다.
    ///   "무형 몬스터에 대한 내성 % 증가" → RACE_TOLERACE_NOTHING / RACE_WEAPON_TOLERACE_NOTHING
    ///   "파괴 불가"                   → BODY_INDESTRUCTIBLE / WEAPON_INDESTRUCTIBLE
    /// 이런 게 하나라도 든 상자는 만들지 않고 경고만 남긴다. 잘못 고르면
    /// 엉뚱한 옵션이 붙는데 서버는 조용하다.
    /// </summary>
    public static class RandomOptionStage
    {
        public const string Url = "https://probability.gnjoy.com/RO/RANDOMOPTION/RANDOMOPTION/0001";
        private const char NL = (char)10;

        private static Encoding Cp949 => Encoding.GetEncoding(949);

        private static readonly string[] NameTblFiles =
            { "addrandomoptionnametable.lub", "addrandomoptionnametable.lua" };

        public static void Run(string rathenaRoot, string container, bool refresh,
                               bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  10단계 — 랜덤옵션 그룹 (gnjoy 공식 확률표)         ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string upF = Path.Combine(dbRe, "laphine_upgrade.yml");
            string grpF = Path.Combine(dbRe, "item_randomopt_group.yml");
            string optF = Path.Combine(dbRe, "item_randomopt_db.yml");
            if (!File.Exists(upF) || !File.Exists(grpF) || !File.Exists(optF))
            {
                warn.Add("랜덤옵션: db/re 파일을 찾지 못해 건너뜁니다.");
                return;
            }

            string cache = GnjoyRewards.CachePath("randomoption.html");
            string? html = GnjoyRewards.FetchFrom(Url, cache, refresh, log, warn);
            if (html == null) { warn.Add("랜덤옵션: 확률표를 받지 못했습니다."); return; }

            var table = Parse(html);
            if (table.Count == 0) { warn.Add("랜덤옵션: 확률표에서 표를 못 읽었습니다."); return; }
            log.Add($"      확률표 그룹 {table.Count}개");

            var ko2opt = LoadNameTable(container, warn);
            if (ko2opt.Count == 0) { warn.Add("랜덤옵션: addrandomoptionnametable 을 못 읽어 건너뜁니다."); return; }

            var known = new HashSet<string>(
                Regex.Matches(DbText.Read(optF), @"(?m)^    Option: (\S+)")
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.Ordinal);

            // 아이템 한글 이름
            var koName = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                foreach (Match m in Regex.Matches(DbText.Read(p),
                             @"(?m)^  - Id: \d+\r?\n    AegisName: (\S+)\r?\n    Name: (.*)"))
                    koName[m.Groups[1].Value] = m.Groups[2].Value.Trim().Trim('"');
            }

            string grpText = DbText.Read(grpF).Replace("\r\n", "\n");
            var haveGroup = new HashSet<string>(
                Regex.Matches(grpText, @"(?m)^    Group: (\S+)").Cast<Match>()
                     .Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);
            int nextId = Regex.Matches(grpText, @"(?m)^  - Id: (\d+)").Cast<Match>()
                              .Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max() + 1;

            string upText = DbText.Read(upF).Replace("\r\n", "\n");
            var upLines = upText.Split(NL);

            var plan = new List<(string Aegis, int Line, string Group, List<(int Slot, string Opt, int Min, int Max, int Rate)> Rows)>();
            var skipped = new List<string>();

            for (int i = 0; i < upLines.Length; i++)
            {
                var m = Regex.Match(upLines[i], @"^  - Item: (\S+)");
                if (!m.Success) continue;

                int end = i + 1;
                while (end < upLines.Length && !Regex.IsMatch(upLines[end], @"^  - Item:")) end++;
                bool hasGroup = false;
                for (int j = i; j < end; j++)
                    if (Regex.IsMatch(upLines[j], @"^    RandomOptionGroup:")) { hasGroup = true; break; }
                if (hasGroup) continue;

                string aegis = m.Groups[1].Value;
                string ko;
                if (!koName.TryGetValue(aegis, out ko)) continue;

                List<Row> rows;
                if (!table.TryGetValue(ko, out rows)) continue;

                var built = new List<(int, string, int, int, int)>();
                string? bad = null;
                foreach (var r in rows)
                {
                    List<string>? cand;
                    if (!ko2opt.TryGetValue(r.Option, out cand)) { bad = "이름표에 없는 옵션 '" + r.Option + "'"; break; }
                    if (cand.Count > 1) { bad = "상수가 갈리는 옵션 '" + r.Option + "'"; break; }
                    if (!known.Contains(cand[0])) { bad = "item_randomopt_db 에 없는 " + cand[0]; break; }
                    built.Add((r.Slot, cand[0], r.Min, r.Max, r.Rate));
                }
                if (bad != null) { skipped.Add($"{aegis} ({ko}) - {bad}"); continue; }
                if (built.Count == 0) continue;

                string gname = aegis.ToUpperInvariant();
                if (haveGroup.Contains(gname)) { skipped.Add($"{aegis} - 그룹 {gname} 이 이미 있음"); continue; }

                plan.Add((aegis, i, gname, built));
                haveGroup.Add(gname);
            }

            log.Add($"      채울 수 있는 상자 {plan.Count}개"
                    + (skipped.Count > 0 ? $" / 건너뜀 {skipped.Count}개" : ""));
            foreach (var p in plan.Take(15))
                log.Add($"        {p.Aegis,-26} {p.Group} (옵션 {p.Rows.Count}줄)");
            if (plan.Count > 15) log.Add($"        ... 외 {plan.Count - 15}개");
            foreach (string s in skipped.Take(10)) warn.Add("랜덤옵션: " + s);

            if (plan.Count == 0) return;
            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            // ── laphine_upgrade.yml : RandomOptionGroup 줄 넣기 ──
            var outp = new List<string>(upLines.Length);
            var at = plan.ToDictionary(p => p.Line, p => p.Group);
            for (int i = 0; i < upLines.Length; i++)
            {
                outp.Add(upLines[i]);
                string g;
                if (at.TryGetValue(i, out g)) outp.Add("    RandomOptionGroup: " + g);
            }
            Save(upF, string.Join(NL.ToString(), outp), backup);
            log.Add("      저장: db/re/laphine_upgrade.yml");

            // ── item_randomopt_group.yml : 그룹 추가 ──
            var sb = new StringBuilder(grpText.TrimEnd(NL));
            foreach (var p in plan)
            {
                sb.Append(NL).Append("  - Id: ").Append(nextId++).Append(NL);
                sb.Append("    Group: ").Append(p.Group).Append(NL);
                sb.Append("    Slots:").Append(NL);
                foreach (var slot in p.Rows.GroupBy(r => r.Slot).OrderBy(x => x.Key))
                {
                    sb.Append("      - Slot: ").Append(slot.Key).Append(NL);
                    sb.Append("        Options:").Append(NL);
                    foreach (var r in slot)
                    {
                        sb.Append("          - Option: ").Append(r.Opt).Append(NL);
                        sb.Append("            MinValue: ").Append(r.Min).Append(NL);
                        sb.Append("            MaxValue: ").Append(r.Max).Append(NL);
                        sb.Append("            Chance: ").Append(r.Rate).Append(NL);
                    }
                }
            }
            sb.Append(NL);
            Save(grpF, sb.ToString(), backup);
            log.Add($"      저장: db/re/item_randomopt_group.yml (그룹 {plan.Count}개 추가)");
        }

        private sealed class Row
        {
            public int Slot;
            public string Option = "";
            public int Min, Max, Rate;
        }

        /// <summary>표를 읽는다. rowspan 이 있어서 칸을 이어 받아야 한다.</summary>
        private static Dictionary<string, List<Row>> Parse(string html)
        {
            var res = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
            const int NC = 8;
            var carry = new Dictionary<int, (string V, int Left)>();

            foreach (Match tr in Regex.Matches(html, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline))
            {
                var cells = Regex.Matches(tr.Groups[1].Value, @"<(t[dh])([^>]*)>(.*?)</\1>", RegexOptions.Singleline);
                if (cells.Count == 0) continue;

                var row = new string[NC];
                int ci = 0;
                foreach (Match c in cells)
                {
                    while (ci < NC && carry.ContainsKey(ci) && carry[ci].Left > 0)
                    { row[ci] = carry[ci].V; carry[ci] = (carry[ci].V, carry[ci].Left - 1); ci++; }
                    if (ci >= NC) break;

                    row[ci] = Text(c.Groups[3].Value);
                    var rs = Regex.Match(c.Groups[2].Value, @"rowspan=""?(\d+)");
                    if (rs.Success && int.Parse(rs.Groups[1].Value) > 1)
                        carry[ci] = (row[ci], int.Parse(rs.Groups[1].Value) - 1);
                    ci++;
                }
                while (ci < NC && carry.ContainsKey(ci) && carry[ci].Left > 0)
                { row[ci] = carry[ci].V; carry[ci] = (carry[ci].V, carry[ci].Left - 1); ci++; }

                string grp = row[0] ?? "";
                string opt = row[4] ?? "";
                if (grp.Length == 0 || opt.Length == 0) continue;
                if (grp.Contains("랜덤옵션 부여")) continue;

                int min, max;
                if (!int.TryParse((row[5] ?? "").Trim(), out min)) continue;
                if (!int.TryParse((row[6] ?? "").Trim(), out max)) continue;

                double pc;
                if (!double.TryParse((row[7] ?? "").Replace("%", "").Trim(),
                                     System.Globalization.NumberStyles.Any,
                                     System.Globalization.CultureInfo.InvariantCulture, out pc)) continue;

                // 옵션라인 칸은 "1옵션" 이 보통이지만 "1,2옵션" 도 있다.
                // 그건 1번 칸과 2번 칸 양쪽에 붙는다는 뜻이다. 숫자만 뽑아
                // 붙이면 12 가 되어 rAthena 가 "Slot number 12" 로 거부한다.
                var slots = Regex.Matches(row[2] ?? "", @"\d+").Cast<Match>()
                                 .Select(x => int.Parse(x.Value))
                                 .Where(x => x >= 1 && x <= 5)
                                 .Distinct().ToList();
                if (slots.Count == 0) slots.Add(1);

                List<Row> lst;
                if (!res.TryGetValue(grp, out lst)) res[grp] = lst = new List<Row>();
                foreach (int slot in slots)
                    lst.Add(new Row { Slot = slot, Option = opt, Min = min, Max = max, Rate = (int)Math.Round(pc * 100) });
            }
            return res;
        }

        private static string Text(string s)
        {
            s = Regex.Replace(s, @"<[^>]+>", " ");
            s = System.Net.WebUtility.HtmlDecode(s);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        /// <summary>클라이언트 옵션 이름표 → (gnjoy 표기 → 상수 후보들).</summary>
        private static Dictionary<string, List<string>> LoadNameTable(string container, List<string> warn)
        {
            var res = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            string? found;
            byte[]? data = SourceFile.Read("", container, NameTblFiles, out found);
            if (data == null) return res;

            string lua = LubText.Read(data);
            foreach (Match m in Regex.Matches(lua, @"EnumVAR\.(\w+)\[1\]\]\s*=\s*""([^""]*)"""))
            {
                string cons = m.Groups[1].Value, tpl = m.Groups[2].Value;
                // gnjoy 는 서식 문자를 이렇게 바꿔 적는다
                foreach (string form in new[]
                {
                    Norm(tpl.Replace("%d%%", "%").Replace("%d", "증가")),
                    Norm(tpl.Replace("%d%%", "%").Replace("%d", "")),
                })
                {
                    if (form.Length == 0) continue;
                    List<string> lst;
                    if (!res.TryGetValue(form, out lst)) res[form] = lst = new List<string>();
                    if (!lst.Contains(cons, StringComparer.Ordinal)) lst.Add(cons);
                }
            }
            return res;
        }

        private static string Norm(string s) => Regex.Replace(s, @"\s+", " ").Trim();

        private static void Save(string path, string text, bool backup)
        {
            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            string orig = DbText.Read(path);
            if (orig.Contains("\r\n")) text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
            DbText.Write(path, text);
        }
    }
}
