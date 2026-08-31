using System.Text;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 설명문 효과 문구 → rAthena bonus 변환.
    ///
    /// 규칙은 코드가 아니라 effect_rules.txt 에 있다.
    /// 클라이언트가 새 문구를 쓰면 그 파일에 한 줄 추가하면 되고 재빌드가 필요 없다.
    ///
    /// 세 종류를 쓴다.
    ///   일반   : 문구 → bonus
    ///   @COND  : 줄 앞의 조건을 떼고, 나머지를 변환한 뒤 if (조건) { } 로 감싼다
    ///   @PER   : "3제련 당" 처럼 수치에 곱해지는 것. n → n*(.@r/3)
    ///
    /// 조건과 배수를 클라이언트 lua 제어흐름에서 뽑으려 하면 정확도가 42% 밖에 안 된다.
    /// (temp 변수가 제련도인지 레벨인지 구분이 안 된다)
    /// 설명문에는 "7제련 시" 라고 그대로 적혀 있으므로 그쪽을 읽는다.
    ///
    /// 규칙에 없는 문구는 추측하지 않고 TODO 로 남긴다.
    /// </summary>
    public sealed class EffectRules
    {
        private sealed class Rule
        {
            public Regex Pattern = null!;
            public string Replace = "";
            public string OnlyType = "";
        }

        /// <summary>
        /// 한글 스킬 이름 → rAthena 스킬 이름.
        ///
        /// "쉴드 슬램 데미지 10% 증가" 같은 문구를
        /// bonus2 bSkillAtk,"IG_SHIELD_SLAM",10; 으로 바꾸는 데 쓴다.
        /// 정규식 규칙으로는 표를 찾아볼 수 없어서 코드로 처리한다.
        ///
        /// 표는 클라이언트 skilldescript 의 [SKID.이름] = { "한글명(English)" ... }
        /// 에서 만든다. 서버 skill_db 에 실제로 있는 스킬만 남긴다.
        /// 없는 이름을 쓰면 아이템 DB 가 통째로 로드에 실패한다.
        /// </summary>
        private Dictionary<string, string> _skillKor = new Dictionary<string, string>();

        /// <summary>
        /// 서버 skill_db.yml 에 실제로 들어있는 스킬 이름.
        ///
        /// 여기 없는 스킬로 bonus2 bSkillAtk 를 쓰면 그 줄만 실패하는 게 아니라
        /// 아이템 DB 파일 전체가 로드에 실패한다. 그래서 만들되 주석으로 낸다.
        /// 나중에 스킬이 서버에 들어오면 '//' 만 지우면 된다.
        /// </summary>
        private HashSet<string> _skillHave = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void SetSkillNames(Dictionary<string, string> map, HashSet<string> have)
        {
            _skillKor = map;
            _skillHave = have;
        }

        public int SkillNameCount => _skillKor.Count;

        private static readonly Regex SkillDmg = new Regex(
            @"([가-힣A-Za-z0-9 ,()/·\-]+?)\s*(?:데미지|피해)\s*(\d+)\s*%\s*(?:추가\s*)?증가",
            RegexOptions.Compiled);

        private readonly List<Rule> _plain = new List<Rule>();
        private readonly List<Rule> _cond = new List<Rule>();
        private readonly List<Rule> _per = new List<Rule>();

        public int Count => _plain.Count + _cond.Count + _per.Count;

        private static readonly Regex Duration = new Regex(@"(\d+)\s*(분|초)간");

        public static string DefaultPath =>
            DataFile.Path("effect_rules.txt");

        public static EffectRules Load(string path, List<string> warn)
        {
            var r = new EffectRules();
            if (!File.Exists(path))
            {
                warn.Add("효과규칙: " + Path.GetFileName(path) + " 이 없어 Script 자동생성을 건너뜁니다.");
                return r;
            }

            int no = 0;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                no++;
                string line = raw.TrimEnd();
                if (line.Length == 0 || line.TrimStart().StartsWith("#")) continue;

                var cols = line.Split('\t');
                cols = cols.Where(x => x.Length > 0).ToArray();
                if (cols.Length < 2) continue;

                string tag = "", onlyType = "";
                if (cols[0].StartsWith("@"))
                {
                    tag = cols[0].Substring(1).Trim();
                    cols = cols.Skip(1).ToArray();
                    if (cols.Length < 2) continue;
                }

                // @Usable 처럼 Type 제한인 경우
                if (tag.Length > 0 && tag != "COND" && tag != "PER")
                {
                    onlyType = tag;
                    tag = "";
                }

                try
                {
                    var rule = new Rule
                    {
                        Pattern = new Regex(cols[0].Trim(), RegexOptions.Compiled),
                        Replace = cols[1].Trim(),
                        OnlyType = onlyType,
                    };
                    if (tag == "COND") r._cond.Add(rule);
                    else if (tag == "PER") r._per.Add(rule);
                    else r._plain.Add(rule);
                }
                catch (Exception ex)
                {
                    warn.Add($"효과규칙 {no}줄: 정규식 오류 - {ex.Message}");
                }
            }
            return r;
        }

        /// <summary>한 줄을 bonus 목록으로. 배수가 있으면 수치에 곱한다.</summary>
        /// <param name="anyType">
        /// 조건·배수 접두가 붙은 줄이면 true. 그런 줄은 "3제련 당 MATK + 7" 처럼
        /// 무기 성능 표기와 헷갈릴 여지가 없으므로 Type 제한을 풀어준다.
        /// </param>
        /// <summary>
        /// "A, B 데미지 N% 증가" → bonus2 bSkillAtk,"A",N; bonus2 bSkillAtk,"B",N;
        ///
        /// 스킬 이름을 하나라도 못 찾으면 아무것도 내놓지 않는다. 반쪽만 만들면
        /// 나머지가 조용히 사라져서 원본보다 나쁜 결과가 된다.
        /// </summary>
        private List<string> SkillDamage(string line)
        {
            var outp = new List<string>();
            if (_skillKor.Count == 0) return outp;

            var m = SkillDmg.Match(line);
            if (!m.Success) return outp;

            string names = m.Groups[1].Value;
            // "9제련 시," 같은 앞머리는 조건 처리가 이미 떼어냈지만 남아 있으면 지운다
            names = Regex.Replace(names, @"^.*?(?:시|당)\s*,\s*", "");

            var found = new List<string>();
            foreach (string one in Expand(names))
            {
                foreach (string raw in one.Split(','))
                {
                    string k = raw.Trim();
                    if (k.Length == 0) continue;
                    string? v = Lookup(k);
                    if (v == null) return new List<string>();
                    if (!found.Contains(v)) found.Add(v);
                }
            }
            if (found.Count == 0) return outp;

            // 하나라도 서버에 없으면 이 줄 전체를 주석으로 낸다.
            // 일부만 살리면 반쪽짜리 효과가 되어 원본보다 나쁘다.
            bool missing = found.Exists(v => !_skillHave.Contains(v));

            foreach (string v in found)
            {
                string b = "bonus2 bSkillAtk,\"" + v + "\"," + m.Groups[2].Value + ";";
                // 주석은 앞에 붙인다. 뒤에 붙이면 줄이 ; 로 끝나지 않아서
                // "N당" 배수를 곱하는 ApplyMul 이 이 줄을 못 알아본다.
                if (missing) b = "// 서버에 없는 스킬: " + b;
                if (!outp.Contains(b)) outp.Add(b);
            }
            return outp;
        }

        /// <summary>
        /// 공백을 무시하고 스킬 이름을 찾는다.
        /// 설명문은 "서번트 웨폰 - 클리브" 라고 쓰는데
        /// 클라이언트 스킬표는 "서번트 웨폰-클리브" 다.
        /// </summary>
        private string? Lookup(string k)
        {
            string? v;
            if (_skillKor.TryGetValue(k, out v)) return v;
            if (_skillKor.TryGetValue(Squash(k), out v)) return v;
            return null;
        }

        private static string Squash(string s) => Regex.Replace(s, @"\s+", "");

        /// <summary>
        /// "프라임드 (솔리드/스위프트/플레임/딥 블라인드) 트랩" 처럼
        /// 괄호 안에 / 로 묶어 여러 스킬을 한 줄에 적은 것을 펼친다.
        ///   → 프라임드 솔리드 트랩 / 프라임드 스위프트 트랩 / ...
        /// </summary>
        private static List<string> Expand(string names)
        {
            var outp = new List<string>();
            var m = Regex.Match(names, @"\(([^()]*/[^()]*)\)");
            if (!m.Success) { outp.Add(names); return outp; }

            foreach (string alt in m.Groups[1].Value.Split('/'))
            {
                string one = names.Substring(0, m.Index) + alt.Trim()
                             + names.Substring(m.Index + m.Length);
                outp.Add(Regex.Replace(one, @"\s{2,}", " ").Trim());
            }
            return outp;
        }

        private List<string> Plain(string line, string itemType, string mul, bool anyType)
        {
            var outp = new List<string>();
            foreach (string b in SkillDamage(line))
            {
                string s = mul.Length > 0 ? ApplyMul(b, mul) : b;
                if (!outp.Contains(s)) outp.Add(s);
            }
            foreach (var rule in _plain)
            {
                if (!anyType && rule.OnlyType.Length > 0 &&
                    !string.Equals(rule.OnlyType, itemType, StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (Match m in rule.Pattern.Matches(line))
                {
                    string s = Expand(rule.Replace, m);
                    if (s.Length == 0) continue;
                    if (mul.Length > 0) s = ApplyMul(s, mul);
                    if (!outp.Contains(s)) outp.Add(s);
                }
            }
            return outp;
        }

        /// <summary>"bonus bBaseAtk,12;" + "(.@r/3)" → "bonus bBaseAtk,12*(.@r/3);"</summary>
        private static string ApplyMul(string bonus, string mul)
        {
            // "N당" 의 N 이 1 이면 나눌 필요가 없다 -> (BaseLevel/1) 대신 BaseLevel
            var one = Regex.Match(mul, @"^\((\w+(?:\(\))?|\.@\w+)/1\)$");
            if (one.Success) mul = one.Groups[1].Value;

            return Regex.Replace(bonus, @",(-?\d+);$", g =>
            {
                string n = g.Groups[1].Value;
                // 계수가 1 이면 곱셈도 생략
                return n == "1" ? "," + mul + ";" : "," + n + "*" + mul + ";";
            });
        }

        /// <summary>
        /// 설명문 줄들을 Script 조각으로. 조건이 붙은 줄은 if 블록이 된다.
        /// </summary>
        public List<string> Convert(IEnumerable<string> lines, string itemType, out int seconds)
        {
            seconds = 0;
            var outp = new List<string>();
            if (Count == 0) return outp;

            bool needR = false, needG = false;
            var blocks = new List<string>();

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;

                var dm = Duration.Match(line);
                if (dm.Success && seconds == 0)
                {
                    int n = int.Parse(dm.Groups[1].Value);
                    seconds = dm.Groups[2].Value == "분" ? n * 60 : n;
                }

                // 세트효과는 item_combos.yml 담당이라 여기서 만들지 않는다
                if (line.Contains("함께 장착") || line.Contains("함께 착용")) continue;

                // 배수 접두
                string mul = "";
                foreach (var rule in _per)
                {
                    var m = rule.Pattern.Match(line);
                    if (!m.Success) continue;
                    mul = Expand(rule.Replace, m);
                    line = line.Substring(m.Length).Trim();
                    break;
                }

                // 조건 접두
                string cond = "";
                foreach (var rule in _cond)
                {
                    var m = rule.Pattern.Match(line);
                    if (!m.Success) continue;
                    cond = Expand(rule.Replace, m);
                    line = line.Substring(m.Length).Trim();
                    break;
                }

                var got = Plain(line, itemType, mul, mul.Length > 0 || cond.Length > 0);
                if (got.Count == 0) continue;

                if (mul.Contains(".@r") || cond.Contains(".@r")) needR = true;
                if (cond.Contains(".@g")) needG = true;

                if (cond.Length == 0)
                {
                    blocks.AddRange(got);
                }
                else
                {
                    // 항상 중괄호를 쓴다. rAthena 도 그게 다수고(12,466 vs 3,751),
                    // 한 줄짜리로 두면 뒤에 줄이 붙었을 때 조건 밖으로 새어나간다.
                    blocks.Add("if (" + cond + ") {");
                    foreach (string g in got) blocks.Add("\t" + g);
                    blocks.Add("}");
                }
            }

            if (blocks.Count == 0) return outp;
            if (needR) outp.Add(".@r = getrefine();");
            if (needG) outp.Add(".@g = getenchantgrade();");
            outp.AddRange(blocks);
            return outp;
        }

        private static string Expand(string rep, Match m)
        {
            string s = Regex.Replace(rep, @"\$(\d)", g =>
            {
                int i = int.Parse(g.Groups[1].Value);
                return i < m.Groups.Count ? m.Groups[i].Value : "";
            });

            s = Regex.Replace(s, @"%MUL1000:([\d.]+)%", g =>
            {
                double d;
                return double.TryParse(g.Groups[1].Value,
                                       System.Globalization.NumberStyles.Any,
                                       System.Globalization.CultureInfo.InvariantCulture, out d)
                     ? ((int)Math.Round(d * 1000)).ToString() : g.Value;
            });

            s = Regex.Replace(s, @"%NEG:(-?[\d.]+)%", g =>
            {
                double d;
                return double.TryParse(g.Groups[1].Value,
                                       System.Globalization.NumberStyles.Any,
                                       System.Globalization.CultureInfo.InvariantCulture, out d)
                     ? (-d).ToString(System.Globalization.CultureInfo.InvariantCulture) : g.Value;
            });

            if (Regex.IsMatch(s, @",\s*-?\d+\.\d+")) return "";
            return s;
        }

        /// <summary>
        /// Script 본문으로. 소모품이고 지속시간이 있으면 bonus_script 로 감싼다.
        /// 조건문이 들어간 것은 감쌀 수 없으므로 그대로 둔다.
        /// </summary>
        public static string Build(List<string> parts, int seconds, string itemType)
        {
            if (parts.Count == 0) return "";

            bool consumable = string.Equals(itemType, "Usable", StringComparison.OrdinalIgnoreCase)
                           || string.Equals(itemType, "DelayConsume", StringComparison.OrdinalIgnoreCase);

            var heal = parts.Where(b => b.StartsWith("itemheal") || b.StartsWith("percentheal")).ToList();
            var rest = parts.Where(b => !heal.Contains(b)).ToList();

            var sb = new StringBuilder();
            foreach (string h in heal) sb.Append(h).Append((char)10);
            if (rest.Count == 0) return sb.ToString();

            bool hasBlock = rest.Any(x => x.StartsWith("if (") || x.StartsWith(".@"));

            if (consumable && !hasBlock)
            {
                if (seconds <= 0) return sb.ToString();
                sb.Append("bonus_script \"{ ")
                  .Append(string.Join(" ", rest))
                  .Append(" }\",").Append(seconds).Append(';').Append((char)10);
            }
            else
            {
                foreach (string b in rest) sb.Append(b).Append((char)10);
            }
            return sb.ToString();
        }
    }
}
