using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 12단계 — 자체 검증.
    ///
    /// 실행이 끝난 뒤 서버가 잡아낼 오류를 미리 찾는다.
    ///
    /// 왜 필요한가:
    ///   같은 툴이라도 순정 rAthena 와 커스텀 저장소에서 서로 다른 문제가 난다.
    ///   item_db 규모가 달라 "없는 아이템" 목록이 달라지고, 이름이 영문이냐
    ///   한글이냐에 따라 판정이 갈리고, 4차 스킬 유무로 스크립트 변환이 달라진다.
    ///   그래서 한쪽에서 고친 게 다른 쪽에서 터지는 일이 반복됐다.
    ///     순정에서만 : Name 인용부호 누락, 401176 중괄호
    ///     커스텀에서만 : 주석 처리된 아이템을 그룹·리폼이 참조 (48건)
    ///   사람이 매번 눈으로 보는 대신 실행 끝에 기계가 훑게 한다.
    ///
    /// 특히 <b>주석 처리된 아이템</b>을 살아있는 것처럼 참조하는 경우를 본다.
    /// 2단계가 종류를 못 정한 아이템을 '#' 로 막아두는데, 그룹·리폼을 만드는
    /// 쪽은 그걸 모르고 이름을 그대로 써서 서버가 "Unknown Item" 을 뱉는다.
    /// </summary>
    public static class VerifyStage
    {
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        public static void Run(string rathenaRoot, string packagePath,
                               List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string map = Path.Combine(rathenaRoot, "src", "map");
            if (!Directory.Exists(dbRe)) return;

            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  12단계 — 자체 검증                                ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string Yml(string n) => Read(Path.Combine(dbRe, n));
            string Src(string n) => Read(Path.Combine(map, n), utf8: true);

            string equip = Yml("item_db_equip.yml");
            string etc = Yml("item_db_etc.yml");
            string usable = Yml("item_db_usable.yml");
            string items = equip + etc + usable;
            string scripts = items + Yml("item_combos.yml");

            // ── 살아있는 아이템 / 주석 처리된 아이템 ──
            //   주석 쪽은 '#' 로 시작하므로 살아있는 목록에 안 잡힌다.
            // 서버가 search_aegisname 에서 소문자로 바꿔 찾으므로 여기도 같이 본다.
            var live = new HashSet<string>(
                Regex.Matches(items, @"(?m)^    AegisName:\s+(\S+)\s*$")
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);
            var dead = new HashSet<string>(
                Regex.Matches(items, @"(?m)^#    AegisName:\s+(\S+)\s*$")
                     .Cast<Match>().Select(m => m.Groups[1].Value), StringComparer.OrdinalIgnoreCase);

            log.Add($"      아이템 {live.Count:N0}개" +
                    (dead.Count > 0 ? $" / 주석 처리 {dead.Count:N0}개" : ""));

            // 주석이 무더기로 나오면 십중팔구 divine-pride 를 못 쓴 것이다.
            // 종류를 못 정한 아이템은 '#' 로 막히는데, 그 아이템을 참조하는
            // 그룹·리폼은 그대로 남아서 서버가 "Unknown Item" 을 낸다.
            if (dead.Count >= 50)
                warn.Add($"검증: 주석 처리된 아이템이 {dead.Count}개나 됩니다. "
                         + "divine-pride 조회가 꺼졌거나 API 키가 빠졌을 수 있습니다. "
                         + "④ 칸을 확인하고 다시 돌려보세요.");

            int bad = 0;
            var found = new List<string>();   // 이번에 찾은 문제. 기준선과 견준다.

            // ── Jobs 와 Classes 가 서로 맞나 ──
            // 둘 다 통과해야 입는다. 교집합이 비면 아무도 못 입는데 서버는
            // 오류를 내지 않는다. 그래서 여기서 안 잡으면 영영 못 찾는다.
            bad += JobClass(rathenaRoot, equip, log, warn, found);

            // ── 아이템 참조 ──
            bad += Refs("item_group_db.yml", Yml("item_group_db.yml"),
                        @"(?m)^\s+Item: (\S+)\s*$", live, dead, log, warn, found);
            bad += Refs("item_reform.yml (BaseItem)", Yml("item_reform.yml"),
                        @"(?m)^\s+-\s*BaseItem: (\S+)\s*$", live, dead, log, warn, found);
            bad += Refs("item_reform.yml (Item)", Yml("item_reform.yml"),
                        @"(?m)^\s+-\s*Item: (\S+)\s*$", live, dead, log, warn, found);
            bad += Refs("laphine_synthesis.yml", Yml("laphine_synthesis.yml"),
                        @"(?m)^\s+-\s*Item: (\S+)\s*$", live, dead, log, warn, found);
            bad += Refs("laphine_upgrade.yml", Yml("laphine_upgrade.yml"),
                        @"(?m)^\s+-\s*Item: (\S+)\s*$", live, dead, log, warn, found);

            // ── 스킬 이름 ──
            // 이름 뒤에 주석이 붙은 것도 있다.
            //   Name: LG_OVERBRAND_BRANDISH # Removed on kRO
            // 예전 정규식은 줄 끝을 요구해서 이런 걸 "없는 스킬" 로 잘못 짚었다.
            var skills = new HashSet<string>(
                Regex.Matches(Yml("skill_db.yml"), @"(?m)^\s*Name:\s*(\w+)\s*(?:#.*)?$")
                     .Cast<Match>().Select(m => m.Groups[1].Value.ToUpperInvariant()));
            var used = new HashSet<string>(
                Regex.Matches(scripts, @"getskilllv\(\s*""(\w+)""")
                     .Cast<Match>().Select(m => m.Groups[1].Value));
            foreach (Match m in Regex.Matches(scripts, @"bSkill(?:Atk|UseSP)""?\s*,\s*""(\w+)"""))
                used.Add(m.Groups[1].Value);
            bad += Missing("스킬 이름 → skill_db", used, skills, log, warn, found, upper: true);

            // ── 상수 ──
            bad += Missing("아이템그룹 → IG_ 상수",
                new HashSet<string>(Regex.Matches(Yml("item_group_db.yml"), @"(?m)^  - Group: (\w+)\s*(?:#.*)?$")
                                         .Cast<Match>().Select(m => m.Groups[1].Value)),
                Set(Src("itemdb.hpp"), @"\bIG_(\w+)"), log, warn, found, upper: true);

            bad += Missing("HAT_EF_ → script.hpp",
                new HashSet<string>(Regex.Matches(scripts, @"\bHAT_EF_(\w+)")
                                         .Cast<Match>().Select(m => m.Groups[1].Value)),
                Set(Src("script.hpp"), @"\bHAT_EF_(\w+)"), log, warn, found, upper: true);

            // sc_start 는 enum 과 export 둘 다 있어야 한다.
            // enum 만 있으면 status.yml 이 "Invalid Status" 로 거부한다.
            var scUsed = new HashSet<string>(
                Regex.Matches(items, @"sc_start\d?\s+SC_(\w+)")
                     .Cast<Match>().Select(m => m.Groups[1].Value));
            bad += Missing("SC_ → status.hpp enum", scUsed, Set(Src("status.hpp"), @"\bSC_(\w+)"),
                           log, warn, found, upper: true);
            bad += Missing("SC_ → export_constant", scUsed,
                           Set(Src("script_constants.hpp"), @"export_constant\(SC_(\w+)\)"),
                           log, warn, found, upper: true);
            bad += Missing("SC_ → status.yml", scUsed,
                           Set(Yml("status.yml"), @"(?m)^  - Status: (\w+)\s*$"), log, warn, found, upper: true);

            bad += Missing("RandomOptionGroup",
                new HashSet<string>(Regex.Matches(Yml("laphine_upgrade.yml") + items,
                                                  @"RandomOptionGroup:\s*(\w+)")
                                         .Cast<Match>().Select(m => m.Groups[1].Value)),
                Set(Yml("item_randomopt_group.yml"), @"(?m)^\s*-?\s*Group:\s*(\w+)\s*$"),
                log, warn, found, upper: true);

            bad += Missing("RewardGroup → item_group_db",
                new HashSet<string>(Regex.Matches(Yml("laphine_synthesis.yml") + Yml("laphine_upgrade.yml"),
                                                  @"(?m)^\s*RewardGroup:\s*(\w+)\s*$")
                                         .Cast<Match>().Select(m => m.Groups[1].Value)),
                Set(Yml("item_group_db.yml"), @"(?m)^  - Group: (\w+)\s*(?:#.*)?$"), log, warn, found, upper: true);

            // ── 중복 ──
            bad += Dup("아이템 Id", items, @"(?m)^  - Id: (\d+)\s*$", log, warn, found);
            bad += Dup("AegisName", items, @"(?m)^    AegisName:\s+(\S+)\s*$", log, warn, found);
            bad += Dup("아이템그룹", Yml("item_group_db.yml"), @"(?m)^  - Group: (\w+)\s*(?:#.*)?$", log, warn, found);
            bad += Dup("상태이상", Yml("status.yml"), @"(?m)^  - Status: (\w+)\s*$", log, warn, found);

            // ── 문법 ──
            int brace = 0;
            foreach (Match m in Regex.Matches(items, @"(?m)^  - Id: (\d+)\r?\n((?:(?!^  - Id: ).)*)",
                                              RegexOptions.Singleline))
            {
                string b = m.Groups[2].Value;
                if (!b.Contains("Script:")) continue;
                if (Count(b, '{') != Count(b, '}'))
                {
                    if (brace < 5) warn.Add($"검증: {m.Groups[1].Value} Script 중괄호 불일치");
                    brace++;
                }
            }
            if (brace > 0) { log.Add($"      Script 중괄호 불일치 {brace}건"); bad += brace; }

            bad += Boxes(rathenaRoot, packagePath, items, log, warn, found);

            Compare(rathenaRoot, found, log);

            if (bad == 0) log.Add("      이상 없음");
            else log.Add($"      ※ 문제 {bad}건 — 서버가 오류를 냅니다. 경고 목록을 보세요.");
        }

        /// <summary>
        /// 상자를 검사한다. packageitem.lub 에 구성품이 있는데 서버가 못 여는 경우다.
        ///
        /// 세 가지가 있다.
        ///   1. Script 가 아예 없다        → 까도 아무 일이 안 일어난다
        ///   2. getgroupitem 은 있는데 그 그룹이 item_group_db 에 없다 → 빈 상자
        ///   3. 그룹은 있는데 구성품이 루아보다 적다 → 일부가 안 나온다
        ///
        /// 3번은 <b>서버에만 있는 구성품이 없을 때만</b> 센다. rAthena 가 오래
        /// 유지해온 상자(BlueBox 등)는 서버 쪽에 수백 종이 더 들어 있는데,
        /// 그걸 "루아와 다르다" 고 세면 손대선 안 될 것까지 문제로 잡힌다.
        /// </summary>
        private static int Boxes(string root, string packagePath, string items,
                                 List<string> log, List<string> warn, List<string> found)
        {
            if (!File.Exists(packagePath)) return 0;

            Dictionary<int, List<PackageEntry>> pkg;
            try { pkg = PackageItem.Parse(packagePath); }
            catch { return 0; }
            if (pkg.Count == 0) return 0;

            // AegisName ↔ Id, 그리고 아이템 블록
            var n2i = new Dictionary<string, int>();
            var blocks = new Dictionary<int, string>();
            var nameOf = new Dictionary<int, string>();
            foreach (Match m in Regex.Matches(items,
                         // Name 줄이 없는 아이템이 109개 있다(1000565 SS_Charm 은
                         // AegisName 다음이 바로 Buy 다). Name 을 필수로 두면
                         // 그 109개가 통째로 빠져서, 그걸 담은 상자가
                         // "구성품이 빠졌다" 로 잘못 잡힌다.
                         @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(\S+)\r?\n((?:(?!^  - Id: ).)*)",
                         RegexOptions.Singleline))
            {
                int id = int.Parse(m.Groups[1].Value);
                n2i[m.Groups[2].Value] = id;
                blocks[id] = m.Groups[3].Value;
                var nm = Regex.Match(m.Groups[3].Value, @"(?m)^    Name: (.*)$");
                nameOf[id] = nm.Success ? nm.Groups[1].Value.Trim().Trim('"') : "";
            }

            // 그룹 이름 → 구성품 Id
            string gtext = Read(Path.Combine(root, "db", "re", "item_group_db.yml"));
            var groups = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(gtext, @"(?m)^  - Group: (\w+)\s*$((?:(?!^  - Group: ).)*)",
                                              RegexOptions.Singleline))
            {
                var set = new HashSet<int>();
                foreach (Match e in Regex.Matches(m.Groups[2].Value, @"(?m)^\s+Item: (\S+)\s*$"))
                    if (n2i.TryGetValue(e.Groups[1].Value, out int id)) set.Add(id);
                groups[m.Groups[1].Value] = set;
            }

            int noScript = 0, noGroup = 0, shortGroup = 0;
            foreach (var kv in pkg)
            {
                int box = kv.Key;
                string blk;
                if (!blocks.TryGetValue(box, out blk)) continue;   // 서버에 없는 상자는 2단계 몫

                var lua = new HashSet<int>(kv.Value.Select(x => x.Id));
                if (lua.Count == 0) continue;

                var call = Regex.Match(blk, @"getgroupitem\(\s*IG_(\w+)\s*\)");
                if (!call.Success)
                {
                    if (blk.Contains("    Script:")) continue;   // 다른 방식으로 쓰는 아이템
                    noScript++;
                    found.Add($"상자|여는코드없음|{box}");
                    if (noScript <= 6)
                        warn.Add($"검증: 상자 {box} \"{Name(nameOf, box)}\" 은 구성품이 {lua.Count}종 있는데 "
                                 + "여는 코드(getgroupitem)가 없습니다");
                    continue;
                }

                HashSet<int> srv;
                if (!groups.TryGetValue(call.Groups[1].Value, out srv))
                {
                    noGroup++;
                    found.Add($"상자|그룹없음|{box}");
                    warn.Add($"검증: 상자 {box} \"{Name(nameOf, box)}\" 이 IG_{call.Groups[1].Value} 를 "
                             + "부르는데 그 그룹이 item_group_db 에 없습니다 (빈 상자)");
                    continue;
                }

                // 서버에만 있는 게 하나라도 있으면 서버 고유 구성이다. 건드리지 않는다.
                if (srv.Any(x => !lua.Contains(x))) continue;
                int miss = lua.Count(x => !srv.Contains(x));
                if (miss == 0) continue;

                shortGroup++;
                found.Add($"상자|구성품빠짐|{box}");
                if (shortGroup <= 6)
                    warn.Add($"검증: 상자 {box} \"{Name(nameOf, box)}\" 의 그룹에 구성품 {miss}종이 빠졌습니다 "
                             + $"(루아 {lua.Count} / 서버 {srv.Count})");
            }

            if (noScript + noGroup + shortGroup == 0) return 0;
            log.Add($"      상자: 여는코드 없음 {noScript} / 그룹 없음 {noGroup} / 구성품 빠짐 {shortGroup}");
            return noScript + noGroup + shortGroup;
        }

        private static string Name(Dictionary<int, string> map, int id)
            => map.TryGetValue(id, out string? n) ? n : "";

        /// <summary>
        /// 지난 실행들과 견준다.
        ///
        /// 기준선은 <b>억제 목록이 아니다.</b> 문제를 숨기지 않고 "새로 생김 /
        /// 그대로" 로 나눠 보여주기만 한다. 새로 생긴 것만 보면 되니 훑기가 빠르다.
        ///
        /// 파일은 하나로 쓰고 <b>덮어쓰지 않고 쌓는다.</b>
        ///   - 경로로 가르면 안 된다. 배포하면 남의 저장소는 경로가 다르다.
        ///   - 폴더 이름으로도 안 된다. 저장소마다 이름을 제각각 붙여 쓴다.
        ///   - 저장소별로 파일을 나누면 번갈아 돌릴 때 서로의 문제가
        ///     "새로 생김 / 없어짐" 으로 계속 튄다.
        /// 문제는 내용으로 적히므로(파일명|아이템이름) 어느 저장소에서 보든
        /// 같은 문제는 같은 줄이 된다. 그래서 한 파일에 모아도 섞이지 않는다.
        ///
        /// 이번에 안 나온 항목도 지우지 않는다. 그 저장소를 안 돌렸을 뿐일 수
        /// 있어서다. 대신 마지막으로 본 날짜를 적어두어 오래된 것을 알아볼 수 있게 한다.
        /// </summary>
        private static void Compare(string rathenaRoot, List<string> found, List<string> log)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                       "verify_baseline.txt");

            var now = new SortedSet<string>(found, StringComparer.Ordinal);

            // 지난 기록 : 문제 → 마지막으로 본 날짜
            var seen = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false)))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;

                    // "2026-08-30  없는아이템|...|..." 형태. 날짜가 없으면 옛 형식이다.
                    var m = Regex.Match(t, @"^(\d{4}-\d{2}-\d{2})\s+(.*)$");
                    if (m.Success) seen[m.Groups[2].Value] = m.Groups[1].Value;
                    else seen[t] = "";
                }
            }

            var added = now.Where(x => !seen.ContainsKey(x)).ToList();
            if (seen.Count == 0)
                log.Add($"        기준선을 새로 만듭니다 ({now.Count}건)");
            else
                log.Add($"        새로 생김 {added.Count}건 / 그대로 {now.Count - added.Count}건"
                        + $" / 기록에만 있음 {seen.Count - (now.Count - added.Count)}건");

            foreach (string x in added.Take(10)) log.Add("          + " + x);
            if (added.Count > 10) log.Add($"          + ... 외 {added.Count - 10}건");

            string today = DateTime.Now.ToString("yyyy-MM-dd");
            foreach (string x in now) seen[x] = today;

            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# 12단계 자체 검증이 쌓는 기록이다. 실행할 때마다 새 문제를 덧붙인다.");
                sb.AppendLine("# 앞의 날짜는 그 문제를 마지막으로 본 날이다.");
                sb.AppendLine("#");
                sb.AppendLine("# 이걸 먼저 보고, 다음 실행에서 더 늘어난 것만 확인하면 된다.");
                sb.AppendLine("# 고쳐진 항목은 자동으로 안 지워진다 — 그 저장소를 안 돌렸을 수도");
                sb.AppendLine("# 있어서다. 날짜가 오래된 줄은 손으로 지워도 된다.");
                sb.AppendLine("#");
                sb.AppendLine("# 마지막 실행: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                              + "  (" + rathenaRoot + ")");
                sb.AppendLine();
                foreach (var kv in seen)
                    sb.AppendLine((kv.Value.Length > 0 ? kv.Value : today) + "  " + kv.Key);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { /* 기록에 실패해도 검증 결과는 이미 로그에 있다 */ }
        }


        /// <summary>아이템 이름 참조. 주석 처리된 것을 가리키면 따로 알려준다.</summary>
        /// <summary>
        /// Jobs × Classes 교집합이 빈 장비를 찾는다.
        ///
        /// 실제로 걸린 것들:
        ///   Jobs: Alitea + Classes: Fourth   — 알리테아는 JOBL_THIRD 라 4차가 아니다 (6개)
        ///   Jobs: Karnos + Classes: Fourth   — 카르노스 계보엔 4차가 없다 (510200)
        /// divine-pride 도 510200 을 "Karnos classes", 즉 단계 제한 없음으로 적어놨다.
        /// </summary>
        private static int JobClass(string rathenaRoot, string equip,
                                    List<string> log, List<string> warn, List<string> found)
        {
            if (equip.Length == 0) return 0;
            JobTiers.Load(rathenaRoot);
            if (!JobTiers.Ready) { log.Add("      Jobs×Classes: src/map 을 못 읽어 건너뜁니다"); return 0; }

            int n = 0;
            var names = new List<string>();
            foreach (Match m in Regex.Matches(equip,
                         @"(?m)^  - Id: (\d+)\r?\n\    AegisName:\s+(\S+)\r?\n((?:(?!^  - Id: ).)*)",
                         RegexOptions.Singleline))
            {
                var jm = Regex.Match(m.Groups[3].Value,
                             @"(?m)^    Jobs:[ \t]*\r?\n((?:^#?      \S+:.*\r?\n)*)");
                var cm = Regex.Match(m.Groups[3].Value,
                             @"(?m)^    Classes:[ \t]*\r?\n((?:^#?      \S+:.*\r?\n)*)");
                if (!jm.Success || !cm.Success) continue;

                var jobs = Regex.Matches(jm.Groups[1].Value, @"(?m)^      (\S+): true")
                                .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                var cls = Regex.Matches(cm.Groups[1].Value, @"(?m)^      (\S+): true")
                               .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                if (jobs.Count == 0 || cls.Count == 0) continue;
                if (JobTiers.CanAnyoneEquip(jobs, cls)) continue;

                n++;
                found.Add("직업단계|" + m.Groups[2].Value);
                if (names.Count < 8)
                {
                    var can = JobTiers.TiersFor(jobs);
                    names.Add($"{m.Groups[1].Value} {m.Groups[2].Value} "
                              + $"(Jobs {string.Join(",", jobs)} / Classes {string.Join(",", cls)}"
                              + $" → 이 Jobs 로 가능한 것: "
                              + (can.Count > 0 ? string.Join(",", can) : "없음") + ")");
                }
            }
            if (n == 0) return 0;

            log.Add($"      Jobs×Classes: 아무도 못 입는 장비 {n}개");
            foreach (string x in names) log.Add("        " + x);
            if (n > 8) log.Add($"        ... 외 {n - 8}개");
            warn.Add($"검증: Jobs 와 Classes 가 어긋나 아무도 못 입는 장비가 {n}개 있습니다. "
                     + "서버는 오류를 내지 않으니 눈으로 확인해야 합니다.");
            return n;
        }

        private static int Refs(string what, string text, string rx,
                                HashSet<string> live, HashSet<string> dead,
                                List<string> log, List<string> warn, List<string> found)
        {
            if (text.Length == 0) return 0;
            var used = new HashSet<string>(
                Regex.Matches(text, rx).Cast<Match>().Select(m => m.Groups[1].Value));
            if (used.Count == 0) return 0;

            var miss = used.Where(x => !live.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (miss.Count == 0) return 0;

            foreach (string x in miss) found.Add("없는아이템|" + what + "|" + x);
            int commented = miss.Count(dead.Contains);
            log.Add($"      {what}: 참조 {used.Count:N0} / 없는 아이템 {miss.Count}"
                    + (commented > 0 ? $" (그 중 주석 처리된 것 {commented})" : ""));
            foreach (string x in miss) found.Add($"없는아이템|{what}|{x}");
            foreach (string x in miss.Take(8))
                warn.Add($"검증: {what} 이 없는 아이템 \"{x}\" 을 참조합니다"
                         + (dead.Contains(x) ? " (item_db 에 주석으로 막혀 있음)" : ""));
            if (miss.Count > 8) warn.Add($"검증: {what} 의 없는 아이템 {miss.Count - 8}건 더 있음");
            return miss.Count;
        }

        private static int Missing(string what, HashSet<string> used, HashSet<string> have,
                                   List<string> log, List<string> warn, List<string> found, bool upper)
        {
            if (used.Count == 0) return 0;

            // 비교 대상이 통째로 비었으면 그건 "서버에 하나도 없다" 가 아니라
            // 그 파일을 못 읽었다는 뜻이다. src/map 없이 db/re 만 있는 폴더를
            // 가리키면 그렇게 된다. 그대로 두면 참조 전부를 "없다" 로 기록해서
            // 기준선이 수천 줄 오염된다 (실제로 HAT_EF_ 3,824건이 그랬다).
            if (have.Count == 0)
            {
                log.Add($"      {what}: 대조할 파일을 못 읽어 건너뜁니다");
                return 0;
            }

            var miss = used.Where(x => !have.Contains(upper ? x.ToUpperInvariant() : x))
                           .OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (miss.Count == 0) return 0;
            log.Add($"      {what}: 참조 {used.Count:N0} / 없는 것 {miss.Count}");
            foreach (string x in miss) found.Add($"없는것|{what}|{x}");
            foreach (string x in miss.Take(8)) warn.Add($"검증: {what} — \"{x}\" 이 없습니다");
            if (miss.Count > 8) warn.Add($"검증: {what} — {miss.Count - 8}건 더 있음");
            return miss.Count;
        }

        private static int Dup(string what, string text, string rx,
                               List<string> log, List<string> warn, List<string> found)
        {
            if (text.Length == 0) return 0;
            var seen = new Dictionary<string, int>();
            foreach (Match m in Regex.Matches(text, rx))
            {
                string k = m.Groups[1].Value;
                seen[k] = seen.TryGetValue(k, out int v) ? v + 1 : 1;
            }
            var d = seen.Where(kv => kv.Value > 1).Select(kv => kv.Key).ToList();
            if (d.Count == 0) return 0;
            foreach (string x in d) found.Add("중복|" + what + "|" + x);
            log.Add($"      {what} 중복 {d.Count}건");
            foreach (string x in d) found.Add($"중복|{what}|{x}");
            foreach (string x in d.Take(6)) warn.Add($"검증: {what} \"{x}\" 이 여러 번 나옵니다");
            return d.Count;
        }

        private static HashSet<string> Set(string text, string rx) =>
            new HashSet<string>(Regex.Matches(text, rx).Cast<Match>()
                                     .Select(m => m.Groups[1].Value.ToUpperInvariant()));

        private static int Count(string s, char c)
        {
            int n = 0;
            foreach (char x in s) if (x == c) n++;
            return n;
        }

        private static string Read(string path, bool utf8 = false)
        {
            try { return File.Exists(path) ? File.ReadAllText(path, utf8 ? new UTF8Encoding(false) : Cp949) : ""; }
            catch { return ""; }
        }
    }
}
