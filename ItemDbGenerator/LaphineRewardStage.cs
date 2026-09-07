using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 라피네 합성 보상 채우기.
    ///
    /// gnjoy 공식 확률표를 읽어서
    ///   1. item_group_db.yml 에 보상 그룹을 만들고
    ///   2. src/map 에 IG_ 상수를 넣고
    ///   3. laphine_synthesis.yml 의 TODO_UNKNOWN_REWARD_GROUP 를 그 그룹으로 바꾸고
    ///      항목의 주석(#)을 푼다
    ///
    /// 보상 중 하나라도 서버 item_db 에 없으면 그 상자는 통째로 건너뛴다.
    /// 반쯤 맞는 보상표는 없는 것만 못하다.
    /// </summary>
    public static class LaphineRewardStage
    {
        private const char NL = (char)10;
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        public static void Run(string rathenaRoot, string luaPath, string cachePath,
                               string container, bool refresh, bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  6단계 — 라피네 보상 (gnjoy 공식 확률표)            ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string synth = Path.Combine(dbRe, "laphine_synthesis.yml");
            string groupF = Path.Combine(dbRe, "item_group_db.yml");
            if (!File.Exists(synth) || !File.Exists(groupF))
            {
                warn.Add("보상표: laphine_synthesis.yml / item_group_db.yml 이 없어 건너뜁니다.");
                return;
            }
            if (!File.Exists(luaPath))
            {
                warn.Add("보상표: itemInfo 가 없어 건너뜁니다.");
                return;
            }

            string? html = GnjoyRewards.Fetch(cachePath, refresh, log, warn);
            if (html == null) return;

            var boxes = GnjoyRewards.Parse(html);
            log.Add($"      확률표 상자 {boxes.Count}개 / 항목 {boxes.Sum(b => b.Value.Count):N0}");
            if (boxes.Count == 0) { warn.Add("보상표: 표를 읽지 못했습니다."); return; }

            // 클라이언트 이름표
            Dictionary<int, LuaItem> lua;
            try { lua = LuaItemInfo.Parse(luaPath); }
            catch (Exception ex) { warn.Add("보상표: itemInfo 파싱 실패 - " + ex.Message); return; }

            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            var idName = new Dictionary<int, string>();
            foreach (var kv in lua)
            {
                string n = LuaItemInfo.StripColor(kv.Value.DisplayName).Trim();
                if (n.Length == 0) continue;
                idName[kv.Key] = n;
                int prev;
                if (!byName.TryGetValue(n, out prev) || kv.Key < prev) byName[n] = kv.Key;
            }

            // 서버 아이템
            var id2aegis = new Dictionary<int, string>();
            var aegis2id = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in new[] { "item_db_usable.yml", "item_db_etc.yml", "item_db_equip.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                string s = DbText.Read(p);
                foreach (Match m in Regex.Matches(s, @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(\S+)"))
                {
                    int id = int.Parse(m.Groups[1].Value);
                    id2aegis[id] = m.Groups[2].Value;
                    aegis2id[m.Groups[2].Value] = id;
                }
            }

            string groupText = DbText.Read(groupF).Replace("\r\n", NL.ToString());
            var haveGroup = new HashSet<string>(
                Regex.Matches(groupText, @"(?m)^  - Group: (\S+)").Cast<Match>()
                     .Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);

            string[] lines = DbText.Read(synth).Split(NL);

            // ── 채울 대상 찾기 ──
            var plan = new List<(string Aegis, int Start, int End, string Group, List<(string A, int Rate, int Cnt)> Items)>();
            var skipped = new List<string>();

            for (int i = 0; i < lines.Length; i++)
            {
                var im = Regex.Match(lines[i], @"^#  - Item: (\S+)");
                if (!im.Success) continue;

                int end = i + 1;
                while (end < lines.Length && !Regex.IsMatch(lines[end], @"^#?  - Item:")) end++;

                // 채울 대상은 두 가지다.
                //   1. 이 툴이 남긴 TODO_UNKNOWN_REWARD_GROUP
                //   2. rAthena 가 실제 그룹 이름으로 적어놓고 통째로 주석 처리한 것
                //      (100579 펜던트 세공용 원석이 RewardGroup: PENDANTSTONEFORWORK 로
                //       적혀 있는데 그 그룹이 item_group_db 에 없어 막혀 있었다)
                // 둘 다 "그룹이 없어서 안 도는 항목" 이라 사정이 같다.
                bool todo = false;
                string declared = "";
                for (int j = i; j < end; j++)
                {
                    if (lines[j].Contains("TODO_UNKNOWN_REWARD_GROUP")) { todo = true; break; }
                    var rg = Regex.Match(lines[j], @"^#[ \t]+RewardGroup:[ \t]*(\S+)");
                    if (rg.Success) declared = rg.Groups[1].Value;
                }
                if (!todo && declared.Length > 0 && !haveGroup.Contains(declared)) todo = true;
                if (!todo) continue;

                string aegis = im.Groups[1].Value;
                int boxId;
                string kname;
                if (!aegis2id.TryGetValue(aegis, out boxId) || !idName.TryGetValue(boxId, out kname))
                    continue;

                List<GnjoyRewards.Reward> rows;
                if (!boxes.TryGetValue(kname, out rows)) continue;

                // 보상 이름 → 서버 AegisName. 하나라도 못 찾으면 포기.
                var items = new List<(string, int, int)>();
                bool ok = true;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    int rid;
                    string ag;
                    if (!byName.TryGetValue(r.Name, out rid) || !id2aegis.TryGetValue(rid, out ag))
                    { ok = false; break; }
                    if (!seen.Add(ag)) continue;
                    items.Add((ag, GnjoyRewards.Rate(r.Percent), r.Count));
                }
                if (!ok || items.Count == 0)
                {
                    skipped.Add($"{aegis} ({kname}) - 보상 중 item_db 에 없는 것이 있음");
                    continue;
                }

                // 이미 적혀 있는 이름을 그대로 쓴다. 안 그러면 주석 안의 참조가 어긋난다.
                string gname = declared.Length > 0 ? declared : aegis.ToUpperInvariant();
                if (haveGroup.Contains(gname))
                {
                    skipped.Add($"{aegis} - 그룹 {gname} 이 이미 있음");
                    continue;
                }
                plan.Add((aegis, i, end, gname, items));
            }

            // ── 손으로 확인해 적어둔 보상 (laphine_rewards.txt) ──
            //
            // gnjoy 표에 없는 상자는 여기서 채운다. 모카다스 석판 24종처럼
            // 공식 확률표에 아예 안 실린 것들이 있다.
            int manualCount = 0;
            var manual = LoadManualRewards(log, warn);

            // 설명문이 결과물을 대놓고 지목하는 상자는 자동으로 채운다.
            // 손으로 적어둔 표가 있으면 그쪽이 우선이다.
            foreach (var kv in AutoRewards(lines, aegis2id, lua, byName, id2aegis, log, warn))
                if (!manual.ContainsKey(kv.Key)) manual[kv.Key] = new List<string> { kv.Value };

            if (manual.Count > 0)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    var im = Regex.Match(lines[i], @"^#  - Item: (\S+)");
                    if (!im.Success) continue;
                    string aegis = im.Groups[1].Value;

                    List<string> want;
                    if (!manual.TryGetValue(aegis, out want)) continue;
                    if (plan.Any(p => p.Aegis == aegis)) continue;      // gnjoy 가 이미 채웠다

                    int end = i + 1;
                    while (end < lines.Length && !Regex.IsMatch(lines[end], @"^#?  - Item:")) end++;

                    bool todo = false;
                    for (int j = i; j < end; j++)
                        if (lines[j].Contains("TODO_UNKNOWN_REWARD_GROUP")) { todo = true; break; }
                    if (!todo) continue;

                    // 보상이 전부 item_db 에 있어야 넣는다
                    var items = new List<(string, int, int)>();
                    bool ok = true;
                    int rate = 10000 / want.Count;
                    foreach (string a in want)
                    {
                        if (!id2aegis.Values.Contains(a, StringComparer.OrdinalIgnoreCase)) { ok = false; break; }
                        items.Add((a, rate, 1));
                    }
                    if (!ok)
                    {
                        warn.Add($"보상표(수동): {aegis} - 보상 중 item_db 에 없는 것이 있음");
                        continue;
                    }

                    string gname = aegis.ToUpperInvariant();
                    if (haveGroup.Contains(gname)) continue;

                    plan.Add((aegis, i, end, gname, items));
                    manualCount++;
                }
                if (manualCount > 0) log.Add($"      gnjoy 표 밖에서 {manualCount}개 (설명문 / laphine_rewards.txt)");
            }

            log.Add($"      채울 수 있는 상자 {plan.Count}개" +
                    (skipped.Count > 0 ? $" / 건너뜀 {skipped.Count}개" : ""));
            foreach (var p in plan)
                log.Add($"        {p.Aegis,-26} {p.Group} (보상 {p.Items.Count}종)");
            foreach (string s in skipped.Take(10)) warn.Add("보상표: " + s);

            if (plan.Count == 0)
            {
                if (dryRun)
                {
                    log.Add("      ※ 미리보기라 3단계가 laphine_synthesis.yml 을 아직 안 썼습니다.");
                    log.Add("         채울 대상은 3단계가 만드는 TODO 항목이라 여기선 0 으로 나옵니다.");
                    log.Add("         [적용] 으로 돌리면 정상 동작합니다.");
                }
                return;
            }
            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            // ── laphine_synthesis.yml : 주석 풀고 RewardGroup 채우기 ──
            var touched = new HashSet<int>();
            foreach (var p in plan)
                for (int j = p.Start; j < p.End; j++) touched.Add(j);

            var outp = new List<string>(lines.Length);
            var groupOf = new Dictionary<int, string>();
            foreach (var p in plan)
                for (int j = p.Start; j < p.End; j++) groupOf[j] = p.Group;

            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (touched.Contains(i))
                {
                    if (l.StartsWith("#")) l = l.Substring(1);
                    // 후보 추정 주석은 확정됐으니 지운다
                    if (l.TrimStart().StartsWith("# 보상 후보")) continue;
                    l = l.Replace("TODO_UNKNOWN_REWARD_GROUP", groupOf[i]);
                    // 머리줄의 "RewardGroup 미정" 안내를 뺀다
                    l = Regex.Replace(l, @"\s*#\s*RewardGroup 미정\s*(\|)?", " # ");
                    l = Regex.Replace(l, @"\s+#\s*$", "");
                }
                outp.Add(l);
            }
            Save(synth, string.Join(NL.ToString(), outp), backup, DbText.Cp949);
            log.Add("      저장: db/re/laphine_synthesis.yml");

            // ── 랜덤옵션 그룹 ──
            //
            // 보상만 넣으면 물건은 나오는데 옵션이 하나도 안 붙는다.
            // 100579 펜던트 세공용 원석 설명이 "랜덤옵션을 2종 부여할 수 있다" 인데
            // 실제로 안 붙던 게 이것 때문이다. 확률표에 1옵션·2옵션 풀이 있다.
            var optOf = BuildOptionGroups(rathenaRoot, container, html, plan.Select(x => x.Aegis).ToList(),
                                          idName, aegis2id, backup, log, warn);

            // ── item_group_db.yml : 그룹 추가 ──
            var sb = new StringBuilder(groupText.TrimEnd(NL));
            foreach (var p in plan)
            {
                sb.Append(NL).Append("  - Group: ").Append(p.Group).Append(NL);
                sb.Append("    SubGroups:").Append(NL);
                sb.Append("      - SubGroup: 1").Append(NL);
                sb.Append("        List:").Append(NL);
                int idx = 0;
                foreach (var it in p.Items)
                {
                    sb.Append("          - Index: ").Append(idx++).Append(NL);
                    sb.Append("            Item: ").Append(it.A).Append(NL);
                    if (it.Cnt != 1) sb.Append("            Amount: ").Append(it.Cnt).Append(NL);
                    sb.Append("            Rate: ").Append(it.Rate).Append(NL);
                    string og;
                    if (optOf.TryGetValue(p.Aegis, out og))
                        sb.Append("            RandomOptionGroup: ").Append(og).Append(NL);
                }
            }
            sb.Append(NL);
            Save(groupF, sb.ToString(), backup, DbText.Cp949);
            log.Add($"      저장: db/re/item_group_db.yml (그룹 {plan.Count}개 추가)");

            // ── src/map : IG_ 상수 ──
            AddConstants(rathenaRoot, plan.Select(p => "IG_" + p.Group).ToList(), backup, log, warn);

            // 3단계가 "RewardGroup 미정" 으로 남긴 경고 중 방금 채운 것은 지운다.
            // 그대로 두면 이미 해결된 상자를 계속 경고하는 꼴이 된다.
            foreach (var p in plan)
            {
                string needle = p.Aegis + " (";
                warn.RemoveAll(w => w.StartsWith("라피네: ", StringComparison.Ordinal)
                                    && w.Contains(needle)
                                    && w.Contains("RewardGroup 미정"));
            }
        }

        /// <summary>
        /// 확률표의 뚝딱상자 랜덤옵션을 item_randomopt_group.yml 에 넣는다.
        /// 상자 AegisName → 그 상자가 쓸 그룹 이름을 돌려준다.
        ///
        /// 한글 옵션명을 rAthena 상수로 옮기는 건 10단계와 같은 방법이다
        /// (클라이언트 addrandomoptionnametable.lub). 상수가 갈리는 이름이 하나라도
        /// 들어 있으면 그 상자는 만들지 않는다 — 잘못 고르면 엉뚝한 옵션이 붙는데
        /// 서버는 조용하다.
        /// </summary>
        private static Dictionary<string, string> BuildOptionGroups(
            string rathenaRoot, string container, string html, List<string> aegisList,
            Dictionary<int, string> idName, Dictionary<string, int> aegis2id,
            bool backup, List<string> log, List<string> warn)
        {
            var res = new Dictionary<string, string>(StringComparer.Ordinal);
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string grpF = Path.Combine(dbRe, "item_randomopt_group.yml");
            string optF = Path.Combine(dbRe, "item_randomopt_db.yml");
            if (!File.Exists(grpF) || !File.Exists(optF)) return res;

            var pools = GnjoyRewards.ParseOptions(html);
            if (pools.Count == 0) return res;

            var ko2opt = RandomOptionStage.LoadNameTable(container, warn);
            if (ko2opt.Count == 0)
            {
                warn.Add("보상표: addrandomoptionnametable 을 못 읽어 랜덤옵션을 못 넣습니다.");
                return res;
            }
            // gnjoy 는 백분율 서식을 때때로 통채로 지우고 쓴다.
            //   클라이언트 "공격속도 증가(공격 후딜레이 %d%% 감소)"
            //   gnjoy     "공격속도 증가(공격 후딜레이 감소)"
            // 그래서 "%" 를 미리 때어낸 보조 대조표를 따로 둔다.
            // 본 대조표가 먼저고, 거기서 못 찾을 때만 이걸 본다.
            // 이쪽에서 둘 이상으로 갈리면 그냥 포기한다.
            var alt = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var kv in ko2opt)
            {
                string k = Regex.Replace(kv.Key.Replace("%", ""), @"\s+", " ").Trim();
                if (k.Length == 0 || ko2opt.ContainsKey(k)) continue;
                List<string> lst;
                if (!alt.TryGetValue(k, out lst)) alt[k] = lst = new List<string>();
                foreach (string c in kv.Value) if (!lst.Contains(c)) lst.Add(c);
            }

            var known = new HashSet<string>(
                Regex.Matches(DbText.Read(optF), @"(?m)^    Option: (\S+)")
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.Ordinal);

            string text = DbText.Read(grpF).Replace("\r\n", NL.ToString());
            var have = new HashSet<string>(
                Regex.Matches(text, @"(?m)^    Group: (\S+)")
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);
            int nextId = Regex.Matches(text, @"(?m)^  - Id: (\d+)")
                              .Cast<Match>().Select(m => int.Parse(m.Groups[1].Value))
                              .DefaultIfEmpty(0).Max() + 1;

            var sb = new StringBuilder(text.TrimEnd(NL));
            int made = 0;
            foreach (string aegis in aegisList)
            {
                int id;
                string kname;
                if (!aegis2id.TryGetValue(aegis, out id) || !idName.TryGetValue(id, out kname)) continue;
                List<GnjoyRewards.OptRow> rows;
                if (!pools.TryGetValue(kname, out rows) || rows.Count == 0) continue;

                string gname = aegis.ToUpperInvariant() + "_OPT";
                if (have.Contains(gname)) { res[aegis] = gname; continue; }

                var conv = new List<(int Slot, string Opt, int Min, int Max, int Rate)>();
                string bad = "";
                foreach (var r in rows)
                {
                    List<string> cand;
                    if (!ko2opt.TryGetValue(r.Name, out cand)
                        && !alt.TryGetValue(Regex.Replace(r.Name, @"\s+", " ").Trim(), out cand))
                    { bad = "이름표에 없는 옵션 '" + r.Name + "'"; break; }
                    if (cand.Count > 1)
                    { bad = "상수가 갈리는 옵션 '" + r.Name + "'"; break; }
                    if (!known.Contains(cand[0]))
                    { bad = "item_randomopt_db 에 없는 " + cand[0]; break; }
                    conv.Add((r.Slot, cand[0], r.Min, r.Max, r.Rate));
                }
                if (bad.Length > 0)
                {
                    warn.Add("보상표: " + aegis + " 랜덤옵션을 만들지 못했습니다 - " + bad);
                    continue;
                }

                sb.Append(NL).Append("  - Id: ").Append(nextId++).Append(NL);
                sb.Append("    Group: ").Append(gname).Append(NL);
                sb.Append("    Slots:").Append(NL);
                foreach (var g in conv.GroupBy(x => x.Slot).OrderBy(x => x.Key))
                {
                    sb.Append("      - Slot: ").Append(g.Key).Append(NL);
                    sb.Append("        Options:").Append(NL);
                    foreach (var o in g)
                    {
                        sb.Append("          - Option: ").Append(o.Opt).Append(NL);
                        sb.Append("            MinValue: ").Append(o.Min).Append(NL);
                        sb.Append("            MaxValue: ").Append(o.Max).Append(NL);
                        sb.Append("            Chance: ").Append(o.Rate).Append(NL);
                    }
                }
                res[aegis] = gname; made++;
                log.Add("        랜덤옵션 " + gname + " (" + conv.Count + "줄 / "
                        + conv.Select(x => x.Slot).Distinct().Count() + "칸)");
            }

            if (made > 0)
            {
                sb.Append(NL);
                Save(grpF, sb.ToString(), backup, DbText.Cp949);
                log.Add("      저장: db/re/item_randomopt_group.yml (그룹 " + made + "개 추가)");
            }
            return res;
        }

        /// <summary>
        /// itemdb.cpp 는 "IG_" + 그룹이름 을 script_get_constant 로 찾는다.
        /// 상수가 없으면 새 그룹은 로딩 때 통째로 무시된다.
        /// </summary>
        private static void AddConstants(string root, List<string> names, bool backup,
                                         List<string> log, List<string> warn)
        {
            string hpp = Path.Combine(root, "src", "map", "itemdb.hpp");
            string cst = Path.Combine(root, "src", "map", "script_constants.hpp");
            if (!File.Exists(hpp) || !File.Exists(cst))
            {
                warn.Add("보상표: src/map 을 못 찾아 IG_ 상수를 넣지 못했습니다. 그룹이 무시됩니다.");
                return;
            }

            string hRaw = DbText.Read(hpp);
            string h = hRaw.Replace("\r\n", NL.ToString());
            var add = names.Where(n => !Regex.IsMatch(h, @"(?m)^\s*" + Regex.Escape(n) + @"\s*,\s*$")).ToList();
            if (add.Count > 0)
            {
                var mMax = Regex.Match(h, @"(?m)^([ \t]*)IG_MAX[ \t]*$");
                if (!mMax.Success) warn.Add("보상표: itemdb.hpp 에서 IG_MAX 를 찾지 못했습니다.");
                else
                {
                    string ind = mMax.Groups[1].Value;
                    h = h.Substring(0, mMax.Index)
                      + string.Concat(add.Select(n => ind + n + "," + NL))
                      + h.Substring(mMax.Index);
                    Save(hpp, KeepEol(hRaw, h), backup, Cp949);
                    log.Add($"      src/map/itemdb.hpp: 상수 {add.Count}개 추가");
                }
            }

            string cRaw = DbText.Read(cst);
            string c = cRaw.Replace("\r\n", NL.ToString());
            var add2 = names.Where(n => !c.Contains("export_constant(" + n + ")")).ToList();
            if (add2.Count > 0)
            {
                var all = Regex.Matches(c, @"(?m)^([ \t]*)export_constant\(IG_\w+\);[ \t]*$");
                if (all.Count == 0) warn.Add("보상표: script_constants.hpp 에서 IG_ export 를 찾지 못했습니다.");
                else
                {
                    var last = all[all.Count - 1];
                    string ind = last.Groups[1].Value;
                    int at = last.Index + last.Length;
                    if (at < c.Length && c[at] == NL) at++;
                    c = c.Substring(0, at)
                      + string.Concat(add2.Select(n => ind + "export_constant(" + n + ");" + NL))
                      + c.Substring(at);
                    Save(cst, KeepEol(cRaw, c), backup, Cp949);
                    log.Add($"      src/map/script_constants.hpp: export {add2.Count}개 추가");
                    log.Add("      ※ 서버 재컴파일이 필요합니다.");
                }
            }
        }


        /// <summary>
        /// 원본이 CRLF 였으면 CRLF 로 되돌린다.
        ///
        /// 저장소가 core.autocrlf=true 라 src 의 소스 파일은 작업본에서 CRLF 다.
        /// 읽을 때 LF 로 정규화해 놓고 그대로 저장하면 파일 전체 줄바꿈이 바뀌어
        /// 손대지 않은 줄까지 전부 diff 에 뜬다.
        /// </summary>
        private static string KeepEol(string original, string text)
        {
            return original.Contains("\r\n") ? text.Replace("\n", "\r\n") : text;
        }

        private static void Save(string path, string text, bool backup, Encoding enc)
        {
            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            File.WriteAllText(path, text, enc);
        }

        /// <summary>
        /// laphine_rewards.txt — 사람이 확인해 적어둔 상자별 보상.
        ///
        /// 클라이언트에도 gnjoy 표에도 없는 상자가 있다. 모카다스 석판 24종이
        /// 그렇다. 추측으로 채우면 서버가 조용히 엉뚱한 물건을 주므로, 근거를
        /// 확인한 것만 이 파일에 적어서 쓴다.
        ///
        /// 한 상자에 여러 줄을 적으면 그만큼 균등 확률로 나눈다.
        /// </summary>
        private static Dictionary<string, List<string>> LoadManualRewards(
            List<string> log, List<string> warn)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            string p = DataFile.Path("laphine_rewards.txt");
            if (!File.Exists(p)) return map;

            foreach (string raw in File.ReadAllLines(p, new UTF8Encoding(false)))
            {
                string l = raw;
                int h = l.IndexOf('#');
                if (h >= 0) l = l.Substring(0, h);
                l = l.Trim();
                if (l.Length == 0) continue;

                var parts = Regex.Split(l, @"\s+");
                if (parts.Length < 2) continue;

                List<string> lst;
                if (!map.TryGetValue(parts[0], out lst)) map[parts[0]] = lst = new List<string>();
                if (!lst.Contains(parts[1], StringComparer.OrdinalIgnoreCase)) lst.Add(parts[1]);
            }
            if (map.Count > 0) log.Add($"      수동 보상표 {map.Count}개 상자 (laphine_rewards.txt)");
            return map;
        }

        /// <summary>
        /// 설명문이 결과물을 대놓고 지목하는 상자만 자동으로 채운다.
        ///
        ///   "성물과 뒤틀린 마력을 섞어 강한 힘을 방출하는
        ///    모카다스 에이사의 제작법이 적혀있는 석판."
        ///        → 모카다스 에이사 (590063 Mocadas_Hall)
        ///
        /// 왜 이 문구만 쓰나. 설명문 전체를 훑는 일반 추정은 못 믿는다.
        /// 이미 보상이 확정된 상자로 재보면 후보가 하나로 좁혀진 10건 중
        /// 1건이 틀렸다(90%). Hasty_Mix 는 설명문이 결과가 아니라 재료를
        /// 말하고 있었다. 보상이 틀리면 서버가 조용히 엉뚱한 물건을 준다.
        /// 없느니만 못하다.
        ///
        /// "~의 제작법이 적혀있는" 은 문법적으로 결과물을 가리킨다.
        /// 재료를 이렇게 쓰지 않는다. 그래서 이 형태만 자동 적용한다.
        ///
        /// 안전장치 둘.
        ///   1. 그 이름이 서버 아이템 하나에만 걸릴 것
        ///   2. 두 상자가 같은 결과를 지목하면 둘 다 버리고 경고한다.
        ///      실제로 모카다스 석판 2·3·4 번은 한글 설명문이 1번 것을 복붙해
        ///      놔서 넷이 같은 아이템을 가리킨다. 그건 클라이언트 자료가 깨진
        ///      것이라 자동으로는 못 푼다. laphine_rewards.txt 로 덮어쓴다.
        /// </summary>
        private static Dictionary<string, string> AutoRewards(
            string[] lines,
            Dictionary<string, int> aegis2id,
            Dictionary<int, LuaItem> lua,
            Dictionary<string, int> byName,
            Dictionary<int, string> id2aegis,
            List<string> log, List<string> warn)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lua.Count == 0) return result;

            // 아이템 이름에 공백이 들어가서("모카다스 에이사") 한 번에 못 자른다.
            // 문구 앞을 통째로 잡은 뒤, 뒤에서부터 단어를 하나씩 붙여가며
            // 실제로 존재하는 이름이 나오는 지점을 찾는다.
            // 결과물을 대놓고 지목하는 문구만 쓴다. 이미 보상이 확정된 상자로
            // 재보면 셋 다 100% 다 (24/24, 36/36, 5/5).
            //   "모카다스 에이사의 제작법이 적혀있는 석판"
            //   "프리덤 스틱을 개방된 프리덤 스틱으로 개조해주는 큐브"
            //   "... 조합하면, 익스피리언스 쉴드 쉐도우가 나옵니다"
            //   "야수의 가죽 신발을 제작할 수 있는 조합법이 ..."  (표본은 없지만 같은 어법)
            var rxs = new[]
            {
                new Regex(@"([^,\.
]{1,60})의 제작법이 적혀있는"),
                new Regex(@"(?:을|를)\s*([^,\.
]{1,60}?)(?:으로|로) 개조해주는"),
                new Regex(@"조합하면,?\s*([^,\.
]{1,60}?)(?:이|가) 나옵니다"),
                new Regex(@"([^,\.
]{1,60}?)(?:을|를) 제작할 수 있는"),
            };
            var cand = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var claims = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < lines.Length; i++)
            {
                var im = Regex.Match(lines[i], @"^#  - Item: (\S+)");
                if (!im.Success) continue;

                int end = i + 1;
                while (end < lines.Length && !Regex.IsMatch(lines[end], @"^#?  - Item:")) end++;
                bool todo = false;
                for (int j = i; j < end; j++)
                    if (lines[j].Contains("TODO_UNKNOWN_REWARD_GROUP")) { todo = true; break; }
                if (!todo) continue;

                string aegis = im.Groups[1].Value;
                int boxId;
                LuaItem li;
                if (!aegis2id.TryGetValue(aegis, out boxId) || !lua.TryGetValue(boxId, out li)) continue;

                string dtext = LuaItemInfo.StripColor(li.DescJoined);
                Match? m = null;
                foreach (var r in rxs)
                {
                    var mm = r.Match(dtext);
                    if (mm.Success) { m = mm; break; }
                }
                if (m == null) continue;

                var tok = m.Groups[1].Value.Trim().Split(' ');
                int rid = 0;
                string? ra = null;
                for (int take = 1; take <= Math.Min(5, tok.Length); take++)
                {
                    string nm = string.Join(" ", tok.Skip(tok.Length - take));
                    if (nm.Length < 4) continue;
                    int cid;
                    string ca;
                    if (byName.TryGetValue(nm, out cid) && id2aegis.TryGetValue(cid, out ca))
                    { rid = cid; ra = ca; }        // 더 긴 이름이 이기게 끝까지 본다
                }
                if (ra == null) continue;

                cand[aegis] = ra;
                List<string> who;
                if (!claims.TryGetValue(ra, out who)) claims[ra] = who = new List<string>();
                who.Add(aegis);
            }
            if (cand.Count == 0) return result;

            var conflicted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in claims)
                if (kv.Value.Count > 1)
                    foreach (string a in kv.Value) conflicted.Add(a);

            foreach (var kv in cand)
                if (!conflicted.Contains(kv.Key)) result[kv.Key] = kv.Value;

            if (result.Count > 0) log.Add($"      설명문에서 보상 확정 {result.Count}개");
            foreach (string a in conflicted)
                warn.Add($"보상표(자동): {a} - 설명문이 다른 상자와 같은 결과를 가리킵니다. "
                         + "클라이언트 설명이 복붙된 것으로 보입니다. 확인 필요");
            return result;
        }
    }
}
