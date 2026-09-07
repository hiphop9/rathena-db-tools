using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 상자 구성품을 클라이언트(kRO) 기준으로 맞춘다.
    ///
    /// 하는 일
    ///   1. getgroupitem(IG_X) 를 부르는데 그 그룹이 item_group_db 에 아예 없으면 만든다.
    ///      없으면 서버가 "Invalid group id" 를 내고 상자를 까도 아무것도 안 나온다.
    ///      실제로 105617 에피소드 19-21 보스 카드첩이 그랬다.
    ///   2. 루아에 있는데 서버에 없는 구성품을 넣는다.
    ///   3. 서버에만 있고 루아에 없는 구성품은 <b>지우지 않고 주석 처리한다.</b>
    ///
    /// 3번을 지우지 않는 이유가 있다. 617 오래된 보라색 상자 612종, 603 오래된
    /// 파란상자 186종처럼 rAthena 가 예전 에피소드부터 쌓아온 목록이 있다.
    /// kRO 현재 클라이언트는 그 목록을 줄여 놨다. 어느 쪽도 "틀린" 게 아니라
    /// 시대가 다른 것이라, 지우면 되돌릴 근거가 사라진다. 주석으로 남기면
    /// 동작은 kRO 를 따르면서 원래 뭐가 있었는지는 파일에 그대로 남는다.
    ///
    /// <b>서브그룹은 함부로 늘리지 않는다.</b> itemdb.cpp:3271 을 보면 서브그룹
    /// 하나마다 한 번씩 굴린다. 서브그룹을 하나 더 만들면 상자가 주는 개수가
    /// 하나 늘어난다. 그래서 루아의 group 번호가 서버에 없을 때는 새로 만들지
    /// 않고, 내용이 겹치는 서버 서브그룹을 찾아 <b>번호만 루아에 맞춰 고쳐</b> 쓴다.
    /// 12818 고급 무기상자가 그렇다 — 루아는 group 6, 서버는 SubGroup 1 인데
    /// 182종 중 181종이 같다. 같은 웅덩이를 번호만 다르게 적어둔 것이다.
    /// 번호 자체에는 뜻이 없다. 로더는 0 도 특별 취급하지 않고, 굴리는 방식은
    /// Algorithm 으로만 정해진다 (itemdb.cpp:3564).
    ///
    /// 넣을 때 두 가지를 서버 쪽에 맞춘다.
    ///   Index — 서브그룹마다 0 부터 매겨져 있다. 이어서 번호를 준다. 주석 처리한
    ///           번호는 비워둔 채 넘어간다. 그 서브그룹 안에서 겹치지만 않으면 되고
    ///           연속일 필요는 없다.
    ///   Rate  — 서버와 루아의 눈금이 다르다 (서버 1 / 루아 10). 루아 값을
    ///           그대로 넣으면 새 항목만 확률이 10배가 된다. 그래서 그 서브그룹에
    ///           가장 많이 쓰인 Rate 를 따라간다. 루아는 한 상자 안에서 prob 이
    ///           대체로 균일하므로 "보통 항목과 같은 무게" 로 넣는 셈이다.
    ///
    /// 2단계는 "서버에 없는 아이템" 만 만든다. 그래서 예전부터 서버에 있던
    /// 상자는 아무도 안 건드렸다. 401176 의 빈 Script 와 같은 구조의 구멍이다.
    /// </summary>
    public static class FillGroupStage
    {
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        /// <summary>기존 그룹 안의 서브그룹 하나.</summary>
        private sealed class Sub
        {
            public int No;
            public int HeadAt, HeadLen;       // "      - SubGroup: N" 줄
            public int AlgAt = -1, AlgLen;    // "        Algorithm: X" 줄. 없으면 -1
            public string Alg = "";           // 적혀 있는 Algorithm 값. 없으면 빈 문자열
            public int BlockAt, BlockLen;     // 서브그룹 전체
            public int InsertAt;              // List 의 마지막 항목 바로 뒤
            public int NextIndex;
            public string Rate = "";          // 그 서브그룹에서 가장 많이 쓰인 Rate. 없으면 빈 문자열
            public readonly HashSet<int> Has = new HashSet<int>();

            /// <summary>구성품 한 줄뭉치(- Index: … Rate: …)의 파일 내 범위.</summary>
            public readonly List<(int at, int len, int id, int rateAt, int rateLen)> Entries
                = new List<(int, int, int, int, int)>();
        }

        /// <summary>파일에 가할 손질 하나. body 가 있으면 끼우기, 없으면 주석 처리.</summary>
        private readonly struct Op
        {
            public readonly int At, Len;
            public readonly string? Body;
            public Op(int at, int len, string? body) { At = at; Len = len; Body = body; }
        }

        public static void Run(string rathenaRoot, string packagePath,
                               bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string gPath = Path.Combine(dbRe, "item_group_db.yml");
            if (!File.Exists(gPath) || !File.Exists(packagePath)) return;

            Dictionary<int, List<PackageEntry>> pkg;
            try { pkg = PackageItem.Parse(packagePath); }
            catch { return; }
            if (pkg.Count == 0) return;

            var n2i = new Dictionary<string, int>();
            var i2n = new Dictionary<int, string>();
            var blocks = new Dictionary<int, string>();
            var nameOf = new Dictionary<int, string>();
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                foreach (Match m in Regex.Matches(DbText.Read(p),
                             // Name 줄이 없는 아이템이 109개 있다(1000565 SS_Charm 은
                             // AegisName 다음이 바로 Buy 다). Name 을 필수로 두면 그
                             // 109개가 빠져서 그 아이템을 담은 그룹이 비어 보인다.
                             @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(\S+)\r?\n((?:(?!^  - Id: ).)*)",
                             RegexOptions.Singleline))
                {
                    int id = int.Parse(m.Groups[1].Value);
                    n2i[m.Groups[2].Value] = id;
                    i2n[id] = m.Groups[2].Value;
                    blocks[id] = m.Groups[3].Value;
                    var nm = Regex.Match(m.Groups[3].Value, @"(?m)^    Name: (.*)$");
                    nameOf[id] = nm.Success ? nm.Groups[1].Value.Trim().Trim('"') : "";
                }
            }
            if (blocks.Count == 0) return;

            string gtext = DbText.Read(gPath);
            string eol = gtext.Contains("\r\n") ? "\r\n" : "\n";

            var byGroup = ReadGroups(gtext, n2i);

            var newGroups = new List<string>();
            var ops = new List<Op>();
            var addedRows = new List<(int box, int n)>();
            var hidRows = new List<(int box, int n)>();
            var renamed = new List<string>();
            var algChanged = new List<string>();
            int lost = 0;

            // 그룹 하나를 두 상자가 같이 쓰는 경우가 있다 (12623·12818 → IG_ADVANCED_WEAPONS_BOX).
            // 두 번 손대면 같은 걸 두 번 끼운다.
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in pkg.OrderBy(x => x.Key))
            {
                int box = kv.Key;
                if (!blocks.TryGetValue(box, out string? blk)) continue;

                var call = Regex.Match(blk, @"getgroupitem\(\s*IG_(\w+)\s*\)");
                if (!call.Success) continue;
                string gname = call.Groups[1].Value;
                if (!done.Add(gname)) continue;

                var rows = kv.Value.Where(x => i2n.ContainsKey(x.Id)).ToList();
                if (rows.Count == 0) continue;
                lost += kv.Value.Count - rows.Count;

                if (!byGroup.TryGetValue(gname, out List<Sub>? subs))
                {
                    newGroups.Add(Build(gname, rows, i2n, eol));
                    log.Add($"      새 그룹 IG_{gname} — {box} \"{Name(nameOf, box)}\" "
                            + $"구성품 {rows.Select(x => x.Id).Distinct().Count()}종");
                    continue;
                }

                // 루아 group 번호 → 그 번호에 든 아이템들
                var luaBy = rows.GroupBy(x => x.Group)
                                .ToDictionary(x => x.Key,
                                              x => x.GroupBy(r => r.Id).Select(r => r.First()).ToList());

                var pair = MapSubGroups(luaBy, subs);
                var usedSubs = new HashSet<Sub>(pair.Values);

                // 짝 못 찾은 서버 서브그룹은 통째로 주석 처리한다. 다만 그러고 나서
                // 살아남는 서브그룹이 하나도 없으면 손대지 않는다. "SubGroups:" 밑이
                // 통째로 주석이 되면 그룹이 빈 껍데기가 되고, 상자를 까도 아무것도
                // 안 나온다. 짝지은 것도 없고 새로 만들 것도 없으면 그 상황이다.
                var orphan = subs.Where(s => !usedSubs.Contains(s)).ToList();
                var newLua = luaBy.Keys.Where(k => !pair.ContainsKey(k)).ToList();
                if (usedSubs.Count == 0 && newLua.Count == 0)
                {
                    warn.Add($"상자그룹: IG_{gname} ({box} \"{Name(nameOf, box)}\") 는 "
                             + "클라이언트와 겹치는 구성품이 없어 건드리지 않았습니다");
                    continue;
                }

                var groupOps = new List<Op>();
                int add = 0, hid = 0;

                // 살아남는 서브그룹에 이미 있는 아이템만 "있다" 로 친다. 12104 처럼
                // 루아는 서브그룹 6, 서버는 1 에 같은 화살을 둔 경우를 막기 위한 것이다.
                // 주석 처리될 서브그룹까지 세면 안 된다. 그걸 세면 "이미 있으니 안
                // 넣는다" 로 넘어간 뒤 원본이 주석 처리돼서 그룹이 통째로 빈다.
                var already = new HashSet<int>(subs.Where(usedSubs.Contains).SelectMany(x => x.Has));

                foreach (var lg in luaBy.OrderBy(x => x.Key))
                {
                    if (!pair.TryGetValue(lg.Key, out Sub? s)) continue;

                    var luaIds = new HashSet<int>(lg.Value.Select(x => x.Id));
                    bool toAll = s.No != lg.Key && lg.Key == 0 && s.Alg != "All";

                    if (s.No != lg.Key)
                    {
                        groupOps.Add(new Op(s.HeadAt, s.HeadLen, "      - SubGroup: " + lg.Key));
                        renamed.Add($"IG_{gname} SubGroup {s.No} → {lg.Key}");

                        // 번호가 0 이냐 아니냐로 주는 방식이 갈린다. 서버 3,171개
                        // 그룹에서 SubGroup 0 은 예외 없이 Algorithm: All ("무조건
                        // 준다") 이고, 나머지는 웅덩이에서 하나를 굴린다. 번호만
                        // 바꾸고 Algorithm 을 그대로 두면 뜻이 어긋난다.
                        if (toAll)
                        {
                            string line = "        Algorithm: All";
                            groupOps.Add(s.AlgAt >= 0 ? new Op(s.AlgAt, s.AlgLen, line)
                                                      : new Op(s.HeadAt + s.HeadLen, 0, eol + line));
                            algChanged.Add($"IG_{gname} SubGroup {lg.Key} — 확정 지급으로");

                            // Algorithm: All 과 Rate 는 같이 못 쓴다. 로더가
                            // "Item cannot have a rate with All algorithm" 을 내고
                            // Rate 를 0 으로 되돌린다 (itemdb.cpp:3656).
                            //
                            // 이건 주석으로 남기지 않고 지운다. 다른 데서 주석을
                            // 쓰는 건 "어느 아이템을 넣을까" 처럼 판단이 걸린
                            // 것이라 근거를 남겨둬야 해서다. All 밑의 Rate 는
                            // 그냥 틀린 문법이라 남길 게 없다.
                            //
                            // 통째로 주석 처리될 항목은 건드리지 않는다 — 바깥
                            // 주석과 범위가 겹쳐서 글자 수가 어긋난다.
                            foreach (var e in s.Entries.Where(x => x.rateAt >= 0
                                                                   && luaIds.Contains(x.id)))
                            {
                                // 줄바꿈까지 같이 지워야 빈 줄이 안 남는다
                                int at = e.rateAt, len = e.rateLen;
                                while (at > 0 && (gtext[at - 1] == '\n' || gtext[at - 1] == '\r'))
                                { at--; len++; }
                                groupOps.Add(new Op(at, len, ""));
                            }
                        }
                        else if (lg.Key != 0 && s.Alg == "All")
                        {
                            groupOps.Add(new Op(s.AlgAt, s.AlgLen, null));
                            algChanged.Add($"IG_{gname} SubGroup {lg.Key} — 확률 지급으로");
                        }
                    }

                    var miss = lg.Value.Where(r => !already.Contains(r.Id)).ToList();
                    if (miss.Count > 0)
                    {
                        var sb = new StringBuilder();
                        foreach (var r in miss)
                        {
                            sb.Append(eol).Append("          - Index: ").Append(s.NextIndex++);
                            sb.Append(eol).Append("            Item: ").Append(i2n[r.Id]);
                            // Algorithm: All 로 바뀌는 서브그룹에는 Rate 를 넣지 않는다
                            if (s.Rate.Length > 0 && !toAll && !(lg.Key == 0 && s.Alg == "All"))
                                sb.Append(eol).Append("            Rate: ").Append(s.Rate);
                            already.Add(r.Id);
                        }
                        groupOps.Add(new Op(s.InsertAt, 0, sb.ToString()));
                        add += miss.Count;
                    }

                    foreach (var e in s.Entries.Where(x => !luaIds.Contains(x.id)))
                    {
                        groupOps.Add(new Op(e.at, e.len, null));
                        hid++;
                    }
                }

                // kRO 가 웅덩이를 하나 더 늘린 경우다. 이때만 서브그룹을 새로 만든다.
                foreach (int lgNo in newLua)
                {
                    var miss = luaBy[lgNo].Where(r => !already.Contains(r.Id)).ToList();
                    if (miss.Count == 0) continue;
                    var nb = new StringBuilder();
                    nb.Append(eol).Append("      - SubGroup: ").Append(lgNo);
                    if (lgNo == 0) nb.Append(eol).Append("        Algorithm: All");
                    nb.Append(eol).Append("        List:");
                    int j = 0;
                    foreach (var r in miss)
                    {
                        nb.Append(eol).Append("          - Index: ").Append(j++);
                        nb.Append(eol).Append("            Item: ").Append(i2n[r.Id]);
                        // SubGroup 0 은 Algorithm: All 이라 Rate 를 쓰면 안 된다
                        if (r.Prob > 0 && lgNo != 0)
                            nb.Append(eol).Append("            Rate: ").Append(r.Prob);
                        already.Add(r.Id);
                    }
                    groupOps.Add(new Op(subs[subs.Count - 1].BlockAt + subs[subs.Count - 1].BlockLen,
                                        0, nb.ToString()));
                    add += miss.Count;
                }

                foreach (var s in orphan)
                {
                    groupOps.Add(new Op(s.BlockAt, s.BlockLen, null));
                    hid += s.Entries.Count;
                }

                if (groupOps.Count == 0) continue;
                ops.AddRange(groupOps);
                if (add > 0) addedRows.Add((box, add));
                if (hid > 0) hidRows.Add((box, hid));
            }

            if (newGroups.Count == 0 && ops.Count == 0) return;

            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  마무리 — 상자 구성품을 클라이언트에 맞추기          ║");
            log.Add("╚══════════════════════════════════════════════════╝");
            if (newGroups.Count > 0) log.Add($"      새 그룹 {newGroups.Count}개");
            if (addedRows.Count > 0)
            {
                log.Add($"      구성품 추가 — 상자 {addedRows.Count}개 / {addedRows.Sum(x => x.n)}종");
                foreach (var t in addedRows.OrderByDescending(x => x.n).Take(8))
                    log.Add($"        {t.box}  {Name(nameOf, t.box)} — {t.n}종");
                if (addedRows.Count > 8) log.Add($"        ... 외 {addedRows.Count - 8}개");
            }
            if (hidRows.Count > 0)
            {
                log.Add($"      클라이언트에 없어 주석 처리 — 상자 {hidRows.Count}개 / {hidRows.Sum(x => x.n)}종");
                log.Add("        지운 게 아니라 # 로 남겼습니다. 되살리려면 # 만 떼면 됩니다.");
                foreach (var t in hidRows.OrderByDescending(x => x.n).Take(8))
                    log.Add($"        {t.box}  {Name(nameOf, t.box)} — {t.n}종");
                if (hidRows.Count > 8) log.Add($"        ... 외 {hidRows.Count - 8}개");
            }
            if (renamed.Count > 0)
            {
                log.Add($"      서브그룹 번호를 클라이언트에 맞춤 {renamed.Count}건");
                log.Add("        (번호만 바꿉니다. 상자가 주는 개수는 그대로입니다)");
                foreach (string r in renamed.Take(6)) log.Add("        " + r);
                if (renamed.Count > 6) log.Add($"        ... 외 {renamed.Count - 6}건");
            }
            if (algChanged.Count > 0)
            {
                log.Add($"      ※ 주는 방식이 바뀐 서브그룹 {algChanged.Count}건 — 확인하세요");
                foreach (string r in algChanged.Take(10)) log.Add("        " + r);
                if (algChanged.Count > 10) log.Add($"        ... 외 {algChanged.Count - 10}건");
            }
            if (lost > 0) warn.Add($"상자그룹: 구성품 {lost}종이 item_db 에 없어 제외했습니다.");

            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            // 뒤에서부터 손대야 앞 위치가 안 밀린다. 같은 자리에서는 긴 것부터
            // 처리해야 통째 주석이 그 안의 낱개 주석을 덮어쓰지 않는다.
            string outText = gtext;
            foreach (var op in ops.OrderByDescending(x => x.At).ThenByDescending(x => x.Len))
            {
                if (op.Len == 0 && op.Body != null)
                    outText = outText.Substring(0, op.At) + op.Body + outText.Substring(op.At);
                else if (op.Body != null)
                    outText = outText.Substring(0, op.At) + op.Body + outText.Substring(op.At + op.Len);
                else
                    outText = outText.Substring(0, op.At)
                              + Comment(outText.Substring(op.At, op.Len))
                              + outText.Substring(op.At + op.Len);
            }
            if (newGroups.Count > 0)
                outText = outText.TrimEnd('\r', '\n') + eol + string.Join("", newGroups);

            if (backup && !File.Exists(gPath + ".bak")) File.Copy(gPath, gPath + ".bak");
            DbText.Write(gPath, outText);
            log.Add("      저장: db/re/item_group_db.yml");
        }

        /// <summary>
        /// 루아 group 번호를 서버 SubGroup 에 짝지운다.
        /// 번호가 같으면 그걸 쓰고, 없으면 내용이 가장 많이 겹치는 것을 찾는다.
        /// 하나도 안 겹치면 짝을 짓지 않는다 — 억지로 이으면 엉뚱한 웅덩이를 덮어쓴다.
        /// </summary>
        private static Dictionary<int, Sub> MapSubGroups(
            Dictionary<int, List<PackageEntry>> luaBy, List<Sub> subs)
        {
            var map = new Dictionary<int, Sub>();
            var taken = new HashSet<Sub>();

            foreach (int no in luaBy.Keys)
            {
                var s = subs.FirstOrDefault(x => x.No == no);
                if (s != null && taken.Add(s)) map[no] = s;
            }

            var freeLua = luaBy.Keys.Where(k => !map.ContainsKey(k)).ToList();
            var freeSub = subs.Where(s => !taken.Contains(s)).ToList();
            if (freeLua.Count == 0 || freeSub.Count == 0) return map;

            var cand = (from l in freeLua
                        from s in freeSub
                        let ov = luaBy[l].Count(r => s.Has.Contains(r.Id))
                        where ov > 0
                        orderby ov descending
                        select (l, s, ov)).ToList();

            foreach (var c in cand)
            {
                if (map.ContainsKey(c.l) || taken.Contains(c.s)) continue;
                map[c.l] = c.s;
                taken.Add(c.s);
            }
            return map;
        }

        /// <summary>item_group_db 를 읽어 그룹 이름 → 서브그룹 목록으로 만든다.</summary>
        private static Dictionary<string, List<Sub>> ReadGroups(
            string gtext, Dictionary<string, int> n2i)
        {
            var byGroup = new Dictionary<string, List<Sub>>(StringComparer.OrdinalIgnoreCase);
            foreach (Match g in Regex.Matches(gtext, @"(?m)^  - Group: (\w+)\s*$((?:(?!^  - Group: ).)*)",
                                              RegexOptions.Singleline))
            {
                var subs = new List<Sub>();
                int gAt = g.Groups[2].Index;
                foreach (Match sm in Regex.Matches(g.Groups[2].Value,
                             @"(?m)^      - SubGroup: (\d+)[ \t]*\r?$((?:(?!^      - SubGroup: ).)*)",
                             RegexOptions.Singleline))
                {
                    var s = new Sub { No = int.Parse(sm.Groups[1].Value) };

                    s.HeadAt = gAt + sm.Index;
                    s.HeadLen = sm.Length - sm.Groups[2].Length;
                    while (s.HeadLen > 0 && (gtext[s.HeadAt + s.HeadLen - 1] == '\n'
                                             || gtext[s.HeadAt + s.HeadLen - 1] == '\r')) s.HeadLen--;

                    s.BlockAt = gAt + sm.Index;
                    s.BlockLen = sm.Length;
                    while (s.BlockLen > 0 && (gtext[s.BlockAt + s.BlockLen - 1] == '\n'
                                              || gtext[s.BlockAt + s.BlockLen - 1] == '\r')) s.BlockLen--;

                    int bodyAt = gAt + sm.Groups[2].Index;

                    var am = Regex.Match(sm.Groups[2].Value, @"(?m)^        Algorithm: (\w+)[ \t]*\r?$");
                    if (am.Success)
                    {
                        s.Alg = am.Groups[1].Value;
                        s.AlgAt = bodyAt + am.Index;
                        s.AlgLen = am.Length;
                        while (s.AlgLen > 0 && (gtext[s.AlgAt + s.AlgLen - 1] == '\n'
                                                || gtext[s.AlgAt + s.AlgLen - 1] == '\r')) s.AlgLen--;
                    }

                    // 구성품 한 덩이 = "- Index:" 부터 다음 "- Index:" 직전까지.
                    // 이미 주석 처리된 줄(#)은 잡지 않는다. 두 번 처리하면 안 된다.
                    foreach (Match e in Regex.Matches(sm.Groups[2].Value,
                                 @"(?m)^          - Index: (\d+)[ \t]*\r?$((?:(?!^          - Index: ).)*)",
                                 RegexOptions.Singleline))
                    {
                        var im = Regex.Match(e.Groups[2].Value, @"(?m)^            Item: (\S+)\s*$");
                        if (!im.Success || !n2i.TryGetValue(im.Groups[1].Value, out int eid)) continue;
                        s.Has.Add(eid);

                        int len = e.Length;
                        while (len > 0 && (e.Value[len - 1] == '\n' || e.Value[len - 1] == '\r')) len--;

                        // Rate 줄의 자리도 따로 들고 있는다. 서브그룹을
                        // Algorithm: All 로 바꾸면 이 줄을 없애야 한다.
                        int rAt = -1, rLen = 0;
                        var rm = Regex.Match(e.Groups[2].Value, @"(?m)^            Rate: \d+[ \t]*\r?$");
                        if (rm.Success)
                        {
                            rAt = bodyAt + e.Groups[2].Index + rm.Index;
                            rLen = rm.Length;
                            while (rLen > 0 && (gtext[rAt + rLen - 1] == '\n'
                                                || gtext[rAt + rLen - 1] == '\r')) rLen--;
                        }
                        s.Entries.Add((bodyAt + e.Index, len, eid, rAt, rLen));
                    }

                    var idx = Regex.Matches(sm.Groups[2].Value, @"(?m)^          - Index: (\d+)")
                                   .Cast<Match>().Select(x => int.Parse(x.Groups[1].Value)).ToList();
                    s.NextIndex = idx.Count > 0 ? idx.Max() + 1 : 0;

                    var rates = Regex.Matches(sm.Groups[2].Value, @"(?m)^            Rate: (\d+)")
                                     .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                    if (rates.Count > 0)
                        s.Rate = rates.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;

                    s.InsertAt = s.BlockAt + s.BlockLen;
                    subs.Add(s);
                }
                if (subs.Count > 0) byGroup[g.Groups[1].Value] = subs;
            }
            return byGroup;
        }

        /// <summary>줄 앞에 # 를 붙인다. 들여쓰기는 그대로 둔다.</summary>
        private static string Comment(string chunk)
            => Regex.Replace(chunk, @"(?m)^(?!#)", "#");

        /// <summary>그룹 하나를 통째로 만든다. SubGroup 은 packageitem 의 group 값을 그대로 쓴다.</summary>
        private static string Build(string gname, List<PackageEntry> rows,
                                    Dictionary<int, string> i2n, string eol)
        {
            var sb = new StringBuilder();
            sb.Append("  - Group: ").Append(gname).Append(eol);
            sb.Append("    SubGroups:").Append(eol);
            foreach (var sub in rows.GroupBy(x => x.Group).OrderBy(x => x.Key))
            {
                sb.Append("      - SubGroup: ").Append(sub.Key).Append(eol);
                // SubGroup 0 은 서버 3,171개 그룹에서 예외 없이 Algorithm: All 이다.
                // "무조건 주는 것" 이라는 뜻이고, 루아의 group 0 도 같은 뜻이다.
                if (sub.Key == 0) sb.Append("        Algorithm: All").Append(eol);
                sb.Append("        List:").Append(eol);
                int i = 0;
                foreach (var r in sub.GroupBy(x => x.Id).Select(x => x.First()))
                {
                    sb.Append("          - Index: ").Append(i++).Append(eol);
                    sb.Append("            Item: ").Append(i2n[r.Id]).Append(eol);
                    // Algorithm: All 인 SubGroup 0 에는 Rate 를 붙이면
                    // 로더가 "Item cannot have a rate with All algorithm" 을 낸다
                    if (r.Prob > 0 && sub.Key != 0)
                        sb.Append("            Rate: ").Append(r.Prob).Append(eol);
                }
            }
            return sb.ToString();
        }

        private static string Name(Dictionary<int, string> map, int id)
            => map.TryGetValue(id, out string? n) ? n : "";
    }
}
