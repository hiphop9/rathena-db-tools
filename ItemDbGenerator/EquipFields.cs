using System.Linq;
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
        // ── Jobs ──────────────────────────────────────
        // "장착 : OO 계열" → rAthena Jobs.
        //
        // 이름은 서버가 EAJ_<이름> 상수로 푸는 것만 쓸 수 있다 (itemdb.cpp:367).
        // 없는 이름을 적으면 "Invalid item job" 을 내고 <b>전 직업으로
        // 풀어버린다</b> — 안 적느뻐보다 나쁘다. 서버의 export 목록과 대조해 넣었다.
        //
        // 3·4차 직업은 1차·2차 이름으로 적는다. 직업 단계는 Classes 가 따로 가른다.
        /// <summary>
        /// 1차 계열. "계열" 이 붙었는지로 뜻이 갈린다.
        ///
        ///   "도둑계열"          → 도둑 계열 전체 (Thief/Assassin/Rogue)
        ///   "궁수계열/도둑/로그" → 도둑은 도둑 하나, 로그는 로그 하나
        ///
        /// 실측으로 계열 없이 쓴 것이 170건 있다. 전부 계열로 넓히면 1701 Bow 처럼
        /// 어쌔신이 잘못 붙는다. 그래서 붙은 것만 넓힌다.
        /// </summary>
        /// <summary>
        /// 계열마다 "그 계열의 개별 직업 이름". 이게 문구에 같이 적혀 있으면
        /// 계열 이름은 넓히지 않는다.
        ///
        /// 1701 Bow 가 "궁수계열/도둑/로그" 다. 로그가 따로 적혔으니 도둑은
        /// 도둑 하나를 가리킨다. 넓히면 어쌔신이 잘못 붙는다.
        /// </summary>
        private static readonly (string ko, string[] names)[] LineMembers =
        {
            ("\uac80\uc0ac",   new[]{"\ub8ec\ub098\uc774\ud2b8","\ub85c\uc584\uac00\ub4dc","\ub098\uc774\ud2b8","\ud06c\ub8e8\uc138\uc774\ub354"}),
            ("\ub9c8\ubc95\uc0ac", new[]{"\uc6cc\ub85d","\uc18c\uc11c\ub7ec","\uc704\uc800\ub4dc","\uc138\uc774\uc9c0"}),
            ("\uad81\uc218",   new[]{"\ub808\uc778\uc800","\uc6d0\ub354\ub7ec","\ubbfc\uc2a4\ud2b8\ub7f4","\ud5cc\ud130","\ubc14\ub4dc","\ub304\uc11c","\uc2a4\ub098\uc774\ud37c"}),
            ("\uc0c1\uc778",   new[]{"\ubbf8\ucf00\ub2c9","\uc81c\ub124\ub9ad","\ube14\ub799\uc2a4\ubbf8\uc2a4"}),
            ("\ub3c4\ub451",   new[]{"\uae38\ub85c\ud2f4\ud06c\ub85c\uc2a4","\uc250\ub3c4\uc6b0\uccb4\uc774\uc11c","\uc5b4\uc314\uc2e0","\uc5b4\uc138\uc2e0","\ub85c\uadf8"}),
            ("복사",   new[]{"아크비숍","수라","프리스트"}),
        };

        private static readonly (string ko, string[] line, string[] one)[] BaseLines =
        {
            ("노비스",  new[]{"Novice","SuperNovice"},            new[]{"Novice","SuperNovice"}),
            ("초보자",  new[]{"Novice","SuperNovice"},            new[]{"Novice","SuperNovice"}),
            ("검사",        new[]{"Swordman","Knight","Crusader"},    new[]{"Swordman"}),
            ("마법사",  new[]{"Mage","Wizard","Sage"},            new[]{"Mage"}),
            ("궁수",        new[]{"Archer","Hunter","BardDancer"},    new[]{"Archer"}),
            ("상인",        new[]{"Merchant","Blacksmith","Alchemist"}, new[]{"Merchant"}),
            ("도둑",        new[]{"Thief","Assassin","Rogue"},        new[]{"Thief"}),
            ("복사",        new[]{"Acolyte","Priest","Monk"},         new[]{"Acolyte"}),
        };

        /// <summary>
        /// 루아의 직업 이름 → rAthena <c>Jobs:</c> 이름과 그 직업의 MAPID.
        ///
        /// 3·4차는 Jobs 에 2차 이름을 적고 단계는 Classes 로 가른다. 그 단계는
        /// 여기 적힌 MAPID 를 map.hpp 에서 찾아 계산한다(JobTiers). 손으로 적지
        /// 않는 이유는 저장소마다 다르기 때문이다 — 나이트 워치는 kRO 에선 4차지만
        /// 이 서버 map.hpp 는 JOBL_THIRD 로 둔다. 서버를 따라야 입을 수 있다.
        ///
        /// 규칙은 서버에 이미 있는 장비에서 확인했다.
        ///   드래곤나이트 → Knight + Fourth            (11/11)
        ///   룬나이트     → Knight + All_Third,Fourth  (12/12)
        ///   나이트 워치  → Rebellion + Third          (14/15)
        ///   혼령사       → Spirit_Handler, Classes 없음 (11/12)
        /// </summary>
        private static readonly (string ko, string[] jobs, string mapid)[] JobMap =
        {
            ("드루이드", new[]{"Druid","Karnos"}, "DRUID"),
            ("카르노스", new[]{"Karnos"}, "KARNOS"),
            ("알리테아", new[]{"Alitea"}, "ALITEA"),
            ("로그", new[]{"Rogue"}, "ROGUE"),
            ("헌터", new[]{"Hunter"}, "HUNTER"),
            ("위저드", new[]{"Wizard"}, "WIZARD"),
            ("프리스트", new[]{"Priest"}, "PRIEST"),
            ("블랙스미스", new[]{"Blacksmith"}, "BLACKSMITH"),
            ("어쌔신", new[]{"Assassin"}, "ASSASSIN"),
            ("어세신", new[]{"Assassin"}, "ASSASSIN"),
            ("룬나이트", new[]{"Knight"}, "RUNE_KNIGHT"),
            ("로얄가드", new[]{"Crusader"}, "ROYAL_GUARD"),
            ("워록", new[]{"Wizard"}, "WARLOCK"),
            ("소서러", new[]{"Sage"}, "SORCERER"),
            ("레인저", new[]{"Hunter"}, "RANGER"),
            ("미케닉", new[]{"Blacksmith"}, "MECHANIC"),
            ("제네릭", new[]{"Alchemist"}, "GENETIC"),
            ("길로틴크로스", new[]{"Assassin"}, "GUILLOTINE_CROSS"),
            ("쉐도우체이서", new[]{"Rogue"}, "SHADOW_CHASER"),
            ("새도우체이서", new[]{"Rogue"}, "SHADOW_CHASER"),
            ("아크비숍", new[]{"Priest"}, "ARCH_BISHOP"),
            ("수라", new[]{"Monk"}, "SURA"),
            ("원더러", new[]{"BardDancer"}, "MINSTRELWANDERER"),
            ("민스트럴", new[]{"BardDancer"}, "MINSTRELWANDERER"),
            ("성제", new[]{"StarGladiator"}, "STAR_EMPEROR"),
            ("소울리퍼", new[]{"SoulLinker"}, "SOUL_REAPER"),
            ("신키로", new[]{"KagerouOboro"}, "SHINKIROSHIRANUI"),
            ("시라누이", new[]{"KagerouOboro"}, "SHINKIROSHIRANUI"),
            ("드래곤나이트", new[]{"Knight"}, "DRAGON_KNIGHT"),
            ("임페리얼가드", new[]{"Crusader"}, "IMPERIAL_GUARD"),
            ("아크메이지", new[]{"Wizard"}, "ARCH_MAGE"),
            ("엘레멘탈마스터", new[]{"Sage"}, "ELEMENTAL_MASTER"),
            ("윈드호크", new[]{"Hunter"}, "WINDHAWK"),
            ("트루바두르", new[]{"BardDancer"}, "TROUBADOURTROUVERE"),
            ("트루베르", new[]{"BardDancer"}, "TROUBADOURTROUVERE"),
            ("마이스터", new[]{"Blacksmith"}, "MEISTER"),
            ("바이올로", new[]{"Alchemist"}, "BIOLO"),
            ("쉐도우크로스", new[]{"Assassin"}, "SHADOW_CROSS"),
            ("어비스체이서", new[]{"Rogue"}, "ABYSS_CHASER"),
            ("카디날", new[]{"Priest"}, "CARDINAL"),
            ("인퀴지터", new[]{"Monk"}, "INQUISITOR"),
            ("천제", new[]{"StarGladiator"}, "SKY_EMPEROR"),
            ("영도사", new[]{"SoulLinker"}, "SOUL_ASCETIC"),
            ("하이퍼노비스", new[]{"SuperNovice"}, "HYPER_NOVICE"),
            ("건슬링거", new[]{"Gunslinger","Rebellion"}, "GUNSLINGER"),
            ("나이트워치", new[]{"Rebellion"}, "NIGHT_WATCH"),
            ("리벨리온", new[]{"Rebellion"}, "REBELLION"),
            ("닌자", new[]{"Ninja","KagerouOboro"}, "NINJA"),
            ("카게로우", new[]{"KagerouOboro"}, "KAGEROUOBORO"),
            ("오보로", new[]{"KagerouOboro"}, "KAGEROUOBORO"),
            ("혼령사", new[]{"Spirit_Handler"}, "SPIRIT_HANDLER"),
            ("도람", new[]{"Summoner","Spirit_Handler"}, "SUMMONER"),
            ("소환사", new[]{"Summoner","Spirit_Handler"}, "SUMMONER"),
            ("태권", new[]{"Taekwon"}, "TAEKWON"),
            ("소울링커", new[]{"SoulLinker"}, "SOUL_LINKER"),
            ("권성", new[]{"StarGladiator"}, "STAR_GLADIATOR"),

            // ── 2차 이름 그대로 (Classes 없음) ──
            ("나이트", new[]{"Knight"}, "KNIGHT"),
            ("크루세이더", new[]{"Crusader"}, "CRUSADER"),
            ("몽크", new[]{"Monk"}, "MONK"),
            ("세이지", new[]{"Sage"}, "SAGE"),
            ("위자드", new[]{"Wizard"}, "WIZARD"),
            ("알케미스트", new[]{"Alchemist"}, "ALCHEMIST"),
            ("바드", new[]{"BardDancer"}, "BARDDANCER"),
            ("댄서", new[]{"BardDancer"}, "BARDDANCER"),
            ("건너", new[]{"Gunslinger","Rebellion"}, "GUNSLINGER"),

            // ── 전승 2차. MAPID 에 JOBL_UPPER 가 붙어 있어 Classes 가 나온다 ──
            ("로드나이트", new[]{"Knight"}, "LORD_KNIGHT"),
            ("팔라딘", new[]{"Crusader"}, "PALADIN"),
            ("하이위자드", new[]{"Wizard"}, "HIGH_WIZARD"),
            ("프로페서", new[]{"Sage"}, "PROFESSOR"),
            ("스나이퍼", new[]{"Hunter"}, "SNIPER"),
            ("크로운", new[]{"BardDancer"}, "CLOWNGYPSY"),
            ("집시", new[]{"BardDancer"}, "CLOWNGYPSY"),
            ("화이트스미스", new[]{"Blacksmith"}, "WHITESMITH"),
            ("크리에이터", new[]{"Alchemist"}, "CREATOR"),
            ("어쌔신크로스", new[]{"Assassin"}, "ASSASSIN_CROSS"),
            ("스토커", new[]{"Rogue"}, "STALKER"),
            ("하이프리스트", new[]{"Priest"}, "HIGH_PRIEST"),
            ("챔피온", new[]{"Monk"}, "CHAMPION"),
        };

        /// <summary>긴 이름부터 맞춰야 "로드나이트" 가 "나이트" 에 먼저 안 걸린다.</summary>
        private static readonly (string ko, string[] jobs, string mapid)[] ByLen =
            JobMap.OrderByDescending(x => x.ko.Length).ToArray();

        /// <summary>이름 뒤에 붙어도 여전히 그 직업을 가리키는 말.</summary>
        private static readonly string[] Suffix =
            { "계열", "전용", "장착", "이상", "직업", "및", "까지", "외", "만" };

        /// <summary>
        /// 그 이름이 직업으로 적힌 것인가.
        ///
        /// 그냥 Contains 로 보면 펫 장비 "나이트메어테러" 가 "나이트" 에 걸려
        /// 기사 전용이 되어 버린다. 이름 뒤가 한글이면 다른 낱말의 일부다.
        /// 다만 "나이트계열", "댄서전용" 처럼 붙는 말은 정해져 있으니 그건 뺀다.
        /// </summary>
        private static bool Named(string v, string ko)
        {
            for (int at = 0; (at = v.IndexOf(ko, at, StringComparison.Ordinal)) >= 0; )
            {
                int e = at + ko.Length;
                if (e >= v.Length) return true;
                char c = v[e];
                if (c < '가' || c > '힣') return true;
                foreach (string sfx in Suffix)
                    if (string.CompareOrdinal(v, e, sfx, 0, sfx.Length) == 0) return true;
                at = e;
            }
            return false;
        }

        /// <summary>
        /// 그 저장소 서버가 아는 직업 이름 (EAJ_ 로 export 된 것).
        ///
        /// 저장소마다 다르다. 드루이드 계열(Druid/Karnos/Alitea)은 Skylove 에는
        /// 있고 순정 rAthena 에는 없다. 그런데 itemdb.cpp:370 은 모르는 이름을
        /// 만나면 무시하는 게 아니라 <b>전 직업으로 열어버린다</b>.
        ///
        ///     "Invalid item job %s, defaulting to All."
        ///
        /// 그래서 모르는 이름은 '#' 로 막아서 적는다. 지우지 않는 이유는,
        /// 나중에 서버가 그 직업을 넣으면 '#' 만 떼면 되기 때문이다.
        /// 비어 있으면(= 못 읽었으면) 전부 아는 것으로 친다.
        /// </summary>
        public static HashSet<string> KnownJobs = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// <c>Jobs:</c> 에 그대로 적히는 3차 직업 이름.
        ///
        /// 서버가 3차를 가리키는 방법은 둘이다.
        ///   2차 이름 + Classes: Third   — 나이트 워치가 Rebellion+Third (63/66),
        ///                                신키로/시라누이가 KagerouOboro+Third (41/41)
        ///   3차 이름 그대로             — 알리테아만 이렇다
        ///
        /// 뒤쪽은 Classes 를 반드시 Third 로 맞춰야 한다. MAPID_ALITEA 가
        /// JOBL_THIRD 라서, Classes 가 Fourth 면 pc.cpp:1998 의 JOBL_FOURTH
        /// 검사에 걸려 <b>아무도 못 입는다</b>. 실제로 그런 장비가 6개 있었다.
        ///
        /// 목록은 map.hpp 의 3-1~3-2 블록과 EAJ_ 목록을 맞춰 뽑았다. 지금은
        /// Alitea 하나뿐이지만, 새 계보가 같은 방식으로 들어오면 여기에 더한다.
        /// </summary>
        public static readonly HashSet<string> ThirdJobNames =
            new HashSet<string>(StringComparer.Ordinal) { "Alitea" };

        /// <summary>src/map/script_constants.hpp 에서 EAJ_ 목록을 읽어 채운다.</summary>
        public static void LoadKnownJobs(string rathenaRoot)
        {
            KnownJobs.Clear();
            string p = Path.Combine(rathenaRoot, "src", "map", "script_constants.hpp");
            if (!File.Exists(p)) return;
            try
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(p),
                                                  @"export_constant2?\(""EAJ_(\w+)"""))
                    KnownJobs.Add(m.Groups[1].Value);
            }
            catch { KnownJobs.Clear(); }
        }

        /// <summary>서버가 아는 이름인가. 목록을 못 읽었으면 참으로 친다.</summary>
        public static bool KnownJob(string job) => Known(job);

        private static bool Known(string job)
        {
            if (KnownJobs.Count == 0) return true;
            // Jobs 이름과 EAJ_ 이름의 표기가 다르다. Spirit_Handler → EAJ_SPIRIT_HANDLER,
            // BardDancer → EAJ_BARDDANCER, SoulLinker → EAJ_SOULLINKER 식이다.
            string a = job.Replace("_", "").ToUpperInvariant();
            foreach (string k in KnownJobs)
                if (k.Replace("_", "").ToUpperInvariant() == a) return true;
            return false;
        }

        /// <summary>
        /// "장착 :" 의 차수 표시를 rAthena <c>Classes:</c> 로. 없으면 빈 문자열.
        ///
        /// Jobs 와 Classes 는 축이 다르다. Jobs 가 "어느 직업 계보냐",
        /// Classes 가 "그 계보의 어느 단계냐" 를 정하고 둘 다 맞아야 착용된다.
        ///
        /// 규칙은 서버에 이미 있는 아이템에서 뽑았다. 괄호는 그 규칙이 맞았던 비율.
        ///   "3차 …"   → All_Third, Fourth          (3차직업군전용 28/28, 3차 검사계열 11/12)
        ///   "전승 …"  → Upper, All_Third, Fourth   (전승 검사계열 9/9, 전승 2차 전용 12/12)
        ///   "상위 …"  → 없음                        (상위 건너계열… 12/12)
        ///              상위형은 그 자체가 직업 이름이라 Jobs 로 이미 좁혀진다.
        ///
        /// 3차 직업 이름이 그대로 적힌 것(예: "나이트 워치")도 Third 다. 서버가
        /// 그렇게 적어놨다 — 나이트 워치 장비 66개 중 63개가 Jobs=Rebellion +
        /// Classes=Third 다. 그건 여기서 다루지 않는다. 그 이름들은 JobMap 이
        /// 2차 이름으로 옮겨주지 않고 직업 이름 그대로 쓰기 때문이다.
        /// </summary>
        /// <summary>남자 전용 쪽 이름. 짝이 되는 여자 쪽이 같이 적히면 제한이 없다.</summary>
        private static readonly string[] MaleJobs =
            { "바드", "크로운", "민스트럴", "트루바두르" };

        private static readonly string[] FemaleJobs =
            { "댄서", "집시", "원더러", "트루베르" };

        /// <summary>
        /// <c>Gender:</c> 를 정한다. 없으면 빈 문자열.
        ///
        /// 서버 251건과 대조해 뽑았고 <b>어긋난 게 하나도 없다</b>.
        ///   악기(Musical) → Male,  채찍(Whip) → Female   (무기는 부위가 정한다)
        ///   그 밖에는 장착 문구가 한쪽 성별만 가리킬 때만 붙인다.
        ///     "민스트럴"        → Male     (2988 옛 음유시인의 날개 반지)
        ///     "원더러 전용"     → Female   (2465 댄스 구두)
        ///     "민스트럴, 원더러" → 없음     (둘 다라서 제한이 없다)
        ///
        /// 안 적으면 rAthena 가 "always male-only / female-only" 로 경고한다
        /// (itemdb.cpp:1259).
        /// </summary>
        public static string Gender(string desc, string subType)
        {
            if (subType == "Musical") return "Male";
            if (subType == "Whip") return "Female";

            string v = EquipText(desc);
            if (v.Length == 0) return "";
            bool m = MaleJobs.Any(x => Named(v, x));
            bool f = FemaleJobs.Any(x => Named(v, x));
            if (m && !f) return "Male";
            if (f && !m) return "Female";
            return "";
        }

        private static void Add(List<string> l, string x) { if (!l.Contains(x)) l.Add(x); }

        public static string Classes(string desc)
        {
            string v = EquipText(desc);
            if (v.Length == 0) return "";

            // "상위" 는 Classes 를 쓰지 않는다. 먼저 걸러야 아래에 안 걸린다.
            if (v.Contains("상위") && !v.Contains("전승")) return "";

            var on = new List<string>();

            // 이름이 직업을 못박았으면 그 직업의 단계를 map.hpp 에서 읽는다.
            // "드래곤나이트" 에는 "4차" 라는 말이 없지만 MAPID_DRAGON_KNIGHT 가
            // JOBL_FOURTH 라 4차다. 반대로 "나이트 워치" 는 kRO 에선 4차인데
            // 이 서버는 JOBL_THIRD 라 3차다. 서버를 따라야 입을 수 있다.
            string wc = v;
            foreach (var (ko, _, mapid) in ByLen)
            {
                if (mapid.Length == 0 || !Named(wc, ko)) continue;
                wc = wc.Replace(ko, "");
                string? t = JobTiers.TierOf(mapid);
                if (t == "Fourth") { Add(on, "Fourth"); }
                else if (t == "Third" || t == "Third_Upper" || t == "Third_Baby")
                {
                    if (JobTiers.GroupHasFourth(mapid)) { Add(on, "All_Third"); Add(on, "Fourth"); }
                    else Add(on, "Third");
                }
                else if (t == "Upper")
                {
                    // 전승 2차. 서버는 "그 단계 이상" 으로 적는다.
                    // 스나이퍼 전용 1737 이 Upper,All_Third,Fourth 다.
                    Add(on, "Upper");
                    if (JobTiers.GroupHasFourth(mapid)) { Add(on, "All_Third"); Add(on, "Fourth"); }
                }
                // Normal(1차·2차·2-1)은 단계 제한을 안 쓴다. 혼령사·카게로우가 그렇다.
            }

            // 이름으로 못 정했으면 문구의 차수 표시를 쓴다.
            if (on.Count == 0)
            {
                if (v.Contains("전승")) on.Add("Upper");
                if (v.Contains("전승") || v.Contains("3차")) { on.Add("All_Third"); on.Add("Fourth"); }
                else if (v.Contains("4차")) on.Add("Fourth");
            }
            if (on.Count == 0) return "";

            var sb = new StringBuilder("    Classes:\n");
            foreach (string c in on) sb.Append("      ").Append(c).Append(": true\n");
            return sb.ToString();
        }

        /// <summary>
        /// 차수가 붙었을 때 1차 직업을 뺄지. "3차 검사계열" 은 룬나이트·로얄가드만
        /// 이고 검사는 아니다(서버 1191 이 Knight,Crusader 만 둔다). "전승 검사계열"
        /// 은 검사까지 포함한다(1175 가 Swordman 도 둔다).
        /// </summary>
        public static bool DropFirstJob(string desc)
        {
            string v = EquipText(desc);
            return v.Contains("3차") && !v.Contains("전승");
        }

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

        /// <summary>
        /// 설명문에서 "장착 :" 문구를 뽑는다. <b>다음 줄로 이어지는 것까지</b> 붙인다.
        ///
        /// 1203 Knife__ 가 이렇다.
        ///     장착 : 초보자 검사 마법사
        ///            궁수 상인 도둑 소울링커/닌자/드루이드 계열
        /// 첫 줄만 읽으면 궁수부터 드루이드까지 통째로 빠진다.
        ///
        /// 어디까지가 이어지는 줄인지는 "무게 :" 같은 다음 항목표시로 가른다.
        /// 표시가 없는 줄은 앞 줄의 계속으로 본다.
        ///
        /// <b>"하이퍼노비스" 는 노비스가 아니다.</b> 4차 직업 이름이라 부분문자열로
        /// 걸리면 안 된다. 590063 이 그래서 Novice 가 잘못 붙었다. 미리 지운다.
        /// </summary>
        public static string EquipText(string desc)
        {
            string[] seg = desc.Split('|');
            int at = Array.FindIndex(seg, x => Regex.IsMatch(x, @"장착\s*:"));
            if (at < 0) return "";

            var sb = new StringBuilder(Regex.Match(seg[at], @"장착\s*:\s*(.*)").Groups[1].Value);
            for (int i = at + 1; i < seg.Length; i++)
            {
                // 새 항목이 시작되면 멈춘다 ("무게 : 50", "계열 : 단검" …)
                if (Regex.IsMatch(seg[i], @"^\s*[가-힣A-Za-z]{1,10}\s*:")) break;
                if (seg[i].Trim().Length == 0) break;
                sb.Append(' ').Append(seg[i]);
            }

            return sb.ToString().Replace(" ", "");
        }

        /// <summary>"장착 : ..." 을 Jobs 블록으로. 전 직업이면 빈 문자열(생략).</summary>
        /// <summary>서버 자료 없이 부를 때. 문구에 "계열" 이 붙은 것만 넓힌다.</summary>
        public static string Jobs(string desc) => Jobs(desc, false);

        /// <summary>
        /// <paramref name="wideBase"/> 가 참이면 1차 계열 이름을 "계열" 이 안 붙어도 넓힌다.
        ///
        /// 이미 서버에 있는 장비를 고칠 때 쓴다. 그 장비가 계열을 통째로 갖고 있으면
        /// (예: Swordman+Knight+Crusader) 그 아이템은 계열 방식으로 적힌 것이므로,
        /// "검사, 상인, 드루이드 계열전용" 처럼 마지막에만 계열이 붙은 문구도
        /// 앞의 것까지 계열로 봐야 한다. 2719 Iron_Wrist 가 그렇다.
        /// </summary>
        public static string Jobs(string desc, bool wideBase)
        {
            string v = EquipText(desc);
            if (v.Length == 0) return "";

            // 전 직업이면 아무것도 안 쓴다 (rAthena 기본값)
            if (v.Contains("전직업") && !v.Contains("제외")) return "";

            // "…를 제외한 전직업". 노비스만이 아니라 "소환사를 제외한 전직업" 도 있다.
            // rAthena 관례대로 All: true 에 그 직업만 false 로 적는다.
            if (v.Contains("제외"))
            {
                var no = new List<string>();
                foreach (var (ko, line, _) in BaseLines)
                    if (v.Contains(ko)) foreach (string j in line) if (!no.Contains(j)) no.Add(j);
                string wx = v;
                foreach (var (ko, jobs, _) in ByLen)
                {
                    if (!Named(wx, ko)) continue;
                    wx = wx.Replace(ko, "");
                    foreach (string j in jobs) if (!no.Contains(j)) no.Add(j);
                }
                if (no.Count == 0) return "";
                var xb = new StringBuilder("    Jobs:\n      All: true\n");
                foreach (string j in no) xb.Append("      ").Append(j).Append(": false\n");
                return xb.ToString();
            }

            // 걸리는 것을 <b>전부</b> 모은다. 예전에는 첫 매치에서 바로 돌려줘서,
            // "검사계열/상인계열/드루이드계열 전용" 같은 설명문이 검사만 남기고
            // 나머지를 버렸다. 실측으로 282건이 그렇게 잘렸다.
            var picked = new List<string>();

            // "하이퍼노비스" 는 그 자체가 직업 이름이다. 여기 "노비스" 가 들어 있어서
            // 1차 계열 판정에 걸리면 노비스까지 붙는다. 계열 판정에서만 뺀다.
            string vb = v.Replace("하이퍼노비스", "");

            // 1차 계열은 "계열" 이 붙었는지로 넓이가 갈린다.
            foreach (var (ko, line, one) in BaseLines)
            {
                // 그 계열의 개별 직업이 따로 적혀 있으면 계열 이름은 안 넓힌다
                bool named = LineMembers.Any(x => x.ko == ko && x.names.Any(v.Contains));
                string[] pick = vb.Contains(ko + "계열") ? line
                              : !vb.Contains(ko) ? null!
                              : (wideBase && !named) ? line : one;
                if (pick == null) continue;
                foreach (string j in pick)
                    if (!picked.Contains(j)) picked.Add(j);
            }

            // 긴 이름부터 맞추고, 맞은 이름은 지운다. 안 그러면 "로드나이트" 가
            // "나이트" 에도 걸려 전승 표시가 없는 기사까지 붙는다.
            string w = v;
            foreach (var (ko, jobs, _) in ByLen)
            {
                if (!Named(w, ko)) continue;
                w = w.Replace(ko, "");
                foreach (string j in jobs)
                    if (!picked.Contains(j)) picked.Add(j);
            }
            if (picked.Count == 0) return "";

            var sb = new StringBuilder("    Jobs:\n");
            foreach (string j in picked)
            {
                // 서버가 모르는 이름을 그냥 적으면 전 직업으로 열린다. 막아서 적는다.
                if (Known(j)) sb.Append("      ").Append(j).Append(": true\n");
                else sb.Append("#      ").Append(j).Append(": true")
                       .Append("   # 이 서버에 EAJ_").Append(j.ToUpperInvariant())
                       .Append(" 가 없습니다\n");
            }
            return sb.ToString();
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
