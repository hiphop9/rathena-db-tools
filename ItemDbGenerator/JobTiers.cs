using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// <c>Jobs:</c> 와 <c>Classes:</c> 가 서로 맞는지 따지기 위해, src/map 에서
    /// 직업 계보와 단계를 읽어온다.
    ///
    /// 서버는 이 둘을 따로 본다.
    ///   Jobs    → item.class_base  : 어느 계보인가 (itemdb.cpp:3340 itemdb_jobid2mapid)
    ///   Classes → item.class_upper : 어느 단계인가 (pc.cpp:1966 pc_isItemClass)
    /// 둘 다 통과해야 입는다. 그래서 교집합이 비면 <b>아무도 못 입는데 서버는
    /// 오류를 내지 않는다.</b> 알리테아 장비 6개와 510200 이 실제로 그랬다.
    ///
    /// 계보는 MAPID 의 아래 8비트(MAPID_FIRSTMASK)로 갈리고, 2-1/2-2 여부는
    /// JOBL_2_1 / JOBL_2_2 로 갈린다. 같은 계보·같은 칸에 속한 직업이면 단계가
    /// 달라도 Jobs 검사는 통과하므로, 그 무리 전체를 놓고 Classes 를 따져야 한다.
    /// </summary>
    public static class JobTiers
    {
        private const ulong JOBL_2_1 = 0x100, JOBL_2_2 = 0x200;
        private const ulong JOBL_THIRD = 0x1000, JOBL_FOURTH = 0x10000;
        private const ulong JOBL_UPPER = 0x100000, JOBL_BABY = 0x200000;
        private const ulong FIRSTMASK = 0xff;

        /// <summary>MAPID 이름 → 값.</summary>
        private static readonly Dictionary<string, ulong> Mapid =
            new Dictionary<string, ulong>(StringComparer.Ordinal);

        /// <summary>Jobs 에 쓰는 이름 → MAPID 값.</summary>
        private static readonly Dictionary<string, ulong> JobValue =
            new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);

        public static bool Ready => JobValue.Count > 0;

        public static void Load(string rathenaRoot)
        {
            Mapid.Clear(); JobValue.Clear();
            string mh = Path.Combine(rathenaRoot, "src", "map", "map.hpp");
            string sc = Path.Combine(rathenaRoot, "src", "map", "script_constants.hpp");
            if (!File.Exists(mh) || !File.Exists(sc)) return;

            // ── map.hpp 의 enum 을 위에서부터 훑는다 ──
            // "MAPID_X = JOBL_A|MAPID_Y," 는 계산하고, "MAPID_Z," 는 바로 앞 값 +1 이다.
            // rAthena 가 그렇게 이어 쓴다 (MAPID_WARLOCK 은 RUNE_KNIGHT+1 인 식).
            ulong prev = 0; bool have = false;
            foreach (string raw in File.ReadAllLines(mh))
            {
                var m = Regex.Match(raw, @"^\s*MAPID_([A-Z_0-9]+)\s*(?:=\s*([^,]+?))?\s*,");
                if (!m.Success) continue;
                string name = m.Groups[1].Value;
                if (name == "ALL") continue;

                ulong val;
                if (m.Groups[2].Success)
                {
                    if (!Eval(m.Groups[2].Value, out val)) continue;
                }
                else
                {
                    if (!have) continue;
                    val = prev + 1;
                }
                Mapid[name] = val; prev = val; have = true;
            }

            // ── EAJ_ 이름 → MAPID ──
            foreach (Match m in Regex.Matches(File.ReadAllText(sc),
                         @"export_constant2?\(""EAJ_([A-Z_0-9]+)"",\s*MAPID_([A-Z_0-9]+)\)"))
                if (Mapid.TryGetValue(m.Groups[2].Value, out ulong v))
                    JobValue[m.Groups[1].Value.Replace("_", "")] = v;
        }

        /// <summary>"JOBL_THIRD|MAPID_KARNOS" 같은 식을 푼다.</summary>
        private static bool Eval(string expr, out ulong val)
        {
            val = 0;
            foreach (string part in expr.Split('|'))
            {
                string p = part.Trim();
                switch (p)
                {
                    case "JOBL_2_1": val |= JOBL_2_1; break;
                    case "JOBL_2_2": val |= JOBL_2_2; break;
                    case "JOBL_THIRD": val |= JOBL_THIRD; break;
                    case "JOBL_FOURTH": val |= JOBL_FOURTH; break;
                    case "JOBL_UPPER": val |= JOBL_UPPER; break;
                    case "JOBL_BABY": val |= JOBL_BABY; break;
                    default:
                        if (p.StartsWith("MAPID_") && Mapid.TryGetValue(p.Substring(6), out ulong b)) val |= b;
                        // "MAPID_NOVICE = 0x0" 처럼 16진수로 적힌 게 있다
                        else if (p.StartsWith("0x") || p.StartsWith("0X"))
                        {
                            if (!ulong.TryParse(p.Substring(2),
                                    System.Globalization.NumberStyles.HexNumber,
                                    System.Globalization.CultureInfo.InvariantCulture, out ulong h))
                                return false;
                            val |= h;
                        }
                        else if (ulong.TryParse(p, out ulong n)) val |= n;
                        else return false;
                        break;
                }
            }
            return true;
        }

        /// <summary>
        /// 그 Jobs·Classes 조합으로 입을 수 있는 직업이 하나라도 있나.
        /// Classes 가 비어 있으면 단계 제한이 없으므로 늘 참이다.
        /// </summary>
        public static bool CanAnyoneEquip(IEnumerable<string> jobs, ICollection<string> classes)
        {
            if (classes.Count == 0) return true;
            if (!Ready) return true;                      // 못 읽었으면 판단하지 않는다

            foreach (string j in jobs)
            {
                if (string.Equals(j, "All", StringComparison.OrdinalIgnoreCase)) return true;
                if (!JobValue.ContainsKey(j.Replace("_", ""))) return true; // 모르는 이름은 넘어간다

                foreach (ulong w in Members(j))
                    if (Fits(w, classes)) return true;
            }
            return false;
        }

        /// <summary>
        /// <c>Jobs: j</c> 하나로 착용 검사를 통과하는 직업들.
        ///
        /// itemdb_jobid2mapid(itemdb.cpp:3340) 가 아래 8비트만 보고 bclass 를
        /// 채우고, 2-1/2-2 여부로 칸을 나눈다. 그래서 계보와 칸이 같으면 단계가
        /// 달라도 통과한다.
        /// </summary>
        private static List<ulong> Members(string j)
        {
            var outp = new List<ulong>();
            if (!JobValue.TryGetValue(j.Replace("_", ""), out ulong jv)) return outp;

            ulong basePart = jv & FIRSTMASK;
            ulong slot = jv & (JOBL_2_1 | JOBL_2_2);
            foreach (ulong w in Mapid.Values)
            {
                if ((w & FIRSTMASK) != basePart) continue;
                if ((w & (JOBL_2_1 | JOBL_2_2)) != slot) continue;
                outp.Add(w);
            }
            return outp;
        }

        /// <summary>
        /// 그 <c>Jobs:</c> 로 뜻이 통하는 <c>Classes:</c> 이름만 남긴다.
        ///
        /// 루아는 kRO 기준이라 "4차" 라고 적혀 있어도, 이 서버 map.hpp 가 그
        /// 직업을 아직 3차나 2-1 로 두고 있으면 <c>Fourth</c> 는 아무도 못 입는
        /// 값이 된다. 나이트 워치(JOBL_THIRD)와 혼령사(JOBL_2_1)가 그렇다.
        /// 그런 값은 적지 않는다. 지어내지 않고, 못 쓰는 값을 안 쓸 뿐이다.
        ///
        /// 판단할 근거가 없으면(못 읽었거나 모르는 직업이거나) 그대로 둔다.
        /// </summary>
        public static List<string> KeepUsable(IEnumerable<string> jobs, IEnumerable<string> classes)
        {
            var all = classes.ToList();
            if (!Ready) return all;

            var members = new List<ulong>();
            foreach (string j in jobs)
            {
                if (string.Equals(j, "All", StringComparison.OrdinalIgnoreCase)) return all;
                if (!JobValue.ContainsKey(j.Replace("_", ""))) return all;
                members.AddRange(Members(j));
            }
            if (members.Count == 0) return all;

            var keep = new List<string>();
            foreach (string c in all)
            {
                var one = new[] { c };
                if (members.Any(w => Fits(w, one))) keep.Add(c);
            }
            return keep;
        }

        /// <summary>
        /// 그 <c>Jobs:</c> 로 실제로 쓸 수 있는 <c>Classes:</c> 이름들.
        /// 경고에 "그럼 뭘 적어야 하나" 를 같이 보여주려고 쓴다.
        /// </summary>
        public static List<string> TiersFor(IEnumerable<string> jobs)
        {
            var outp = new List<string>();
            if (!Ready) return outp;

            foreach (string j in jobs)
            {
                foreach (ulong w in Members(j))
                {
                    string t = TierName(w);
                    if (t != null && !outp.Contains(t)) outp.Add(t);
                }
            }
            return outp;
        }

        /// <summary>MAPID 이름으로 그 직업의 단계를 묻는다. 모르면 null.</summary>
        public static string? TierOf(string mapidName)
            => Mapid.TryGetValue(mapidName, out ulong v) ? TierName(v) : null;

        /// <summary>그 직업이 속한 무리에 4차가 있나. 계보마다 다르다.</summary>
        public static bool GroupHasFourth(string mapidName)
        {
            if (!Mapid.TryGetValue(mapidName, out ulong v)) return false;
            ulong basePart = v & FIRSTMASK, slot = v & (JOBL_2_1 | JOBL_2_2);
            foreach (ulong w in Mapid.Values)
                if ((w & FIRSTMASK) == basePart && (w & (JOBL_2_1 | JOBL_2_2)) == slot
                    && (w & JOBL_FOURTH) != 0) return true;
            return false;
        }

        /// <summary>그 MAPID 하나가 속하는 단계 이름. Fits 와 같은 순서로 따진다.</summary>
        private static string TierName(ulong cls)
        {
            bool up = (cls & JOBL_UPPER) != 0, baby = (cls & JOBL_BABY) != 0;
            bool third = (cls & JOBL_THIRD) != 0, fourth = (cls & JOBL_FOURTH) != 0;

            if (fourth) return "Fourth";
            if (third && up) return "Third_Upper";
            if (third && baby) return "Third_Baby";
            if (third) return "Third";
            if (up) return "Upper";
            if (baby) return "Baby";
            return "Normal";
        }

        /// <summary>pc.cpp:1966 pc_isItemClass 의 RENEWAL 분기 그대로.</summary>
        private static bool Fits(ulong cls, ICollection<string> c)
        {
            bool up = (cls & JOBL_UPPER) != 0, baby = (cls & JOBL_BABY) != 0;
            bool third = (cls & JOBL_THIRD) != 0, fourth = (cls & JOBL_FOURTH) != 0;

            if (Has(c, "Normal") && !up && !baby && !third && !fourth) return true;
            if (Has(c, "Upper") && up && !third) return true;
            if (Has(c, "Baby") && baby && !third) return true;
            if (Has(c, "Third", "All_Third") && third && !up && !baby && !fourth) return true;
            if (Has(c, "Third_Upper", "All_Third") && third && up && !fourth) return true;
            if (Has(c, "Third_Baby", "All_Third") && third && baby && !fourth) return true;
            if (Has(c, "Fourth") && fourth) return true;
            return false;
        }

        private static bool Has(ICollection<string> c, params string[] names)
        {
            foreach (string n in names)
                foreach (string x in c)
                    if (string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
