using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>rAthena 아이템 분류 결과.</summary>
    public sealed class ItemKind
    {
        public string Type = "";        // Armor / Weapon / Card / Etc / Usable / Ammo
        public string SubType = "";     // 무기·카드 종류
        public string File = "";        // 들어갈 yml
        public bool Confident;          // 근거가 확실한가 (아니면 주석 처리)
        public bool IsContainer;        // 상자/패키지 (Container 플래그 + getgroupitem)
        public string Reason = "";
    }

    /// <summary>
    /// 아이템 종류 판별.
    ///
    /// 1순위 : equipmentproperties.lub 의 Type ("armor" / "card" / "Mweapon" ...)
    ///         클라이언트 원본이라 가장 믿을 수 있다.
    /// 2순위 : itemInfo 설명문의 "계열 :" 문구
    /// 둘 다 없으면 판별 불가로 두고 주석 처리한다.
    /// 소모품과 기타를 구분할 근거가 클라이언트에 없기 때문이다.
    /// </summary>
    public static class ItemClassifier
    {
        /// <summary>
        /// 설명문 "계열 :" → 무기 SubType.
        ///
        /// rAthena 는 SubType 값 앞에 "W_" 를 **직접 붙여서** 상수를 찾는다
        /// (itemdb.cpp: std::string type_constant = "W_" + type).
        /// 그러니 여기에는 접두사 없는 이름만 넣어야 한다. "W_1HSWORD" 를 쓰면
        /// "W_W_1HSWORD" 를 찾다 실패해서 전부 W_FIST 로 떨어진다.
        ///
        /// 지팡이 상수는 W_1HROD 가 아니라 W_STAFF / W_2HSTAFF 다.
        /// </summary>
        /// <summary>
        /// 설명문 "계열 :" → 무기 SubType.
        ///
        /// 서버에 이미 있는 무기 2,000여 개로 전수 대조해서 맞췄다.
        /// 세 가지가 어긋나 있었고 합쳐서 386개가 틀린 종류로 나가고 있었다.
        ///
        ///   1. 빠진 말   둔기 152 · 손톱 28 · 권총 23 · 풍마 9
        ///   2. 띄어쓰기  "양손 지팡이" 78 · "양손 도끼" 2
        ///                (지팡이·도끼가 먼저 걸려서 한손으로 떨어졌다)
        ///   3. 맨 이름   "창" 은 양손창 58 · "도끼" 는 양손도끼 36 이다.
        ///                한손이 아니다.
        ///
        /// 비교 전에 공백을 지우므로 "양손 지팡이" 와 "양손지팡이" 가 같다.
        /// 순서가 중요하다. 긴 것부터 본다.
        /// </summary>
        private static readonly (string ko, string sub)[] WeaponKind =
        {
            ("양손검",   "2hSword"),  ("한손검",   "1hSword"),
            ("양손창",   "2hSpear"),  ("한손창",   "1hSpear"),
            ("양손도끼", "2hAxe"),    ("한손도끼", "1hAxe"),
            ("양손지팡이","2hStaff"), ("한손지팡이","Staff"),
            ("양손메이스","2hMace"),  ("풍마수리검","Huuma"),
            ("수리검",   "Huuma"),    ("풍마",     "Huuma"),
            ("카타르",   "Katar"),
            ("너클",     "Knuckle"),  ("손톱",     "Knuckle"),
            ("악기",     "Musical"),  ("채찍",     "Whip"),
            ("둔기",     "Mace"),     ("메이스",   "Mace"),
            ("단검",     "Dagger"),   ("활",       "Bow"),
            ("책",       "Book"),
            ("리볼버",   "Revolver"), ("권총",     "Revolver"),
            ("라이플",   "Rifle"),    ("개틀링",   "Gatling"),
            ("샷건",     "Shotgun"),  ("그레네이드","Grenade"),
            ("지팡이",   "Staff"),    ("로드",     "Staff"),
            // 맨 이름은 양손이다 (서버 대조 : 창 58건 2hSpear / 도끼 36건 2hAxe)
            ("도끼",     "2hAxe"),    ("창",       "2hSpear"),
            ("검",       "1hSword"),
        };

        /// <summary>설명문 "계열 :" → 화살 SubType. rAthena 가 "AMMO_" 를 직접 붙인다.</summary>
        private static readonly (string ko, string sub)[] AmmoKind =
        {
            ("캐논볼",   "Cannonball"), ("수리검",   "Shuriken"),
            ("쿠나이",   "Kunai"),      ("그레네이드","Grenade"),
            ("빈 캔",    "Throwweapon"),("총알",     "Bullet"),
            ("탄환",     "Bullet"),     ("실탄",     "Shell"),
            ("단검",     "Dagger"),     ("화살",     "Arrow"),
        };

        /// <summary>
        /// 설명문에서 rAthena Locations 를 뽑는다.
        ///
        /// 액세서리는 "위치 :" 줄이 아예 없고 "계열 : 액세서리(왼쪽)" 안에만 부위가 있다.
        /// (클라이언트 362건 전부 그렇다) 그래서 위치 줄이 없으면 계열을 다시 본다.
        /// </summary>
        public static List<string> Locations(string desc, bool costume)
        {
            var outp = new List<string>();
            var m = Regex.Match(desc, @"위치\s*:\s*([^|]*?)(?:무게|$)");
            if (!m.Success)
            {
                // "위치 :" 줄이 없는 장비가 있다. 액세서리는 클라이언트 362건 전부,
                // 걸칠것·갑옷류도 일부가 그렇다. 이때는 계열에서 부위를 읽는다.
                //
                // 계열은 무기도 담고 있으므로("한손검") 부위 이름이 명시된 것만 받는다.
                // 여기서 상/중/하 같은 글자 추측을 하면 무기를 모자로 만든다.
                var g = Regex.Match(desc, @"계열\s*:\s*([^|]*?)(?:방어|공격|무게|$)");
                string gv = g.Success ? g.Groups[1].Value : "";
                if (gv.Contains("액세서리"))
                {
                    // 좌우 표기가 없으면 양쪽 (기존 DB 864건이 Both_Accessory)
                    if (gv.Contains("왼")) outp.Add("Left_Accessory");
                    else if (gv.Contains("오른")) outp.Add("Right_Accessory");
                    else outp.Add("Both_Accessory");
                }
                else if (gv.Contains("걸칠") || gv.Contains("걸치")) outp.Add(costume ? "Costume_Garment" : "Garment");
                else if (gv.Contains("갑옷") || gv.Contains("아머")) outp.Add("Armor");
                else if (gv.Contains("신발") || gv.Contains("슈즈")) outp.Add("Shoes");
                else if (gv.Contains("방패") || gv.Contains("쉴드")) outp.Add("Left_Hand");
                return outp;
            }
            string v = m.Groups[1].Value;

            if (costume)
            {
                if (v.Contains("걸칠") || v.Contains("걸치")) outp.Add("Costume_Garment");
                if (v.Contains("상")) outp.Add("Costume_Head_Top");
                if (v.Contains("중")) outp.Add("Costume_Head_Mid");
                if (v.Contains("하")) outp.Add("Costume_Head_Low");
                return outp.Distinct().ToList();
            }

            if (v.Contains("걸칠") || v.Contains("걸치")) outp.Add("Garment");
            if (v.Contains("갑옷") || v.Contains("아머")) outp.Add("Armor");
            if (v.Contains("신발") || v.Contains("슈즈")) outp.Add("Shoes");
            if (v.Contains("방패") || v.Contains("쉴드")) outp.Add("Left_Hand");
            if (v.Contains("무기") || v.Contains("웨폰")) outp.Add("Right_Hand");
            if (v.Contains("액세서리")) outp.Add(v.Contains("왼") || v.Contains("L") ? "Left_Accessory" : "Right_Accessory");
            if (v.Contains("이어링") || v.Contains("펜던트")) outp.Add("Right_Accessory");
            if (outp.Count == 0)
            {
                if (v.Contains("상")) outp.Add("Head_Top");
                if (v.Contains("중")) outp.Add("Head_Mid");
                if (v.Contains("하")) outp.Add("Head_Low");
            }
            return outp.Distinct().ToList();
        }

        /// <summary>
        /// 장비가 들어 있는 상자·패키지인가.
        ///
        /// 이런 아이템은 설명문에 든 장비의 설명을 통째로 베껴 넣는다.
        /// "계열 : 걸칠것 방어 : 0" 까지 그대로 들어 있어서 설명문만 보면
        /// 장비와 구별이 안 된다. 실제로 "아기상어 가방 패키지" 가
        /// Type: Armor 에 Garment 부위까지 달고 들어갔다.
        ///
        /// 두 신호로 가른다.
        ///   A. 첫 세 줄에 "…이 들어 있는 패키지" / "추가로 다음의 아이템이 포함"
        ///   B. "무게 :" 줄이 두 번 나온다 (든 장비 스펙 + 상자 자신의 스펙)
        ///
        /// 22,835건 전수 대조에서 A 나 B 에 걸린 2,383건 중
        /// equipmentproperties 에 등록된 진짜 장비는 0건이었다.
        /// 신호에 안 걸리는 오분류 후보 246건은 전부 카드라 앞단에서 걸러진다.
        /// </summary>
        public static bool IsContainer(string descJoined)
        {
            if (string.IsNullOrEmpty(descJoined)) return false;

            var parts = descJoined.Split(new[] { " | " }, StringSplitOptions.None);

            string head = string.Join(" ", parts.Take(3));
            if (Regex.IsMatch(head, @"(들어\s*있는|들어있는)\s*(패키지|상자|꾸러미)")) return true;
            if (Regex.IsMatch(head, @"추가로\s*다음의\s*아이템이\s*포함")) return true;

            int weights = parts.Count(p => Regex.IsMatch(p.Trim(), @"^무게\s*:"));
            return weights >= 2;
        }

        /// <summary>
        /// 상자의 Type 을 ID 대역 관례로 정한다. divine-pride 를 못 쓸 때의 기본값.
        /// HEAD 기준 실측: 105xxx/106xxx 는 Usable 뿐, 200xxx 는 Cash 261 / Usable 3.
        /// </summary>
        private static string ContainerType(int id)
        {
            return (id >= 200000 && id < 300000) ? "Cash" : "Usable";
        }

        public static ItemKind Classify(LuaItem it, string? equipPropType, bool petRelated = false)
        {
            string d = it.DescJoined;
            var g = Regex.Match(d, @"계열\s*:\s*([^|]*)");
            string gye = g.Success ? g.Groups[1].Value : "";
            var k = new ItemKind();

            // ── 1순위: 클라이언트 equipmentproperties ──────────────────
            if (!string.IsNullOrEmpty(equipPropType))
            {
                k.Confident = true;
                k.Reason = "equipProp:" + equipPropType;
                switch (equipPropType)
                {
                    case "card":
                        k.Type = "Card"; k.File = "item_db_etc.yml";
                        if (gye.Contains("인챈트") || it.Id >= 4700) k.SubType = "Enchant";
                        return k;
                    case "armor":
                        // 클라이언트는 쉐도우·펫 장비도 전부 "armor" 로 뭉뚱그린다.
                        // 기존 DB 6,584건 대조 결과 82%만 진짜 Armor 였다.
                        k.File = "item_db_equip.yml";
                        if (gye.Contains("쉐도우"))
                        {
                            k.Type = "ShadowGear"; k.Reason = "계열:쉐도우 장비"; return k;
                        }
                        if (d.Contains("알 부화기"))
                        {
                            k.Type = "PetEgg"; k.File = "item_db_equip.yml";
                            k.Reason = "설명문:휴대용 알 부화기"; return k;
                        }
                        if (petRelated)
                        {
                            k.Type = "PetArmor"; k.File = "item_db_equip.yml";
                            k.Reason = "펫 친밀도 참조"; return k;
                        }
                        k.Type = "Armor"; return k;
                    case "Mweapon":
                    case "Rweapon":
                        k.Type = "Weapon"; k.File = "item_db_equip.yml";
                        k.SubType = WeaponSub(gye); return k;
                    case "ammo":
                        k.Type = "Ammo"; k.File = "item_db_equip.yml";
                        k.SubType = AmmoSub(gye); return k;
                    default:
                        k.Type = "Etc"; k.File = "item_db_etc.yml";
                        k.Confident = false;
                        k.Reason = "equipProp:" + equipPropType + " (rAthena 대응 불명)";
                        return k;
                }
            }

            // ── 2순위: 설명문 계열 ────────────────────────────────────
            if (gye.Contains("카드"))
            {
                k.Type = "Card"; k.File = "item_db_etc.yml"; k.Confident = true;
                k.Reason = "계열:카드"; return k;
            }
            // 상자·패키지는 설명문이 안에 든 장비 것이라 여기서 끊는다.
            // 카드 판정보다는 뒤다 (카드 상자가 아니라 진짜 카드를 지키려고).
            //
            // 기타가 아니라 소비 아이템이다. rAthena 기존 2,344건을 보면
            //   Cash 1899 / Usable 399 / DelayConsume 33 / Etc 13
            // 으로 거의 다 item_db_usable.yml 에 있다.
            // Cash 냐 Usable 이냐는 설명문으로 못 가르므로 확정하지 않고
            // divine-pride 에 물어보게 둔다 (Confident = false).
            // 못 물어보면 ID 대역 관례로 정한다.
            if (IsContainer(d))
            {
                k.Type = ContainerType(it.Id);
                k.File = "item_db_usable.yml";
                k.Confident = true;
                k.Reason = "설명문이 든 장비 것 → 상자/패키지";
                k.IsContainer = true;
                return k;
            }
            if (gye.Contains("쉐도우"))
            {
                k.Type = "ShadowGear"; k.File = "item_db_equip.yml"; k.Confident = true;
                k.Reason = "계열:쉐도우 장비"; return k;
            }
            if (d.Contains("알 부화기"))
            {
                k.Type = "PetEgg"; k.File = "item_db_equip.yml"; k.Confident = true;
                k.Reason = "설명문:휴대용 알 부화기"; return k;
            }
            if (gye.Contains("의상") || it.Costume)
            {
                k.Type = "Armor"; k.File = "item_db_equip.yml"; k.Confident = true;
                k.Reason = "계열:" + gye.Trim(); return k;
            }
            if (Regex.IsMatch(d, @"공격\s*:"))
            {
                k.Type = "Weapon"; k.File = "item_db_equip.yml"; k.SubType = WeaponSub(gye);
                k.Confident = true; k.Reason = "설명문 공격:"; return k;
            }
            if (Regex.IsMatch(d, @"방어\s*:") || Regex.IsMatch(d, @"위치\s*:"))
            {
                k.Type = "Armor"; k.File = "item_db_equip.yml"; k.Confident = true;
                k.Reason = "설명문 방어/위치"; return k;
            }

            // ── 판별 불가 ─────────────────────────────────────────────
            k.Type = "Etc"; k.File = "item_db_etc.yml"; k.Confident = false;
            k.Reason = "근거 없음 (소모품/기타 구분 불가)";
            return k;
        }

        private static string WeaponSub(string gye)
        {
            // "양손 지팡이" 처럼 띄어 쓴 것도 같게 본다.
            string g = Regex.Replace(gye, @"\s+", "");
            foreach (var (ko, sub) in WeaponKind)
                if (g.Contains(ko)) return sub;
            return "1hSword";
        }

        private static string AmmoSub(string gye)
        {
            foreach (var (ko, sub) in AmmoKind)
                if (gye.Contains(ko)) return sub;
            return "Arrow";
        }
    }
}
