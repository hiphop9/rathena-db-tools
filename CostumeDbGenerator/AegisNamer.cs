using System.Text;
using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    public enum StoneSlot { None, Top, Middle, Bottom, Robe, Dual }

    /// <summary>
    /// 신규 아이템의 AegisName 을 만든다.
    ///
    /// kRO 공식 AegisName 은 클라이언트 lua 에 없으므로 100% 자동 유추는 불가능하다.
    /// 그래서 (1) 한글→영문 사전으로 기존 rAthena 작명 규칙을 최대한 따라가고,
    ///        (2) aegisname_override.txt 로 사람이 직접 덮어쓸 수 있게 하고,
    ///        (3) 그래도 모르면 Stone_&lt;ID&gt; 로 떨어뜨린 뒤 로그에 남긴다.
    /// </summary>
    public static class AegisNamer
    {
        public static readonly Dictionary<int, string> Overrides = new Dictionary<int, string>();

        /// <summary>"12345 = SomeAegisName" 형식. # 은 주석.</summary>
        public static int LoadOverrides(string path)
        {
            Overrides.Clear();
            if (!File.Exists(path)) return 0;
            foreach (string raw in File.ReadAllLines(path, LuaItemInfo.Cp949))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;
                var m = Regex.Match(line, @"^(\d+)\s*[=:\t]\s*(\S+)$");
                if (m.Success) Overrides[int.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
            }
            return Overrides.Count;
        }

        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // ── 3차 직업 ──────────────────────────────────────────────
            { "룬나이트", "Runeknight" }, { "로얄가드", "Royalguard" }, { "워록", "Warlock" },
            { "소서러", "Sorcerer" },     { "레인저", "Ranger" },       { "미케닉", "Mechanic" },
            { "길로틴크로스", "Guillcross" }, { "쉐도우체이서", "Shadowchaser" },
            { "아크비숍", "Archbishop" }, { "수라", "Sura" },           { "제네틱", "Genetic" },
            { "원더러", "Wanderer" },     { "민스트럴", "Minstrel" },   { "소울리퍼", "SoulReaper" },
            { "스타엠퍼러", "StarEmperor" }, { "카게로우", "Kagerou" }, { "오보로", "Oboro" },
            { "리벨리온", "Rebellion" },  { "도람", "Doram" },
            // ── 4차 직업 ──────────────────────────────────────────────
            { "드래곤나이트", "DragonKnight" }, { "임페리얼가드", "ImperialGuard" },
            { "아크메이지", "ArchMage" },   { "엘레멘탈마스터", "ElementalMaster" },
            { "윈드호크", "Windhawk" },     { "마이스터", "Meister" },
            { "섀도크로스", "ShadowCross" },{ "쉐도우크로스", "ShadowCross" },
            { "어비스체이서", "AbyssChaser" }, { "카디널", "Cardinal" },
            { "인퀴지터", "Inquisitor" },   { "바이오로", "Biolo" },
            { "트루바두르", "Troubadour" }, { "트루베르", "Trouvere" },
            { "나이트워치", "NightWatch" }, { "신키로", "Shinkiro" }, { "시라누이", "Shiranui" },
            { "스카이엠퍼러", "SkyEmperor" }, { "소울아센틱", "SoulAscetic" },
            { "하이퍼노비스", "HyperNovice" }, { "스피릿핸들러", "SpiritHandler" },
            // ── 최신 직업 / 계열 ──────────────────────────────────────
            { "드루이드", "Druid" }, { "카르노스", "Karnos" }, { "알리테아", "Aletheia" },
            // ── 2차 / 전승 ────────────────────────────────────────────
            { "챔피언", "Champion" }, { "프로페서", "Professor" }, { "스토커", "Stalker" },
            { "크라운집시", "WanderMins" }, { "클라운", "Clown" }, { "집시", "Gypsy" },
            { "하이프리스트", "Highpriest" }, { "팔라딘", "Paladin" },
            { "어쌔신크로스", "Assacross" }, { "로드나이트", "Lordknight" },
            { "화이트스미스", "Whitesmith" }, { "스나이퍼", "Sniper" },
            { "크리에이터", "Creator" }, { "건슬링거", "Gunslinger" },
            { "닌자", "Ninja" }, { "소울링커", "SoulLinker" },
            { "스타글라디에이터", "StarGladiator" }, { "태권소년", "Taekwon" },
            // ── 능력치 / 일반 ─────────────────────────────────────────
            { "힘의", "STR" }, { "지능", "INT" }, { "민첩", "AGI" }, { "재주", "DEX" },
            { "건강", "VIT" }, { "운의", "LUK" }, { "공격", "ATK" }, { "마공", "MATK" },
            { "명중", "HIT" }, { "회피", "FLEE" }, { "치명", "Cri" }, { "체력", "MaxHP" },
            { "마력", "MaxSP" }, { "회복", "Heal" }, { "대형", "Big" }, { "중형", "Medium" },
            { "소형", "Small" }, { "흡수", "drain" }, { "시전", "Cast" }, { "영창", "Casting" },
            // ── 테마 ──────────────────────────────────────────────────
            // ── 발자국 이펙트 (기존 DB 작명: Divine_Light_Foot / Nyar_Foot_BU_Robe) ──
            { "발자국", "Foot" }, { "푸른별", "BlueStar" }, { "벚꽃", "CherryBlossom" },
            { "새싹", "Sprout" }, { "꽃밭", "FlowerGarden" }, { "보라별", "PurpleStar" },
            { "노란별", "YellowStar" }, { "빨간별", "RedStar" }, { "나비", "Butterfly" },
            { "강아지", "Dog" }, { "만두", "Dumpling" }, { "팬더", "Panda" },
            { "신성한", "Divine" }, { "냐르", "Nyar" }, { "투슬리스", "Toothless" },
            { "불새", "Phoenix" }, { "여우", "Fox" }, { "버섯", "Mushroom" },
            { "파란", "Blue" }, { "보라", "Purple" }, { "노란", "Yellow" },
            { "빨간", "Red" }, { "칼라", "Color" }, { "별", "Star" },
        };

        public static StoneSlot SlotFromKorean(string k)
        {
            switch (k)
            {
                case "상단": return StoneSlot.Top;
                case "중단": return StoneSlot.Middle;
                case "하단": return StoneSlot.Bottom;
                case "걸칠것":
                case "걸치는것": return StoneSlot.Robe;
                case "듀얼": return StoneSlot.Dual;
                default: return StoneSlot.None;
            }
        }

        public static string SlotSuffix(StoneSlot s)
        {
            switch (s)
            {
                case StoneSlot.Top: return "Top";
                case StoneSlot.Middle: return "Middle";
                case StoneSlot.Bottom: return "Bottom";
                case StoneSlot.Robe: return "Robe";
                case StoneSlot.Dual: return "Robe_D";
                default: return "Unknown";
            }
        }

        /// <summary>
        /// 표시명에서 슬롯 표기를 떼고 이름 부분만 남긴다.
        ///   "미케닉 스톤II(상단)"    → stem="미케닉",   second=true
        ///   "벚꽃 발자국(걸칠것)"    → stem="벚꽃 발자국", second=false
        /// </summary>
        /// <returns>"스톤" 계열이면 true, 발자국 같은 이펙트류면 false.</returns>
        private static bool Stem(string display, out string stem, out bool second)
        {
            var m = Regex.Match(display, @"^(.*?)\s*스톤\s*(II|Ⅱ|2)?\s*\(");
            if (m.Success) { stem = m.Groups[1].Value; second = m.Groups[2].Success; return true; }

            // 스톤이 아닌 이펙트류(발자국 등): 뒤쪽 "(걸칠것)" 만 떼어낸다
            second = false;
            var p = Regex.Match(display, @"^(.*?)\s*\([^)]*\)\s*$");
            stem = (p.Success ? p.Groups[1].Value : display).Trim();
            return false;
        }

        /// <summary>표시명에서 슬롯 표기 "(...)"를 떼어낸다. 스톤↔카드 짝 찾기에 쓴다.</summary>
        public static string StripSlot(string display) =>
            Regex.Replace(display, @"\s*\((상단|중단|하단|걸칠것|걸치는것|듀얼)\)\s*$", "").Trim();

        /// <summary>스톤 표시명에서 슬롯 앞부분(직업/능력치 이름)만 영문으로 옮긴다.</summary>
        private static string? Romanize(string koreanStem, out bool exact)
        {
            exact = true;
            string stem = koreanStem.Replace(" ", "").Replace("의", "");
            var sb = new StringBuilder();
            int i = 0;
            while (i < stem.Length)
            {
                bool hit = false;
                // 긴 단어 우선 매칭
                for (int len = Math.Min(8, stem.Length - i); len >= 1; len--)
                {
                    string piece = stem.Substring(i, len);
                    if (Words.TryGetValue(piece, out var eng))
                    {
                        sb.Append(eng);
                        i += len;
                        hit = true;
                        break;
                    }
                }
                if (hit) continue;

                if (stem[i] < 128) { sb.Append(stem[i]); i++; continue; }  // 이미 영문/숫자
                exact = false;
                return null;
            }
            string r = sb.ToString();
            return r.Length == 0 ? null : r;
        }

        /// <summary>
        /// 의상 스톤 아이템의 AegisName.
        /// 예) "미케닉 스톤II(상단)" → MechanicStone_Top2
        /// </summary>
        public static string ForStone(LuaItem item, StoneSlot slot, HashSet<string> taken, out bool guessed)
        {
            guessed = false;
            if (Overrides.TryGetValue(item.Id, out var ov)) return ov;

            string stem; bool second;
            bool isStone = Stem(item.DisplayName, out stem, out second);

            bool exact;
            string? eng = Romanize(stem, out exact);
            string bas;
            if (eng == null)
            {
                guessed = true;
                bas = Unknown(item.Id);
            }
            else if (isStone)
            {
                bas = eng + "Stone_" + SlotSuffix(slot) + (second ? "2" : "");
            }
            else
            {
                // 발자국 등 이펙트류: "..._Robe" 만 붙이는 기존 관례를 따른다
                bas = eng + "_" + SlotSuffix(slot);
            }
            return Unique(bas, taken);
        }

        /// <summary>인챈트 결과 카드(Type: Card / SubType: Enchant)의 AegisName.</summary>
        public static string ForEnchant(LuaItem item, StoneSlot slot, HashSet<string> taken, out bool guessed)
        {
            guessed = false;
            if (Overrides.TryGetValue(item.Id, out var ov)) return ov;

            string stem; bool second;
            bool isStone = Stem(item.DisplayName, out stem, out second);

            bool exact;
            string? eng = Romanize(stem, out exact);
            string bas;
            if (eng == null)
            {
                guessed = true;
                bas = Unknown(item.Id);
            }
            else if (isStone)
            {
                bas = eng + "_" + SlotSuffix(slot) + (second ? "2" : "");
            }
            else
            {
                // 발자국 카드는 슬롯 표기 없이 이름만 쓴다 (Divine_Light_Foot)
                bas = eng;
            }
            return Unique(bas, taken);
        }

        /// <summary>의상 인챈트 스톤 상자 N → Enchant_Stone_BoxN</summary>
        public static string ForBox(LuaItem item, HashSet<string> taken, out bool guessed)
        {
            guessed = false;
            if (Overrides.TryGetValue(item.Id, out var ov)) return ov;

            var m = Regex.Match(item.DisplayName, @"상자\s*(\d*)\s*$");
            if (m.Success)
                return Unique("Enchant_Stone_Box" + m.Groups[1].Value, taken);

            guessed = true;
            return Unique("Enchant_Stone_Box_" + item.Id, taken);
        }

        /// <summary>
        /// 영문 이름을 못 만든 아이템의 AegisName.
        /// 이 서버 DB 가 이미 쓰고 있는 관례를 따른다 (aegis_313065, aegis_1002623 …).
        /// </summary>
        public static string Unknown(int id) => "aegis_" + id;

        private static string Unique(string bas, HashSet<string> taken)
        {
            if (taken.Add(bas)) return bas;
            for (int n = 2; ; n++)
            {
                string cand = bas + "_" + n;
                if (taken.Add(cand)) return cand;
            }
        }
    }
}
