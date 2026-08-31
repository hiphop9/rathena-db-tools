using System.Text;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 장비 전용 필드 생성.
    ///
    /// 모든 규칙은 추측이 아니라 서버에 이미 있는 장비 8,079건과 대조해서 뽑았다.
    /// 괄호 안은 그 규칙이 맞았던 비율.
    /// </summary>
    public static class EquipFields
    {
        // ── Jobs ────────────────────────────────────────────────────────
        // "장착 : OO 계열" → rAthena Jobs. 3·4차 직업은 1차 이름으로 적는다.
        private static readonly (string ko, string[] jobs)[] JobMap =
        {
            ("검사계열",        new[]{"Swordman","Knight","Crusader"}),
            ("룬나이트",        new[]{"Knight"}),
            ("로얄가드",        new[]{"Crusader"}),
            ("워록",            new[]{"Wizard"}),
            ("소서러",          new[]{"Sage"}),
            ("레인저",          new[]{"Hunter"}),
            ("미케닉",          new[]{"Blacksmith"}),
            ("제네릭",          new[]{"Alchemist"}),
            ("길로틴크로스",     new[]{"Assassin"}),
            ("쉐도우체이서",     new[]{"Rogue"}),
            ("아크비숍",        new[]{"Priest"}),
            ("수라",            new[]{"Monk"}),
            ("원더러",          new[]{"Dancer"}),
            ("민스트럴",        new[]{"Bard"}),
            ("건슬링거",        new[]{"Gunslinger","Rebellion"}),
            ("나이트워치",      new[]{"Rebellion"}),
            ("나이트 워치",     new[]{"Rebellion"}),
            ("리벨리온",        new[]{"Rebellion"}),
            ("닌자",            new[]{"Ninja","KagerouOboro"}),
            ("카게로우",        new[]{"KagerouOboro"}),
            ("오보로",          new[]{"KagerouOboro"}),
            ("도람",            new[]{"Summoner","Spirit_Handler"}),
            ("소환사",          new[]{"Summoner","Spirit_Handler"}),
            ("태권",            new[]{"Taekwon"}),
            ("소울링커",        new[]{"SoulLinker"}),
            ("스타글라디에이터", new[]{"StarGladiator"}),
        };

        /// <summary>제련 가능한 부위 (실측 93~95%). 나머지는 생략한다 (96~100%).</summary>
        private static readonly HashSet<string> Refinable = new HashSet<string>
        { "Head_Top", "Armor", "Shoes", "Garment", "Left_Hand" };

        /// <summary>무기 종류 → 사거리 (실측 93~100%).</summary>
        private static readonly Dictionary<string, int> WeaponRange = new Dictionary<string, int>
        {
            { "W_BOW", 5 }, { "W_1HSPEAR", 3 }, { "W_2HSPEAR", 3 }, { "W_WHIP", 2 },
            { "W_REVOLVER", 9 }, { "W_RIFLE", 9 }, { "W_GATLING", 9 },
            { "W_SHOTGUN", 9 }, { "W_GRENADE", 9 },
        };

        /// <summary>"장착 : ..." 을 Jobs 블록으로. 전 직업이면 빈 문자열(생략).</summary>
        public static string Jobs(string desc)
        {
            var m = Regex.Match(desc, @"장착\s*:\s*([^|]*)");
            if (!m.Success) return "";
            string v = m.Groups[1].Value.Replace(" ", "");

            // 전 직업이면 아무것도 안 쓴다 (rAthena 기본값)
            if (v.Contains("전직업") && !v.Contains("제외")) return "";

            // "노비스계열을 제외한 전직업"
            if (v.Contains("제외") && v.Contains("노비스"))
                return "    Jobs:\n      All: true\n      Novice: false\n      SuperNovice: false\n";

            foreach (var (ko, jobs) in JobMap)
            {
                if (!v.Contains(ko.Replace(" ", ""))) continue;
                var sb = new StringBuilder("    Jobs:\n");
                foreach (string j in jobs) sb.Append("      ").Append(j).Append(": true\n");
                return sb.ToString();
            }
            return "";
        }

        /// <summary>부위 기준 Refineable. 제련 불가 부위면 빈 문자열.</summary>
        public static string Refineable(IEnumerable<string> locations)
        {
            foreach (string l in locations)
                if (Refinable.Contains(l)) return "    Refineable: true\n";
            return "";
        }

        /// <summary>무기 사거리. 근접(1)이면 rAthena 기본값이라 생략.</summary>
        public static string Range(string weaponSubType)
        {
            int r;
            return WeaponRange.TryGetValue(weaponSubType, out r)
                ? "    Range: " + r + "\n" : "";
        }

        /// <summary>지팡이류는 설명문에 마법공격이 따로 적힌다.</summary>
        public static string MagicAttack(string desc)
        {
            var m = Regex.Match(desc, @"마법\s*공격\s*:\s*(\d+)");
            return m.Success ? "    MagicAttack: " + m.Groups[1].Value + "\n" : "";
        }
    }
}
