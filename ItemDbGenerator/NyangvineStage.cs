using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 말랑도 헤이담 펠로우의 의상 교환 목록을 gnjoy 확률표에서 만든다.
    ///
    /// NPC 는 배열 두 개가 짝으로 돈다.
    ///     $@hd_box_list[i]       = 의상 인챈트 스톤 상자 아이템 번호
    ///     $@hd_item_list_&lt;i&gt; = 그 상자와 바꿀 수 있는 의상들
    ///
    /// 이 배열은 양쪽에 다 쓰인다. 냥다래 20개를 내면 F_GiveHaedamCostume 이
    /// $@hd_item_list_&lt;rand&gt; 에서 의상 하나를 뽑아 주고, 그 의상을 다시
    /// 내면 같은 자리의 상자를 준다. 그래서 한쪽만 늘리면 안 된다. 상자만
    /// 늘리면 빈 자리가 뽑혀서 손님이 냥다래 20개를 그냥 잃는다.
    ///
    /// 목록의 근거:
    ///   상자와 "냥다래 의상" 뽑기는 같은 점검에 함께 나온다.
    ///     상자41 2025.10.14 ↔ CKR/0041 2025년 10월 냥다래 의상
    ///     상자42 2026.01.20 ↔ CKR/0047 2026년 1월 냥다래 의상
    ///   상자 N 의 목록 = 그 상자가 나온 뒤 다음 상자가 나오기 전까지의
    ///   뽑기표에 "처음 등장한" 의상들이다. 뽑기표는 옛 의상을 계속 끼워
    ///   넣지만 신규는 확률이 높고(11.1%) 다음 회차부터 떨어진다(5.0 → 3.7%).
    ///   그래서 첫 등장 시점으로 가른다.
    ///
    /// 검증: 이 방법으로 뽑은 상자39·40 의 12종이 NPC 에 이미 적혀 있던
    /// 12종과 완전히 같았다. 상자41 은 12종이 나오는데 NPC 에는 8종만
    /// 있었고, 그 8종은 모두 12종 안에 들어 있었다(사람이 채우다 만 것).
    /// </summary>
    public static class NyangvineStage
    {
        private const string Host = "https://probability.gnjoy.com";

        /// <summary>의상 인챈트 스톤 상자 목록 (검색어: 의상 인챈트 스톤 상자)</summary>
        private const string BoxSearch = Host +
            "/RO/LIST1?SearchText=%EC%9D%98%EC%83%81%20%EC%9D%B8%EC%B1%88%ED%8A%B8%20%EC%8A%A4%ED%86%A4%20%EC%83%81%EC%9E%90";

        /// <summary>냥다래 의상 뽑기 목록 (검색어: 냥다래 의상). 여러 쪽이다.</summary>
        private const string NySearch = Host +
            "/RO/LIST1?SearchText=%EB%83%A5%EB%8B%A4%EB%9E%98%20%EC%9D%98%EC%83%81&page=";

        private static Encoding Cp949 => Encoding.GetEncoding(949);

        public static void Run(string rathenaRoot, string cacheDir, bool refresh,
                               bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string npc = Path.Combine(rathenaRoot, "npc", "re", "merchants", "malangdo_costume.txt");
            if (!File.Exists(npc)) return;

            string text = DbText.Read(npc);

            // rathena 원본은 상자마다 구역이 따로라 이 구조가 없다. 그때는 건드리지 않는다.
            if (!text.Contains("$@hd_box_list")) return;

            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  9b단계 — 말랑도 의상 교환 목록 (gnjoy 냥다래)      ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            var boxDate = BoxDates(cacheDir, refresh, warn);
            if (boxDate.Count == 0) { warn.Add("냥다래: 상자 출시일을 못 읽었습니다."); return; }

            int maxBox = MaxBoxInList(text, rathenaRoot);
            if (maxBox == 0) { warn.Add("냥다래: $@hd_box_list 에서 상자 번호를 못 알아냈습니다."); return; }

            var todo = boxDate.Keys.Where(n => n > maxBox).OrderBy(n => n).ToList();
            if (todo.Count == 0) { log.Add("      채울 것 없음 (이미 최신)"); return; }

            var debut = Debuts(cacheDir, refresh, log, warn);
            if (debut.Count == 0) { warn.Add("냥다래: 뽑기표를 못 읽었습니다."); return; }
            log.Add($"      상자 {boxDate.Count}개 / 뽑기표 의상 {debut.Count}종 / 채울 상자 {todo.Count}개");

            var name2id = ItemNames(rathenaRoot);
            int next = Regex.Matches(text, @"setarray\s+\$@hd_item_list_(\d+)\[0\]").Count;

            var ins = new StringBuilder();
            int made = 0;
            foreach (int n in todo)
            {
                string from = boxDate[n];
                string to = boxDate.ContainsKey(n + 1) ? boxDate[n + 1] : "9999.99.99";

                var names = debut.Where(kv => string.CompareOrdinal(kv.Value, from) >= 0
                                           && string.CompareOrdinal(kv.Value, to) < 0)
                                 .Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();

                var ids = new List<int>();
                var lost = new List<string>();
                foreach (string nm in names)
                {
                    int id;
                    if (name2id.TryGetValue(nm, out id)) { if (!ids.Contains(id)) ids.Add(id); }
                    else lost.Add(nm);
                }

                if (ids.Count == 0)
                {
                    warn.Add($"냥다래: 상자{n} 의 의상을 하나도 못 찾아 목록을 만들지 않았습니다. "
                             + "이 상자는 NPC 에 들어가지 않습니다.");
                    continue;
                }
                if (lost.Count > 0)
                    warn.Add($"냥다래: 상자{n} 의 의상 {lost.Count}종이 item_db 에 없습니다 - "
                             + string.Join(", ", lost.Take(5)));

                // 분기가 아직 안 끝났으면 앞으로 더 늘어난다
                string open = boxDate.ContainsKey(n + 1)
                            ? "" : " (분기 진행중 — 다음 뽑기가 나오면 늘어난다)";

                ins.Append("\n\t// 상자").Append(n).Append(" (").Append(from)
                   .Append("~) gnjoy 냥다래 의상 확률표에서 이 분기에 처음 나온 의상").Append(open)
                   .Append("\n\tsetarray $@hd_item_list_").Append(next + made).Append("[0], ")
                   .Append(string.Join(", ", ids)).Append(";");

                log.Add($"      상자{n}: 의상 {ids.Count}종 → $@hd_item_list_{next + made}");
                made++;
            }
            if (made == 0) return;

            // 마지막 $@hd_item_list_ 바로 뒤에 붙인다
            Match? last = null;
            foreach (Match m in Regex.Matches(text, @"setarray\s+\$@hd_item_list_\d+\[0\][^;]*;")) last = m;
            if (last == null) { warn.Add("냥다래: 넣을 자리를 못 찾았습니다."); return; }

            string body = ins.ToString();
            if (text.Contains("\r\n")) body = body.Replace("\n", "\r\n");

            int at = last.Index + last.Length;
            string outText = text.Substring(0, at) + body + text.Substring(at);

            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }
            if (backup && !File.Exists(npc + ".bak")) File.Copy(npc, npc + ".bak");
            DbText.Write(npc, outText);
            log.Add("      저장: npc/re/merchants/malangdo_costume.txt");
        }

        /// <summary>
        /// $@hd_box_list 에 든 아이템 번호를 상자 번호로 바꿔 가장 큰 것을 찾는다.
        /// 이 번호보다 뒤에 나온 상자만 새로 만든다.
        /// </summary>
        private static int MaxBoxInList(string text, string root)
        {
            var m = Regex.Match(text, @"setarray\s+\$@hd_box_list\[0\]\s*,(.*?);", RegexOptions.Singleline);
            if (!m.Success) return 0;

            var byId = new Dictionary<int, int>();
            foreach (string f in new[] { "item_db_usable.yml", "item_db_etc.yml" })
            {
                string p = Path.Combine(root, "db", "re", f);
                if (!File.Exists(p)) continue;
                foreach (Match e in Regex.Matches(DbText.Read(p),
                             @"(?m)^  - Id: (\d+)\r?\n    AegisName: \S+\r?\n    Name: 의상 인챈트 스톤 상자(\d*)\s*$"))
                {
                    string d = e.Groups[2].Value;
                    byId[int.Parse(e.Groups[1].Value)] = d.Length == 0 ? 1 : int.Parse(d);
                }
            }

            int max = 0;
            foreach (Match d in Regex.Matches(m.Groups[1].Value, @"\d+"))
            {
                int n;
                if (byId.TryGetValue(int.Parse(d.Value), out n) && n > max) max = n;
            }
            return max;
        }

        /// <summary>의상 이름 → 아이템 번호</summary>
        private static Dictionary<string, int> ItemNames(string root)
        {
            var map = new Dictionary<string, int>();
            string p = Path.Combine(root, "db", "re", "item_db_equip.yml");
            if (!File.Exists(p)) return map;
            foreach (Match m in Regex.Matches(DbText.Read(p),
                         @"(?m)^  - Id: (\d+)\r?\n    AegisName: \S+\r?\n    Name: (.*)$"))
            {
                string nm = m.Groups[2].Value.Trim().Trim('"');
                if (nm.Length > 0 && !map.ContainsKey(nm)) map[nm] = int.Parse(m.Groups[1].Value);
            }
            return map;
        }

        /// <summary>상자 번호 → 게시일 (yyyy.MM.dd)</summary>
        private static Dictionary<int, string> BoxDates(string dir, bool refresh, List<string> warn)
        {
            var res = new Dictionary<int, string>();
            var quiet = new List<string>();
            string? html = GnjoyRewards.FetchFrom(BoxSearch,
                    Path.Combine(dir, "boxlist.html"), refresh, quiet, warn);
            if (html == null) return res;

            foreach (Match r in Regex.Matches(html, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline))
            {
                // 이름이 &#xC758;&#xC0C1; 같은 숫자 엔티티로 온다. 풀어야 한글로 맞출 수 있다.
                string row = System.Net.WebUtility.HtmlDecode(r.Groups[1].Value);
                var nm = Regex.Match(row, @"의상\s*인챈트\s*스톤\s*상자\s*(\d+)");
                var dt = Regex.Match(row, @"(\d{4}\.\d{2}\.\d{2})");
                if (nm.Success && dt.Success) res[int.Parse(nm.Groups[1].Value)] = dt.Groups[1].Value;
            }
            return res;
        }

        /// <summary>의상 이름 → 처음 등장한 뽑기표의 게시일</summary>
        private static Dictionary<string, string> Debuts(string dir, bool refresh,
                                                         List<string> log, List<string> warn)
        {
            var quiet = new List<string>();

            // 목록 쪽들 : CKR 번호 → 게시일
            var pub = new Dictionary<string, string>();
            for (int page = 1; page <= 8; page++)
            {
                string? html = GnjoyRewards.FetchFrom(NySearch + page,
                        Path.Combine(dir, $"ny_{page}.html"), refresh, quiet, warn);
                if (html == null) break;

                int before = pub.Count;
                foreach (Match r in Regex.Matches(html, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline))
                {
                    var c = Regex.Match(r.Groups[1].Value, @"CKR/(\d+)");
                    var d = Regex.Match(r.Groups[1].Value, @"(\d{4}\.\d{2}\.\d{2})");
                    if (c.Success && d.Success) pub[c.Groups[1].Value] = d.Groups[1].Value;
                }
                if (pub.Count == before) break;      // 더 없는 쪽
            }

            var debut = new Dictionary<string, string>();
            if (pub.Count == 0) return debut;
            log.Add($"      냥다래 뽑기표 {pub.Count}회분");

            // 날짜순으로 훑으며 처음 보는 이름을 기록한다. 순서가 뒤집히면
            // 재탕된 회차가 데뷔로 잡혀서 엉뚱한 상자에 붙는다.
            foreach (var kv in pub.OrderBy(x => x.Value, StringComparer.Ordinal))
            {
                string? html = GnjoyRewards.FetchFrom(Host + "/RO/LIST1/CKR/" + kv.Key,
                        Path.Combine(dir, $"ckr_{kv.Key}.html"), refresh, quiet, warn);
                if (html == null) continue;

                foreach (Match r in Regex.Matches(html, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline))
                {
                    var cells = Regex.Matches(r.Groups[1].Value, @"<td[^>]*>(.*?)</td>",
                                              RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    if (cells.Count < 3) continue;
                    string nm = Clean(cells[0].Groups[1].Value);
                    if (!nm.StartsWith("의상")) continue;
                    if (!debut.ContainsKey(nm)) debut[nm] = kv.Value;
                }
            }
            return debut;
        }

        private static string Clean(string s)
            => System.Net.WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]+>", "")).Trim();
    }
}
