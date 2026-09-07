using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 11단계 — 소모품 버프 상태이상.
    ///
    /// buff_status.txt 에 적힌 항목을 서버 세 곳에 넣는다.
    ///   src/map/status.hpp        enum sc_type 의 SC_MAX 앞에 SC_XXX
    ///   db/re/status.yml          Status / Icon / Flags / Script
    ///   db/re/item_db_usable.yml  해당 아이템에 sc_start 한 줄
    ///
    /// 왜 표를 사람이 적는가:
    ///   클라이언트가 주는 건 EFST 이름·번호(efstids.lub)와 아이콘 설명뿐이고,
    ///   "무슨 보너스를 몇 주는가" 는 서버 자료라 클라이언트에 없다.
    ///   아이템 설명문에 문장으로는 적혀 있지만, 그걸 자동으로 옮기려 하면
    ///   어느 SC_ 상수에 붙일지가 안 정해진다. rAthena 기존 소모품 574건으로
    ///   재봤더니 문구→상수 정확도가 12~71% 였다. 그래서 자동 생성하지 않고
    ///   laphine_rewards.txt 처럼 사람이 확인한 것만 표에 적는다.
    ///
    /// 이미 들어 있으면 건드리지 않는다. 몇 번 돌려도 결과가 같다.
    /// </summary>
    public static class BuffStatusStage
    {
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        private sealed class Entry
        {
            public string Sc = "";          // SC_NOODLE_FES_4
            public int ItemId;
            public string ItemName = "";
            public int Duration;            // 밀리초
            public List<string> Script = new List<string>();
        }

        public static void Run(string rathenaRoot, bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            string table = DataFile.Path("buff_status.txt");
            if (!File.Exists(table)) return;

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string hppPath = Path.Combine(rathenaRoot, "src", "map", "status.hpp");
            string ymlPath = Path.Combine(dbRe, "status.yml");
            string itemPath = Path.Combine(dbRe, "item_db_usable.yml");
            if (!File.Exists(hppPath) || !File.Exists(ymlPath) || !File.Exists(itemPath)) return;

            var list = Parse(File.ReadAllText(table, new UTF8Encoding(false)));
            if (list.Count == 0) return;

            var head = new List<string>
            {
                "╔══════════════════════════════════════════════════╗",
                "║  11단계 — 소모품 버프 상태이상                      ║",
                "╚══════════════════════════════════════════════════╝",
            };
            bool printed = false;
            void Head() { if (!printed) { log.AddRange(head); printed = true; } }

            int a = Hpp(hppPath, list, dryRun, backup, log, Head);
            a += Export(Path.Combine(rathenaRoot, "src", "map", "script_constants.hpp"),
                        list, dryRun, backup, log, Head);
            int b = Yml(ymlPath, list, dryRun, backup, log, Head);
            int c = Items(itemPath, list, dryRun, backup, log, warn, Head);

            if (a + b + c == 0) return;
            Head();
            if (a > 0) log.Add("      ※ 서버 재컴파일이 필요합니다.");
        }

        /// <summary>
        /// 표를 읽는다. "보류" 구역 뒤는 무시한다 — 근거가 모자라 일부러 뺀 것들이다.
        /// </summary>
        private static List<Entry> Parse(string text)
        {
            int cut = text.IndexOf("보류 —", StringComparison.Ordinal);
            if (cut > 0) text = text.Substring(0, cut);

            var res = new List<Entry>();
            foreach (Match m in Regex.Matches(text,
                         @"(?m)^(SC_\w+)\s*\|\s*(\d+)\s*([^|]*?)\s*\|\s*(\d+)\s*\r?\n((?:[ \t]+\S.*\r?\n)+)"))
            {
                var e = new Entry
                {
                    Sc = m.Groups[1].Value,
                    ItemId = int.Parse(m.Groups[2].Value),
                    ItemName = m.Groups[3].Value.Trim(),
                    Duration = int.Parse(m.Groups[4].Value),
                };
                foreach (string raw in m.Groups[5].Value.Split('\n'))
                {
                    string s = raw.Trim();
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    e.Script.Add(s);
                }
                if (e.Script.Count > 0) { Indent(e.Script); res.Add(e); }
            }
            return res;
        }

        /// <summary>
        /// 조건 블록 안을 3칸씩 들여쓴다. rAthena 기존 스크립트의 관례로,
        /// item_db_equip.yml 의 if 블록 안 첫 줄을 세면 9칸(본문 6 + 3)이 96% 다.
        /// 표를 읽을 때 앞 공백을 떼기 때문에 여기서 다시 붙인다.
        /// </summary>
        private static void Indent(List<string> lines)
        {
            int depth = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0) continue;
                if (t.StartsWith("}")) depth--;
                if (depth < 0) depth = 0;
                lines[i] = new string(' ', depth * 3) + t;
                if (t.EndsWith("{")) depth++;
            }
        }

        /// <summary>EFST_NOODLE_FES_4 → Noodle_Fes_4. status.yml 이 쓰는 표기다.</summary>
        private static string Title(string name)
        {
            var parts = name.Split('_');
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Length > 0)
                    parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant();
            return string.Join("_", parts);
        }

        private static int Hpp(string path, List<Entry> list, bool dryRun, bool backup,
                               List<string> log, Action head)
        {
            string s = File.ReadAllText(path, new UTF8Encoding(false));
            var add = list.Where(e => !Regex.IsMatch(s, @"\b" + e.Sc + @"\b")).ToList();
            if (add.Count == 0) return 0;

            // CRLF 를 먼저 찾아야 한다. "\n\tSC_MAX" 로 먼저 찾으면 CRLF 한가운데를
            // 가리켜서 앞줄의 줄바꿈이 \r 하나만 남고 깨진다.
            int at = s.IndexOf("\r\n\tSC_MAX,", StringComparison.Ordinal);
            if (at < 0) at = s.IndexOf("\n\tSC_MAX,", StringComparison.Ordinal);
            if (at < 0) return 0;

            // 이 파일은 CRLF 다. LF 로 끼워 넣으면 한 파일에 둘이 섞인다.
            string eol = s.Contains("\r\n") ? "\r\n" : "\n";
            var sb = new StringBuilder();
            sb.Append(eol).Append(eol);
            sb.Append("\t// 소모품 버프. 클라이언트 efstids.lub 의 EFST_ 이름을 그대로 따왔다.").Append(eol);
            sb.Append("\t// 효과 본문과 근거는 buff_status.txt 에 있다.").Append(eol);
            foreach (var e in add) sb.Append('\t').Append(e.Sc).Append(',').Append(eol);
            string body = sb.ToString();
            if (body.EndsWith(eol)) body = body.Substring(0, body.Length - eol.Length);

            head();
            log.Add($"      status.hpp: SC_ 상수 {add.Count}개 추가");
            foreach (var e in add.Take(6)) log.Add("        " + e.Sc);
            if (add.Count > 6) log.Add($"        ... 외 {add.Count - 6}개");
            if (dryRun) return add.Count;

            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            File.WriteAllText(path, s.Substring(0, at) + body + s.Substring(at), new UTF8Encoding(false));
            return add.Count;
        }

        /// <summary>
        /// script_constants.hpp 에 export_constant 를 넣는다.
        ///
        /// enum 에만 넣으면 안 된다. status.yml 로더가 이름을 이렇게 찾는다.
        ///     std::string status_constant = "SC_" + status_name;
        ///     if (!script_get_constant(status_constant.c_str(), &constant))
        ///         invalidWarning("Invalid Status %s")
        /// 스크립트 엔진에 등록돼 있어야 조회가 되므로 export 가 없으면
        /// 서버가 "Invalid Status Noodle_Fes_1" 로 전부 거부한다.
        /// (5단계 모자효과가 enum + export 를 같이 넣는 것과 같은 이유다)
        /// </summary>
        private static int Export(string path, List<Entry> list, bool dryRun, bool backup,
                                  List<string> log, Action head)
        {
            if (!File.Exists(path)) return 0;
            string s = File.ReadAllText(path, new UTF8Encoding(false));

            var add = list.Where(e => !s.Contains("export_constant(" + e.Sc + ")")).ToList();
            if (add.Count == 0) return 0;

            // 마지막 SC_ export 뒤에 붙인다.
            // 줄끝 앵커($)를 쓰면 안 된다. 그러면 CRLF 의 앞쪽 문자까지
            // 매치에 들어가서 삽입 위치가 줄바꿈 한가운데가 되고 줄이 깨진다.
            // 세미콜론에서 끊어야 정확히 그 뒤에 붙는다.
            var ms = Regex.Matches(s, @"(?m)^[ 	]*export_constant\(SC_\w+\);");
            if (ms.Count == 0) return 0;
            Match last = ms[ms.Count - 1];

            string eol = s.Contains("\r\n") ? "\r\n" : "\n";
            string indent = Regex.Match(last.Value, @"^[ 	]*").Value;
            var sb = new StringBuilder();
            foreach (var e in add)
                sb.Append(eol).Append(indent).Append("export_constant(").Append(e.Sc).Append(");");

            head();
            log.Add($"      script_constants.hpp: export {add.Count}개 추가");
            if (dryRun) return add.Count;

            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            int at = last.Index + last.Length;
            File.WriteAllText(path, s.Substring(0, at) + sb + s.Substring(at), new UTF8Encoding(false));
            return add.Count;
        }

        private static int Yml(string path, List<Entry> list, bool dryRun, bool backup,
                               List<string> log, Action head)
        {
            string s = DbText.Read(path);
            string eol = s.Contains("\r\n") ? "\r\n" : "\n";

            var sb = new StringBuilder();
            int n = 0;
            foreach (var e in list)
            {
                string name = Title(e.Sc.Substring(3));
                if (Regex.IsMatch(s, @"(?mi)^  - Status: " + Regex.Escape(name) + @"\s*$")) continue;

                sb.Append("  - Status: ").Append(name).Append(eol);
                sb.Append("    Icon: EFST_").Append(e.Sc.Substring(3)).Append(eol);
                sb.Append("    Flags:").Append(eol);
                foreach (string f in new[] { "NoClearbuff", "NoDispell", "NoBanishingBuster", "NoClearance" })
                    sb.Append("      ").Append(f).Append(": true").Append(eol);
                sb.Append("    Script: |").Append(eol);
                foreach (string l in e.Script) sb.Append("      ").Append(l).Append(eol);
                n++;
            }
            if (n == 0) return 0;

            head();
            log.Add($"      status.yml: 상태 {n}개 추가");
            if (dryRun) return n;

            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            DbText.Write(path, s.TrimEnd('\r', '\n') + eol + sb);
            return n;
        }

        private static int Items(string path, List<Entry> list, bool dryRun, bool backup,
                                 List<string> log, List<string> warn, Action head)
        {
            string s = DbText.Read(path);
            string eol = s.Contains("\r\n") ? "\r\n" : "\n";
            int n = 0;

            // 뒤에서부터 넣어야 앞 블록의 위치가 안 밀린다
            foreach (var e in list.OrderByDescending(x => x.ItemId))
            {
                var m = Regex.Match(s, @"(?m)^  - Id: " + e.ItemId + @"\r?\n((?:(?!^  - Id: ).)*)",
                                    RegexOptions.Singleline);
                if (!m.Success)
                {
                    warn.Add($"버프: item_db 에 {e.ItemId} \"{e.ItemName}\" 이 없습니다.");
                    continue;
                }
                string blk = m.Groups[1].Value;
                if (blk.Contains("sc_start " + e.Sc + ",")) continue;
                if (blk.Contains("    Script:"))
                {
                    warn.Add($"버프: {e.ItemId} \"{e.ItemName}\" 은 이미 Script 가 있어 건너뜁니다. "
                             + $"직접 sc_start {e.Sc},{e.Duration},1; 을 넣으세요.");
                    continue;
                }

                // 빈 줄·주석을 건너뛰고 실제 내용이 있는 마지막 줄 뒤에 넣는다.
                // 블록 정규식이 "다음 '  - Id:' 전까지" 라 파일 끝의 주석 안내까지
                // 딸려들어온다. 그 뒤에 붙이면 주석을 푸는 순간 Script 가 엉뚝한
                // 아이템에 달라붙는다. FillScriptStage 와 같은 이유다.
                int end = m.Index + m.Length;
                while (end > m.Index)
                {
                    while (end > m.Index && (s[end - 1] == '\n' || s[end - 1] == '\r')) end--;
                    int ls = end;
                    while (ls > m.Index && s[ls - 1] != '\n') ls--;
                    string tail = s.Substring(ls, end - ls);
                    if (tail.Trim().Length == 0 || tail.TrimStart().StartsWith("#")) { end = ls; continue; }
                    break;
                }
                s = s.Substring(0, end)
                  + eol + "    Script: |"
                  + eol + $"      sc_start {e.Sc},{e.Duration},1;"
                  + s.Substring(end);
                n++;
            }
            if (n == 0) return 0;

            head();
            log.Add($"      item_db_usable.yml: sc_start {n}개 추가");
            foreach (var e in list.Take(5)) log.Add($"        {e.ItemId}  {e.ItemName}");
            if (n > 5) log.Add($"        ... 외 {n - 5}개");
            if (dryRun) return n;

            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
            DbText.Write(path, s);
            return n;
        }
    }
}
