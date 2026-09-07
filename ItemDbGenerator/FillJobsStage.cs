using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 예전부터 서버에 있던 장비의 <c>Jobs:</c> 에서 빠진 직업을 채운다.
    ///
    /// 2단계는 "서버에 없는 아이템" 만 만든다. 그래서 이미 있던 장비의 Jobs 는
    /// 아무도 안 건드렸고, kRO 가 직업을 늘려도 그대로 남았다. 실측으로
    /// 단검(1201 Knife 등) 191개가 클라이언트에는 드루이드계열이 적혀 있는데
    /// 서버에는 없었다.
    ///
    /// <b>더하기만 한다. 지우지 않는다.</b> 다음은 근거가 확실하지 않아 건너뛴다.
    ///   차수 수식어("3차 검사계열", "전승 …")  — 문구마다 Jobs·Classes 규칙이 다르다.
    ///                                          3차는 1차 직업을 빼고 Classes 를 붙이는 식이다.
    ///   서버에 Jobs 가 아예 없는 것            — 그건 "전 직업" 이라 여기에 뭘 더하면 좁아진다.
    ///   서버가 루아보다 넓은 것                — 지우는 판단이라 안 한다.
    ///
    /// 서버가 모르는 직업 이름은 '#' 로 막아서 적는다. itemdb.cpp:370 은 모르는
    /// 이름을 만나면 무시가 아니라 <b>전 직업으로 열어버리기</b> 때문이다.
    /// 나중에 그 직업이 서버에 생기면 '#' 만 떼면 된다.
    /// </summary>
    public static class FillJobsStage
    {
        /// <summary>차수·수식어. 하나라도 있으면 손대지 않는다.</summary>
        private static readonly string[] Tier =
            // "초보자" 는 뺐다. 차수가 아니라 노비스를 가리키는 말이다.
            { "1차", "2차", "3차", "4차", "전승", "상위", "확장" };

        /// <summary>
        /// 1차 계열 묶음. 서버 Jobs 가 이 중 하나를 통째로 갖고 있으면
        /// 그 장비는 "계열 방식" 으로 적힌 것이다.
        /// </summary>
        /// <summary>1차 직업. "3차 …계열" 일 때 빠지는 것들.</summary>
        private static readonly HashSet<string> FirstJobs = new HashSet<string>(StringComparer.Ordinal)
        { "Novice", "Swordman", "Mage", "Archer", "Merchant", "Thief", "Acolyte", "Druid" };

        private static readonly string[][] Lines =
        {
            new[]{"Novice","SuperNovice"},
            new[]{"Swordman","Knight","Crusader"},
            new[]{"Mage","Wizard","Sage"},
            new[]{"Archer","Hunter","BardDancer"},
            new[]{"Merchant","Blacksmith","Alchemist"},
            new[]{"Thief","Assassin","Rogue"},
            new[]{"Acolyte","Priest","Monk"},
        };

        public static void Run(string rathenaRoot, string luaPath,
                               bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string path = Path.Combine(rathenaRoot, "db", "re", "item_db_equip.yml");
            if (!File.Exists(path) || !File.Exists(luaPath)) return;

            Dictionary<int, LuaItem> lua;
            try { lua = LuaItemInfo.Parse(luaPath); }
            catch { return; }
            if (lua.Count == 0) return;

            EquipFields.LoadKnownJobs(rathenaRoot);
            JobTiers.Load(rathenaRoot);

            string text = DbText.Read(path);
            string eol = text.Contains("\r\n") ? "\r\n" : "\n";

            int skipTier = 0, skipNoJobs = 0, same = 0, allOff = 0, skipNarrow = 0, clsAdd = 0, thirdFix = 0, clsDrop = 0, genAdd = 0;
            // body 가 있으면 끼우기, 없으면 그 자리를 주석 처리.
            var adds = new List<(int at, int len, string? body)>();
            var rows = new List<(int id, string aegis, List<string> miss)>();
            var count = new Dictionary<string, int>(StringComparer.Ordinal);

            // 이 단계가 Jobs 를 건드렸거나 지금 조합이 불가능할 때,
            // 원래 있던 Classes 가 그 Jobs 와 맞는지 다시 본다.
            // 서버에 그 차수가 있으면 두고, 없으면 그 줄을 주석 처리한다.
            void Recheck(Match e, ICollection<string> jobs, string desc)
            {
                var em = Regex.Match(e.Groups[3].Value,
                             @"(?m)^    Classes:[ \t]*\r?\n((?:^      \S+: \S+.*\r?\n)*)");
                if (em.Success && jobs.Count > 0)
                {
                    var cur = Regex.Matches(em.Groups[1].Value, @"(?m)^      (\S+): true")
                                   .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                    var keepCur = JobTiers.KeepUsable(jobs, cur);
                    if (cur.Count > 0 && keepCur.Count < cur.Count)
                    {
                        // 못 쓰는 줄을 빼기만 하면 단계 제한이 통째로 사라져,
                        // 3차 전용 장비를 2차가 입게 된다. 루아가 아는 차수가
                        // 있으면 그걸로 갈아끼운다. 401219 나이트 워치 관이 그렇다 —
                        // Fourth 는 못 쓰지만 루아를 읽으면 Third 가 나온다.
                        foreach (string c in JobTiers.KeepUsable(jobs,
                                     Regex.Matches(EquipFields.Classes(desc), @"(?m)^      (\S+): true")
                                          .Cast<Match>().Select(x => x.Groups[1].Value).ToList()))
                            if (!keepCur.Contains(c)) keepCur.Add(c);

                        int cat = e.Groups[3].Index + em.Index;
                        int clen = em.Length;
                        while (clen > 0 && (text[cat + clen - 1] == '\n' || text[cat + clen - 1] == '\r')) clen--;

                        var nb = new StringBuilder();
                        nb.Append(keepCur.Count == 0 ? "#    Classes:" : "    Classes:");
                        foreach (string c in keepCur)
                            if (!cur.Contains(c))
                                nb.Append(eol).Append("      ").Append(c).Append(": true");
                        foreach (string c in cur)
                        {
                            nb.Append(eol);
                            if (keepCur.Contains(c))
                                nb.Append("      ").Append(c).Append(": true");
                            else
                                nb.Append("#      ").Append(c).Append(": true")
                                  .Append("   # 이 서버 ")
                                  .Append(string.Join("/", jobs))
                                  .Append(" 계보엔 이 차수가 없습니다");
                        }
                        adds.Add((cat, clen, nb.ToString()));
                        clsDrop++;
                    }
                }
            }

            foreach (Match m in Regex.Matches(text,
                         @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(\S+)\r?\n((?:(?!^  - Id: ).)*)",
                         RegexOptions.Singleline))
            {
                int id = int.Parse(m.Groups[1].Value);
                if (!lua.TryGetValue(id, out LuaItem? it) || it == null) continue;


                string v = EquipFields.EquipText(it.DescJoined);
                if (v.Length == 0) continue;
                // 차수 문구는 예전엔 통째로 건너뛰었다. 이제 Classes 가 그 축을
                // 맡으므로 Jobs 만 조심하면 된다. "3차 검사계열" 은 1차(검사)를
                // 빼야 하는데, 서버 1191 이 Knight,Crusader 만 두는 게 그 근거다.
                bool tier = Tier.Any(v.Contains);
                bool dropFirst = EquipFields.DropFirstJob(it.DescJoined);

                // 서버 쪽 Jobs 블록. 주석 줄('#')도 이미 있는 것으로 친다 —
                // 줄바꿈을 먼저 먹어야 한다. "$" 에서 멈추면 다음 "^" 가 줄
                // 첫머리가 아니라서 한 줄도 안 잡힌다. 그러면 이미 있는 직업까지
                // 전부 "빠졌다" 로 보고 다시 붙인다 (실측 8,666줄이 그렇게 늘었다).
                var jm = Regex.Match(m.Groups[3].Value,
                             @"(?m)^    Jobs:[ \t]*\r?\n((?:^#?      \S+:.*\r?\n)*)");
                if (!jm.Success) { skipNoJobs++; continue; }

                var have = new HashSet<string>(
                    Regex.Matches(jm.Groups[1].Value, @"(?m)^#?      (\S+):")
                         .Cast<Match>().Select(x => x.Groups[1].Value), StringComparer.Ordinal);

                // 이 장비가 계열 방식인가. 계열을 통째로 갖고 있으면 그렇다.
                // 아니면 서버가 일부러 한 직업으로 좁혀둔 것이라 손대지 않는다.
                // 700117 은 "궁수 계열, 로그 계열" 인데 서버는 Hunter 하나만 둔다.
                // "All" 뿐이거나 비었으면 아직 안 정해진 것이라 채워도 된다.
                // 좁게 정해둔 것(예: Hunter 하나)만 그 뜻을 존중해 건너뛴다.
                bool undecided = have.Count == 0 || have.All(x => x == "All");
                bool lineStyle = undecided || Lines.Any(g => g.All(have.Contains));

                // 3차 직업 전용 장비는 계열 방식이 아니어도 Classes 를 봐야 한다.
                // 401175 는 Jobs 가 Alitea 하나뿐이라 여기서 걸러졌는데, Classes 가
                // Fourth 로 잘못 적혀 아무도 못 입던 상태였다.
                var only = have.Where(x => x != "All").ToList();
                bool needThird = only.Count > 0
                    && only.All(EquipFields.ThirdJobNames.Contains)
                    && !Regex.IsMatch(m.Groups[3].Value, @"(?m)^      Third: true");

                // 지금 조합으로 아무도 못 입는다면 서버가 일부러 좁혀놓은 게 아니라
                // 잘못 적힌 것이다. 그럴 땐 손대야 한다.
                //   401219 나이트 워치 관 — Jobs Gunslinger + Classes Fourth
                //   401447 혼령사 서클릿 — Jobs Spirit_Handler + Classes Fourth
                // 둘 다 이 서버에 그 차수가 없어 교집합이 비어 있었다.
                var nowCls = Regex.Matches(m.Groups[3].Value,
                                 @"(?m)^    Classes:[ \t]*\r?\n(?:^      \S+: .*\r?\n)*")
                             .Cast<Match>().SelectMany(x =>
                                 Regex.Matches(x.Value, @"(?m)^      (\S+): true")
                                      .Cast<Match>().Select(y => y.Groups[1].Value)).ToList();
                bool impossible = only.Count > 0 && nowCls.Count > 0
                                  && !JobTiers.CanAnyoneEquip(only, nowCls);

                if (!lineStyle && !needThird && !impossible) { skipNarrow++; continue; }

                string want = EquipFields.Jobs(it.DescJoined, true);
                // 루아가 직업을 안 알려줘도, 지금 조합이 불가능하면 Classes 는
                // 손봐야 한다. 401447 혼령사 서클릿이 그렇다 — 루아에 "혼령사"
                // 뿐이라 Jobs 를 만들 수 없지만, Classes: Fourth 는 못 쓰는 값이다.
                if (want.Length == 0) { if (impossible) Recheck(m, only, it.DescJoined); continue; }

                var wantList = Regex.Matches(want, @"(?m)^#?      (\S+): true")
                                    .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                if (wantList.Count == 0) { if (impossible) Recheck(m, only, it.DescJoined); continue; }
                // "All" 은 직업 이름이 아니라 로더가 루프 전에 따로 보는 특수 키다
                // (itemdb.cpp:350). 여기서 다루면 EAJ_ALL 이 없다고 주석 처리해버린다.
                if (wantList.Contains("All")) { if (impossible) Recheck(m, only, it.DescJoined); continue; }

                // 서버가 루아에 없는 직업까지 갖고 있으면 지우는 판단이 필요하다. 안 한다.
                // 서버가 루아에 없는 직업을 더 갖고 있어도 상관없다. 더하기만 하기 때문이다.
                // 510140 은 서버에 Rebellion 이 더 있는데, 그걸 이유로 보류하면 드루이드를 못 넣는다.

                // "3차 …" 면 1차 직업은 빼고 2차만 남긴다
                if (dropFirst) wantList = wantList.Where(x => !FirstJobs.Contains(x)).ToList();

                var miss = wantList.Where(x => !have.Contains(x)).ToList();
                // 더할 직업이 없어도 Classes 는 손볼 게 있을 수 있다.
                // 401175 는 Jobs 가 이미 Alitea 라 "이미 맞음" 으로 걸러졌는데,
                // Classes 가 Fourth 로 잘못 적혀 아무도 못 입는 상태였다.
                var chk = new HashSet<string>(have, StringComparer.Ordinal);
                foreach (string j in miss) chk.Add(j);
                chk.Remove("All");
                needThird = needThird || (chk.Count > 0
                    && chk.All(EquipFields.ThirdJobNames.Contains)
                    && !Regex.IsMatch(m.Groups[3].Value, @"(?m)^      Third: true"));
                if (miss.Count == 0 && !needThird && !impossible
                    && EquipFields.Classes(it.DescJoined).Length == 0)
                { same++; continue; }

                // "All: true" 옆에 직업을 더하면 아무 뜻이 없다. 여전히 전 직업이다.
                // 루아가 직업을 못박았으면 All 을 막고 그 직업들만 남긴다.
                // 590104 Mocadas_Garz 가 그랬다 — 서버 All / 루아 "알리테아".
                if (have.Contains("All"))
                {
                    var am = Regex.Match(m.Groups[3].Value, @"(?m)^      All: true[ \t]*\r?$");
                    if (am.Success)
                    {
                        int aat = m.Groups[3].Index + am.Index;
                        int alen = am.Length;
                        while (alen > 0 && (text[aat + alen - 1] == '\n' || text[aat + alen - 1] == '\r')) alen--;
                        adds.Add((aat, alen, null));
                        allOff++;
                    }
                }

                var sb = new StringBuilder();
                foreach (string j in miss)
                {
                    sb.Append(eol);
                    if (EquipFields.KnownJob(j)) sb.Append("      ").Append(j).Append(": true");
                    else sb.Append("#      ").Append(j).Append(": true   # 이 서버에 EAJ_")
                           .Append(j.ToUpperInvariant()).Append(" 가 없습니다");
                    count[j] = count.TryGetValue(j, out int c) ? c + 1 : 1;
                }

                // Jobs 가 3차 직업 이름(알리테아)뿐이면 Classes 는 반드시 Third 다.
                // 다른 값이 적혀 있으면 교집합이 비어 아무도 못 입는다. 바로잡는다.
                var after = new HashSet<string>(have, StringComparer.Ordinal);
                foreach (string j in miss) after.Add(j);
                after.Remove("All");
                if (after.Count > 0 && after.All(EquipFields.ThirdJobNames.Contains))
                {
                    var cm = Regex.Match(m.Groups[3].Value,
                                 @"(?m)^    Classes:[ \t]*\r?\n((?:^      \S+: \S+.*\r?\n)*)");
                    string body = "    Classes:" + eol + "      Third: true";
                    if (!cm.Success)
                    {
                        // Jobs 블록은 이미 줄바꿈으로 끝난다. 앞에 또 붙이면 빈 줄이
                        // 생기고, 뒤에 안 붙이면 다음 항목이 같은 줄에 붙는다.
                        adds.Add((m.Groups[3].Index + jm.Index + jm.Length, 0, body + eol));
                        thirdFix++;
                    }
                    else if (!Regex.IsMatch(cm.Groups[1].Value, @"(?m)^      Third: true"))
                    {
                        int cat = m.Groups[3].Index + cm.Index;
                        int clen = cm.Length;
                        while (clen > 0 && (text[cat + clen - 1] == '\n' || text[cat + clen - 1] == '\r')) clen--;
                        adds.Add((cat, clen, body));
                        thirdFix++;
                    }
                    goto placed;   // 아래의 일반 Classes 채우기는 건너뛴다
                }

                // Classes 가 없으면 차수 문구에서 만들어 붙인다. Jobs 만 맞고
                // Classes 가 없으면 1차·전승까지 다 착용하게 되어 뜻이 어긋난다.
                // 이 단계가 Jobs 를 좁혔으면, 원래 있던 Classes 가 그 Jobs 와
                // 맞는지 다시 본다.
                //
                // 510200 은 Jobs: All + Classes: Fourth 로 잘 돌았다. All 은 계보
                // 검사를 건너뛰어서 4차만 입는 무기가 된다. 그걸 루아대로
                // Karnos 로 좁히면, 카르노스 계보엔 4차가 없어서 아무도 못 입는
                // 무기가 된다. Jobs 를 건드렸으면 Classes 까지 맞춰야 끝난 것이다.
                //
                // 서버에 그 차수가 있으면 두고, 없으면 그 줄을 주석 처리한다.
                // 지우지 않는다. 서버가 그 직업을 나중에 들이면 # 만 떼면 된다.
                if (miss.Count > 0 || have.Contains("All") || impossible) Recheck(m, after, it.DescJoined);

                string cls = EquipFields.Classes(it.DescJoined);
                if (cls.Length > 0
                    && !Regex.IsMatch(m.Groups[3].Value, @"(?m)^    Classes:[ \t]*\r?$"))
                {
                    // 루아는 kRO 기준이라 "4차" 라고 적혀 있어도 이 서버가 그 직업을
                    // 아직 3차/2-1 로 두고 있으면 Fourth 는 아무도 못 입는 값이 된다.
                    // 510200 이 Jobs Karnos + Classes Fourth 로 그렇게 막혔었다.
                    var names = Regex.Matches(cls, @"(?m)^      (\S+): true")
                                     .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                    var keep = JobTiers.KeepUsable(after, names);
                    if (keep.Count > 0)
                    {
                        // Jobs 블록 바로 뒤에 넣는다
                        int cat = m.Groups[3].Index + jm.Index + jm.Length;
                        var cb = new StringBuilder();
                        cb.Append("    Classes:").Append(eol);
                        foreach (string c in keep)
                            cb.Append("      ").Append(c).Append(": true").Append(eol);
                        adds.Add((cat, 0, cb.ToString()));
                        clsAdd++;
                        if (keep.Count < names.Count) clsDrop++;
                    }
                    else clsDrop++;
                }

                // 성별도 빠졌으면 채운다. 안 적으면 rAthena 가 "always male-only"
                // 로 경고한다(itemdb.cpp:1259). 이미 적혀 있으면 손대지 않는다.
                var stm = Regex.Match(m.Groups[3].Value, @"(?m)^    SubType: (\S+)");
                string gd = EquipFields.Gender(it.DescJoined, stm.Success ? stm.Groups[1].Value : "");
                if (gd.Length > 0
                    && !Regex.IsMatch(m.Groups[3].Value, @"(?m)^    Gender: "))
                {
                    adds.Add((m.Groups[3].Index + jm.Index + jm.Length, 0,
                              "    Gender: " + gd + eol));
                    genAdd++;
                }

            placed:
                // Jobs 블록의 마지막 줄 끝에 붙인다
                int at = m.Groups[3].Index + jm.Index + jm.Length;
                while (at > 0 && (text[at - 1] == '\n' || text[at - 1] == '\r')) at--;
                adds.Add((at, 0, sb.ToString()));
                rows.Add((id, m.Groups[2].Value, miss));
            }

            if (rows.Count == 0) return;

            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  마무리 — 기존 장비의 빠진 착용 직업 채우기         ║");
            log.Add("╚══════════════════════════════════════════════════╝");
            log.Add($"      장비 {rows.Count}개에 직업 {rows.Sum(x => x.miss.Count)}줄 추가");
            foreach (var kv in count.OrderByDescending(x => x.Value))
                log.Add($"        {kv.Key,-18} {kv.Value}건"
                        + (EquipFields.KnownJob(kv.Key) ? "" : "  (이 서버엔 없어서 주석)"));
            foreach (var r in rows.Take(6))
                log.Add($"        {r.id,-8} {r.aegis} + {string.Join(",", r.miss)}");
            if (rows.Count > 6) log.Add($"        ... 외 {rows.Count - 6}개");
            if (thirdFix > 0)
                log.Add($"        3차 직업 전용 장비 {thirdFix}개의 Classes 를 Third 로 맞췄습니다 "
                        + "(Fourth 로 잘못 적혀 아무도 못 입던 것 포함)");
            if (genAdd > 0)
                log.Add($"        성별을 새로 채운 장비 {genAdd}개 "
                        + "(바드·댄서처럼 한쪽 성별만 입는 것)");
            if (clsDrop > 0)
                log.Add($"        이 서버에 없는 차수라 Classes 에서 뺀 것 {clsDrop}건 "
                        + "(루아는 kRO 기준이라 4차인데 서버는 아직 3차/2-1)");
            if (clsAdd > 0)
                log.Add($"        Classes 를 새로 채운 장비 {clsAdd}개 (차수 문구에서)");
            if (allOff > 0)
                log.Add($"        그 중 {allOff}개는 \"All: true\" 를 막고 지정 직업으로 좁혔습니다");
            log.Add($"      건너뜀 — 차수 문구 {skipTier} / 서버에 Jobs 없음 {skipNoJobs}"
                    + $" / 계열 방식 아님 {skipNarrow} / 이미 맞음 {same}");

            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            foreach (var a in adds.OrderByDescending(x => x.at).ThenByDescending(x => x.len))
            {
                // len 이 0 이면 끼워넣기, 0 보다 크면 그 범위를 갈아끼운다.
                // 예전에는 len 을 무시하고 늘 끼워넣기만 해서, 기존 Classes 를
                // 갈아끼우려 할 때 앞에 덧붙어 YAML 이 깨졌다.
                if (a.body != null)
                    text = text.Substring(0, a.at) + a.body + text.Substring(a.at + a.len);
                else
                    text = text.Substring(0, a.at)
                           + "#" + text.Substring(a.at, a.len) + "   # 루아가 직업을 못박아 막음"
                           + text.Substring(a.at + a.len);
            }

            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            DbText.Write(path, text);
            log.Add("      저장: db/re/item_db_equip.yml");
        }
    }
}
