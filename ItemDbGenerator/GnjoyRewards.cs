using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 라피네 뚝딱상자 보상 — 그라비티 공식 확률 공개 페이지.
    ///
    ///   https://probability.gnjoy.com/RO/RAFFINEBOX/RAFFINEBOX/0001
    ///
    /// 보상 목록은 클라이언트 lub 에도(재료만 있다), packageitem.lub 에도(일반 상자만),
    /// divine-pride 에도(상자 contains 가 비어 있다) 없다. 여기가 유일한 공개 출처다.
    ///
    /// 표 형태가 단순하다.
    ///   &lt;th&gt;상자 이름&lt;/th&gt;&lt;th&gt;개수&lt;/th&gt;&lt;th&gt;확률&lt;/th&gt;
    ///   &lt;td&gt;보상 아이템&lt;/td&gt;&lt;td&gt;1&lt;/td&gt;&lt;td&gt;25.0000%&lt;/td&gt;
    ///
    /// rAthena 가 이미 아는 29건과 대조하니 23건이 완전일치했고,
    /// 어긋난 6건도 대부분 gnjoy 쪽이 더 최신인(상위집합) 경우였다.
    /// 그래서 신뢰할 만하지만, 이름으로 매칭하는 이상 100% 는 아니므로
    /// 보상 하나라도 서버 item_db 에서 못 찾으면 그 상자는 건드리지 않는다.
    /// </summary>
    public static class GnjoyRewards
    {
        public const string Url = "https://probability.gnjoy.com/RO/RAFFINEBOX/RAFFINEBOX/0001";
        private const char NL = (char)10;

        public sealed class Reward
        {
            public string Name = "";
            public int Count = 1;
            public double Percent;
        }

        // ─────────────────────────── 가져오기 ───────────────────────────

        /// <summary>페이지를 받아 캐시에 저장한다. 실패하면 캐시라도 쓴다.</summary>
        /// <summary>
        /// 내려받은 확률표를 모아두는 곳. exe 옆 gnjoy 폴더다.
        ///
        /// 예전에는 exe 폴더에 그대로 흩뿌렸다. 냥다래 뽑기표만 60개가 넘어서
        /// 설정 파일이나 로그가 그 사이에 묻혔다. 처음 부를 때 만든다.
        /// </summary>
        public static string CacheDir
        {
            get
            {
                string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gnjoy");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        /// <summary>캐시 폴더 안의 파일 경로.</summary>
        public static string CachePath(string name) => Path.Combine(CacheDir, name);

        public static string? Fetch(string cachePath, bool refresh, List<string> log, List<string> warn)
            => FetchFrom(Url, cachePath, refresh, log, warn);

        /// <summary>주소만 다른 같은 동작. 랜덤옵션 표도 이걸 쓴다.</summary>
        public static string? FetchFrom(string url, string cachePath, bool refresh,
                                        List<string> log, List<string> warn)
        {
            if (!refresh && File.Exists(cachePath))
            {
                log.Add($"      확률표 캐시 사용 ({new FileInfo(cachePath).Length:N0} bytes)");
                return File.ReadAllText(cachePath, Encoding.UTF8);
            }

            // 배포본은 exe 하나뿐이라 캐시 파일이 없다. 그럴 땐 exe 안에 넣어둔
            // 사본을 쓴다. 이게 없으면 망이 안 되는 곳에서 9개 상자가 통째로 빠진다.
            if (!refresh)
            {
                string? packed = DataFile.Read(System.IO.Path.GetFileName(cachePath));
                if (packed != null && packed.Length > 0)
                {
                    log.Add($"      확률표 exe 내장본 사용 ({packed.Length:N0} chars)");
                    return packed;
                }
            }

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers.Add("User-Agent", "Mozilla/5.0");
                    string html = wc.DownloadString(url);
                    File.WriteAllText(cachePath, html, Encoding.UTF8);
                    log.Add($"      확률표 내려받음 ({html.Length:N0} chars)");
                    return html;
                }
            }
            catch (Exception ex)
            {
                if (File.Exists(cachePath))
                {
                    warn.Add("gnjoy: 내려받기 실패, 캐시를 씁니다 - " + ex.Message);
                    return File.ReadAllText(cachePath, Encoding.UTF8);
                }
                warn.Add("gnjoy: 확률표를 가져오지 못했습니다 - " + ex.Message);
                return null;
            }
        }

        // ─────────────────────────── 파싱 ───────────────────────────

        /// <summary>상자 이름 → 보상 목록.</summary>
        public static Dictionary<string, List<Reward>> Parse(string html)
        {
            var boxes = new Dictionary<string, List<Reward>>(StringComparer.Ordinal);

            foreach (Match tm in Regex.Matches(html, @"<table>(.*?)</table>",
                                               RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string tb = tm.Groups[1].Value;
                var th = Regex.Match(tb, @"<th[^>]*>(.*?)</th>",
                                     RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (!th.Success) continue;
                string box = Text(th.Groups[1].Value);
                if (box.Length == 0) continue;

                var rows = new List<Reward>();
                foreach (Match rm in Regex.Matches(tb, @"<tr>(.*?)</tr>",
                                                   RegexOptions.Singleline | RegexOptions.IgnoreCase))
                {
                    var tds = Regex.Matches(rm.Groups[1].Value, @"<td[^>]*>(.*?)</td>",
                                            RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    if (tds.Count < 3) continue;

                    var pm = Regex.Match(Text(tds[2].Groups[1].Value), @"^([\d.]+)\s*%");
                    if (!pm.Success) continue;

                    int cnt;
                    if (!int.TryParse(Text(tds[1].Groups[1].Value), out cnt) || cnt < 1) cnt = 1;

                    rows.Add(new Reward
                    {
                        Name = Text(tds[0].Groups[1].Value),
                        Count = cnt,
                        Percent = double.Parse(pm.Groups[1].Value,
                                               System.Globalization.CultureInfo.InvariantCulture),
                    });
                }
                if (rows.Count == 0) continue;

                List<Reward> cur;
                if (boxes.TryGetValue(box, out cur)) cur.AddRange(rows);
                else boxes[box] = rows;
            }

            ParseSpanned(html, boxes);
            return boxes;
        }

        /// <summary>
        /// 상자 이름이 &lt;th&gt; 가 아니라 rowspan 걸린 첫 칸에 들어간 표도 읽는다.
        ///
        ///   <tr><td rowspan="272">이프리트 쉐도우 뚝딱상자</td>
        ///       <td>피지컬 이어링 쉐도우</td><td>1</td><td>0.3676%</td></tr>
        ///   <tr><td>매지컬 이어링 쉐도우</td><td>1</td><td>0.3676%</td></tr>
        ///
        /// 한 페이지에 두 형식이 섞여 있다. &lt;th&gt; 쪽만 읽으면 이프리트
        /// 뚝딱상자(보상 272종)처럼 통째로 빠지는 상자가 생긴다.
        /// </summary>
        /// <summary>확률표의 랜덤옵션 한 줄.</summary>
        public class OptRow
        {
            public int Slot;
            public string Name = "";
            public int Min, Max, Rate;
        }

        /// <summary>
        /// 뚝딱상자마다 붙는 랜덤옵션 풀을 읽는다.
        ///
        /// 보상표와 옵션표가 <b>같은 &lt;table&gt; 안에</b> 이어 붙어 있다.
        ///
        ///   뚝딱상자 이름 | 결과 아이템 이름 | 개수 | 확률      ← 보상
        ///   펜던트 세공용 원석 | 타나토스의 목걸이 | 1 | 95%
        ///   랜덤옵션 | 옵션 내용 | 최소값 | 최대값 | 확률       ← 여기서부터 옵션
        ///   1옵션 | 공격속도 증가(...) | 3 | 5 | 7.6923%
        ///
        /// 상자 이름은 보상 쪽 rowspan 칸에만 있고 옵션 줄까지 이어지지 않는다.
        /// 그래서 표 단위로 앞에서 읽은 상자 이름을 기억해 뒀다가 붙인다.
        /// </summary>
        public static Dictionary<string, List<OptRow>> ParseOptions(string html)
        {
            var res = new Dictionary<string, List<OptRow>>(StringComparer.Ordinal);

            foreach (Match tm in Regex.Matches(html, @"<table[^>]*>(.*?)</table>",
                                               RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string box = "";
                bool inOpt = false;
                string slotLabel = "";
                int slotLeft = 0;

                foreach (Match tr in Regex.Matches(tm.Groups[1].Value, @"<tr[^>]*>(.*?)</tr>",
                                                   RegexOptions.Singleline | RegexOptions.IgnoreCase))
                {
                    var cells = Regex.Matches(tr.Groups[1].Value, @"<(t[dh])([^>]*)>(.*?)</\1>",
                                              RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    if (cells.Count == 0) continue;
                    var v = cells.Cast<Match>().Select(c => Text(c.Groups[3].Value)).ToList();

                    // 옵션표가 시작되는 머리글
                    if (v.Any(x => x == "옵션 내용")) { inOpt = true; slotLeft = 0; continue; }

                    if (!inOpt)
                    {
                        // 보상 줄. 첫 칸에 rowspan 이 걸린 것이 상자 이름이다.
                        var rs = Regex.Match(cells[0].Groups[2].Value, @"rowspan=""?(\d+)");
                        if (rs.Success && v[0].Length > 0 && !v[0].Contains("옵션")) box = v[0];
                        continue;
                    }

                    if (box.Length == 0) continue;

                    // "1옵션" 은 rowspan 으로 여러 줄에 걸린다
                    int at = 0;
                    if (slotLeft <= 0)
                    {
                        if (v.Count < 5) continue;
                        slotLabel = v[0];
                        var rs = Regex.Match(cells[0].Groups[2].Value, @"rowspan=""?(\d+)");
                        slotLeft = rs.Success ? int.Parse(rs.Groups[1].Value) : 1;
                        at = 1;
                    }
                    else if (v.Count < 4) continue;

                    slotLeft--;
                    var sm = Regex.Match(slotLabel, @"(\d+)");
                    if (!sm.Success) continue;
                    int slot = int.Parse(sm.Groups[1].Value);
                    if (slot < 1 || slot > 5) continue;

                    string name = v[at];
                    int min, max;
                    if (!int.TryParse(v[at + 1], out min)) continue;
                    if (!int.TryParse(v[at + 2], out max)) continue;
                    var pm = Regex.Match(v[at + 3], @"^([\d.]+)\s*%$");
                    if (!pm.Success) continue;
                    double pc = double.Parse(pm.Groups[1].Value,
                                             System.Globalization.CultureInfo.InvariantCulture);

                    List<OptRow> lst;
                    if (!res.TryGetValue(box, out lst)) res[box] = lst = new List<OptRow>();
                    lst.Add(new OptRow { Slot = slot, Name = name, Min = min, Max = max,
                                         Rate = (int)Math.Round(pc * 100) });
                }
            }
            return res;
        }

        private static void ParseSpanned(string html, Dictionary<string, List<Reward>> boxes)
        {
            const int NC = 4;
            var carry = new Dictionary<int, (string V, int Left)>();

            foreach (Match tr in Regex.Matches(html, @"<tr[^>]*>(.*?)</tr>",
                                               RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                var cells = Regex.Matches(tr.Groups[1].Value, @"<(t[dh])([^>]*)>(.*?)</\1>",
                                          RegexOptions.Singleline | RegexOptions.IgnoreCase);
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

                string box = row[0] ?? "", name = row[1] ?? "";
                if (box.Length == 0 || name.Length == 0) continue;

                var pm = Regex.Match(row[3] ?? "", @"^([\d.]+)\s*%$");
                if (!pm.Success) continue;

                int cnt;
                if (!int.TryParse(row[2], out cnt) || cnt < 1) cnt = 1;

                List<Reward> lst;
                if (!boxes.TryGetValue(box, out lst)) boxes[box] = lst = new List<Reward>();

                // <th> 쪽에서 이미 읽은 것과 겹치면 넣지 않는다
                if (lst.Any(x => x.Name == name && x.Count == cnt)) continue;

                lst.Add(new Reward
                {
                    Name = name,
                    Count = cnt,
                    Percent = double.Parse(pm.Groups[1].Value,
                                           System.Globalization.CultureInfo.InvariantCulture),
                });
            }
        }

        private static string Text(string s)
        {
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        /// <summary>확률(%) → rAthena Rate. 만분율 정수로 쓴다 (25% → 2500).</summary>
        public static int Rate(double percent)
        {
            int r = (int)Math.Round(percent * 100.0);
            return r < 1 ? 1 : r;
        }
    }
}
