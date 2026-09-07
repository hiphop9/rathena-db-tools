using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// item_db 에서 주석으로 막힌 아이템을 가리키는 참조를 같이 주석 처리한다.
    ///
    /// 2단계는 종류(Type)를 정할 근거가 없으면 아이템을 만들되 '#' 로 막아둔다.
    /// 없는 걸 지어내지 않기 위한 규칙이다. 그런데 그 아이템을 담은 상자 그룹과
    /// 리폼 항목은 살아 있는 채로 남아서, 서버가 뜰 때 이렇게 낸다.
    ///
    ///     [Error]: Unknown Item aegis_105862.
    ///     [Error]: Occurred in file 'db/re/item_group_db.yml' on line 137187
    ///
    /// 실제로 순정 rathena 에서 아이템 159개가 막혔고 그걸 가리키는 참조가
    /// 73군데 남아 오류가 100줄 넘게 났다.
    ///
    /// 여기서는 <b>참조 쪽도 같이 막는다.</b> 지우지 않는다 — 나중에 그 아이템의
    /// 종류를 정해 '#' 를 떼면, 여기 참조도 같이 살리면 되기 때문이다. 어느
    /// 아이템 때문에 막혔는지 바로 윗줄에 적어둔다.
    ///
    /// 비어버리는 껍데기는 한 단계 위까지 같이 막는다. 항목이 하나도 없는
    /// 서브그룹이나 BaseItems 가 빈 리폼 항목은 그 자체로 로더가 거부한다.
    /// </summary>
    public static class SealDeadRefsStage
    {
        public static void Run(string rathenaRoot, bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe)) return;

            // ── 살아있는 아이템 이름 ──
            // 서버의 ItemDatabase::search_aegisname 은 이름을 소문자로 바꿔 찾는다.
            // 대소문자를 따지면 item_reform 의 Ep172_Bh_knuck 이
            // item_db 의 Ep172_Bh_Knuck 을 못 찾는 것으로 보여 멀줦한 참조를 막게 된다.
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int deadCount = 0;
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                string t = DbText.Read(p);
                foreach (Match m in Regex.Matches(t, @"(?m)^    AegisName:\s+(\S+)\s*$"))
                    live.Add(m.Groups[1].Value);
                deadCount += Regex.Matches(t, @"(?m)^#    AegisName:\s+(\S+)\s*$").Count;
            }
            if (live.Count == 0) return;

            var head = new List<string>();
            int total = 0;

            total += Groups(Path.Combine(dbRe, "item_group_db.yml"), live, dryRun, backup, head);
            total += Reform(Path.Combine(dbRe, "item_reform.yml"), live, dryRun, backup, head);
            foreach (string f in new[] { "laphine_synthesis.yml", "laphine_upgrade.yml" })
                total += Simple(Path.Combine(dbRe, f), live, dryRun, backup, head);

            if (total == 0) return;

            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  마무리 — 막힌 아이템을 가리키는 참조 봉하기        ║");
            log.Add("╚══════════════════════════════════════════════════╝");
            // 주석으로 막힌 것과 아예 없는 것은 원인이 다르다. 전자는 키를 넣고
            // 다시 돌리면 줄고, 후자는 클라이언트에도 없는 아이템이라 그대로 둔다.
            log.Add(deadCount > 0
                    ? $"      item_db 에 '#' 로 막힌 아이템 {deadCount}개가 있습니다. "
                      + $"그걸 가리키는 참조까지 합쳐 {total}군데를 막았습니다"
                    : $"      없는 아이템을 가리키는 참조 {total}군데를 막았습니다");
            log.Add("        지운 게 아닙니다. 그 아이템이 생기면 여기 '#' 도 같이 떼면 됩니다.");
            foreach (string h in head) log.Add("      " + h);
            if (dryRun) log.Add("      (미리보기 - 저장 안 함)");

            warn.Add(deadCount > 0
                     ? $"참조 봉함: 종류를 못 정해 막힌 아이템 {deadCount}개 때문에 "
                       + $"상자·리폼 참조 {total}군데가 막혔습니다. divine-pride 키를 넣고 다시 돌리면 줄어듭니다."
                     : $"참조 봉함: 어디에도 없는 아이템을 가리키던 상자·리폼 참조 {total}군데를 막았습니다.");
        }

        // ────────────────────────── item_group_db ──────────────────────────

        /// <summary>
        /// 죽은 구성품을 막고, 그래서 비어버린 서브그룹·그룹도 같이 막는다.
        /// 한 번에 한 겹씩 처리하고 다시 읽는다 — 위치가 밀리는 걸 계산하지
        /// 않아도 되고, 겹치는 범위를 두 번 건드릴 일도 없다.
        /// </summary>
        private static int Groups(string path, HashSet<string> live,
                                  bool dryRun, bool backup, List<string> head)
        {
            if (!File.Exists(path)) return 0;
            string t = DbText.Read(path);
            string eol = t.Contains("\r\n") ? "\r\n" : "\n";
            int n = 0;
            var names = new List<string>();

            // 1) 죽은 구성품 한 덩이씩
            var ops = new List<(int at, int len, string why)>();
            foreach (Match e in Regex.Matches(t,
                         @"(?m)^          - Index: \d+[ \t]*\r?$((?:(?!^          - Index: )(?!^      - SubGroup: )(?!^  - Group: ).)*)",
                         RegexOptions.Singleline))
            {
                var im = Regex.Match(e.Groups[1].Value, @"(?m)^            Item: (\S+)\s*$");
                if (!im.Success || live.Contains(im.Groups[1].Value)) continue;
                int len = Trim(t, e.Index, e.Length);
                ops.Add((e.Index, len, im.Groups[1].Value));
                if (names.Count < 6 && !names.Contains(im.Groups[1].Value)) names.Add(im.Groups[1].Value);
            }
            if (ops.Count == 0) return 0;
            n = ops.Count;
            t = Apply(t, ops, eol);

            // 2) 살아있는 구성품이 하나도 안 남은 서브그룹
            t = SealEmpty(t, eol,
                          @"(?m)^      - SubGroup: \d+[ \t]*\r?$((?:(?!^      - SubGroup: )(?!^  - Group: ).)*)",
                          @"(?m)^            Item: \S+\s*$", "구성품이 다 막혀 빈 서브그룹", ref n);

            // 3) 살아있는 서브그룹이 하나도 안 남은 그룹
            t = SealEmpty(t, eol,
                          @"(?m)^  - Group: \w+[ \t]*\r?$((?:(?!^  - Group: ).)*)",
                          @"(?m)^      - SubGroup: \d+\s*$", "서브그룹이 다 막혀 빈 그룹", ref n);

            head.Add($"item_group_db.yml  {n}군데 — " + string.Join(", ", names)
                     + (names.Count >= 6 ? " …" : ""));
            Save(path, t, dryRun, backup);
            return n;
        }

        // ────────────────────────── item_reform ──────────────────────────

        private static int Reform(string path, HashSet<string> live,
                                  bool dryRun, bool backup, List<string> head)
        {
            if (!File.Exists(path)) return 0;
            string t = DbText.Read(path);
            string eol = t.Contains("\r\n") ? "\r\n" : "\n";
            int n = 0;
            var names = new List<string>();

            // 1) 죽은 BaseItem 한 덩이씩
            var ops = new List<(int at, int len, string why)>();
            foreach (Match b in Regex.Matches(t,
                         @"(?m)^      - BaseItem: (\S+)[ \t]*\r?$((?:(?!^      - BaseItem: )(?!^  - Item: ).)*)",
                         RegexOptions.Singleline))
            {
                if (live.Contains(b.Groups[1].Value)) continue;
                ops.Add((b.Index, Trim(t, b.Index, b.Length), b.Groups[1].Value));
                if (names.Count < 6 && !names.Contains(b.Groups[1].Value)) names.Add(b.Groups[1].Value);
            }
            if (ops.Count > 0) { n += ops.Count; t = Apply(t, ops, eol); }

            // 2) 죽은 Item(리폼 도구) 항목 통째로
            ops = new List<(int, int, string)>();
            foreach (Match m in Regex.Matches(t,
                         @"(?m)^  - Item: (\S+)[ \t]*\r?$((?:(?!^  - Item: ).)*)",
                         RegexOptions.Singleline))
            {
                if (live.Contains(m.Groups[1].Value)) continue;
                ops.Add((m.Index, Trim(t, m.Index, m.Length), m.Groups[1].Value));
                if (names.Count < 6 && !names.Contains(m.Groups[1].Value)) names.Add(m.Groups[1].Value);
            }
            if (ops.Count > 0) { n += ops.Count; t = Apply(t, ops, eol); }

            // 3) BaseItems 가 통째로 막혀 빈 껍데기가 된 항목
            t = SealEmpty(t, eol, @"(?m)^  - Item: \S+[ \t]*\r?$((?:(?!^  - Item: ).)*)",
                          @"(?m)^      - BaseItem: \S+\s*$", "BaseItems 가 다 막힌 리폼 항목", ref n);

            if (n == 0) return 0;
            head.Add($"item_reform.yml  {n}군데 — " + string.Join(", ", names)
                     + (names.Count >= 6 ? " …" : ""));
            Save(path, t, dryRun, backup);
            return n;
        }

        // ────────────────────────── laphine ──────────────────────────

        private static int Simple(string path, HashSet<string> live,
                                  bool dryRun, bool backup, List<string> head)
        {
            if (!File.Exists(path)) return 0;
            string t = DbText.Read(path);
            string eol = t.Contains("\r\n") ? "\r\n" : "\n";

            var ops = new List<(int at, int len, string why)>();
            var names = new List<string>();
            foreach (Match m in Regex.Matches(t,
                         @"(?m)^  - Item: (\S+)[ \t]*\r?$((?:(?!^  - Item: ).)*)",
                         RegexOptions.Singleline))
            {
                if (!live.Contains(m.Groups[1].Value))
                {
                    ops.Add((m.Index, Trim(t, m.Index, m.Length), m.Groups[1].Value));
                    if (names.Count < 6 && !names.Contains(m.Groups[1].Value)) names.Add(m.Groups[1].Value);
                    continue;
                }

                // Requirements: 안쪽도 봐야 한다.
                //
                // 바깥 아이템이 멀줦해도 재료가 서버에 없으면 로더가 그 항목을
                // 거부한다. 6단계가 주석을 푼 상자들이 여기 걸렸다 — 쉐도우 장비
                // 재료 34종이 이 서버에 아직 없었다.
                //
                // 살아있는 재료가 하나도 안 남으면 항목 자체를 막는다.
                var body = m.Groups[2].Value;
                var dead = new List<Match>();
                int alive = 0;
                foreach (Match r in Regex.Matches(body, @"(?m)^      - Item: (\S+)[ \t]*\r?$"))
                {
                    if (live.Contains(r.Groups[1].Value)) { alive++; continue; }
                    dead.Add(r);
                }
                if (dead.Count == 0) continue;

                if (alive == 0)
                {
                    ops.Add((m.Index, Trim(t, m.Index, m.Length), m.Groups[1].Value));
                    if (names.Count < 6 && !names.Contains(m.Groups[1].Value)) names.Add(m.Groups[1].Value);
                    continue;
                }
                foreach (Match r in dead)
                {
                    int at = m.Groups[2].Index + r.Index;
                    ops.Add((at, Trim(t, at, r.Length), r.Groups[1].Value));
                    if (names.Count < 6 && !names.Contains(r.Groups[1].Value)) names.Add(r.Groups[1].Value);
                }
            }
            if (ops.Count == 0) return 0;

            t = Apply(t, ops, eol);
            head.Add($"{Path.GetFileName(path)}  {ops.Count}군데 — " + string.Join(", ", names)
                     + (names.Count >= 6 ? " …" : ""));
            Save(path, t, dryRun, backup);
            return ops.Count;
        }

        // ────────────────────────── 공통 ──────────────────────────

        /// <summary>
        /// 껍데기만 남은 블록을 막는다. 안에 살아있는 알맹이가 하나도 없으면
        /// 그 블록 자체가 로더에 거부당하기 때문이다. 주석 처리된 줄('#')은
        /// 알맹이로 세지 않는다.
        /// </summary>
        private static string SealEmpty(string t, string eol, string blockRx,
                                        string itemRx, string why, ref int n)
        {
            var ops = new List<(int at, int len, string why)>();
            foreach (Match b in Regex.Matches(t, blockRx, RegexOptions.Singleline))
            {
                if (Regex.IsMatch(b.Groups[1].Value, itemRx)) continue;   // 살아있는 게 있다
                ops.Add((b.Index, Trim(t, b.Index, b.Length), why));
            }
            if (ops.Count == 0) return t;
            n += ops.Count;
            return Apply(t, ops, eol);
        }

        /// <summary>블록 끝의 줄바꿈은 범위에서 뺀다. 그래야 빈 줄이 안 생긴다.</summary>
        private static int Trim(string t, int at, int len)
        {
            while (len > 0 && (t[at + len - 1] == '\n' || t[at + len - 1] == '\r')) len--;
            return len;
        }

        /// <summary>뒤에서부터 주석 처리한다. 앞 위치가 안 밀린다.</summary>
        private static string Apply(string t, List<(int at, int len, string why)> ops, string eol)
        {
            foreach (var op in ops.OrderByDescending(x => x.at))
            {
                string chunk = t.Substring(op.at, op.len);
                // 어느 아이템 때문에 막혔는지 바로 위에 남긴다. 들여쓰기는 원본에 맞춘다.
                string indent = Regex.Match(chunk, @"^[ \t]*").Value;
                string note = indent + "# ↓ item_db 에서 '#' 로 막힌 " + op.why + " 때문에 같이 막음" + eol;
                t = t.Substring(0, op.at) + note
                    + Regex.Replace(chunk, @"(?m)^(?!#)", "#")
                    + t.Substring(op.at + op.len);
            }
            return t;
        }

        private static void Save(string path, string text, bool dryRun, bool backup)
        {
            if (dryRun) return;
            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            DbText.Write(path, text);
        }
    }
}
