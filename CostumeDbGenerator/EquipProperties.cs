using System.Text;
using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    /// <summary>
    /// equipmentproperties.lub → rAthena 아이템 스크립트 변환기.
    ///
    /// 클라이언트는 인챈트 카드의 효과를 아래 형태의 lua 함수로 들고 있다:
    ///
    ///   [310266] = {
    ///     Type = "card",
    ///     OnStartEquip = function()
    ///       AddDamage_SKID(1, 394, 15)
    ///     end,
    ///   }
    ///
    /// 이 매핑은 추측이 아니라, 이미 rAthena 에 구현되어 있는 카드들과 대조해서 확정했다.
    ///   AddDamage_SKID(1, 스킬ID, %) → bonus2 bSkillAtk,"<스킬명>",%    (314건 전수 일치)
    ///   AddExtParam(0, 파라미터, 값) → 아래 ExtParam 표
    /// </summary>
    public sealed class EquipProperties
    {
        /// <summary>AddExtParam 파라미터 → rAthena bonus 이름.</summary>
        private static readonly Dictionary<int, string> ExtParam = new Dictionary<int, string>
        {
            {  41, "bBaseAtk"      }, {  45, "bDef"          }, {  47, "bMdef"     },
            {  49, "bHit"          }, {  50, "bFlee"         }, {  51, "bFlee2"    },
            {  52, "bCritical"     }, {  54, "bAspd"         },
            { 103, "bStr"          }, { 104, "bAgi"          }, { 105, "bVit"      },
            { 106, "bInt"          }, { 107, "bDex"          }, { 108, "bLuk"      },
            { 109, "bMaxHP"        }, { 110, "bMaxSP"        },
            { 111, "bMaxHPrate"    }, { 112, "bMaxSPrate"    },
            { 113, "bHPrecovRate"  }, { 114, "bSPrecovRate"  },
            { 140, "bMatkRate"     }, { 167, "bAspdRate"     },
            { 200, "bMatk"         }, { 207, "bAtkRate"      },
            { 234, "bPow"          }, { 235, "bSta"          }, { 236, "bWis"      },
            { 237, "bSpl"          }, { 238, "bCon"          }, { 239, "bCrt"      },
            { 242, "bPAtk"         }, { 243, "bSMatk"        },
            { 244, "bRes"          }, { 245, "bMRes"         },
            { 253, "bCRate"        }, { 254, "bHPlus"        },
        };

        /// <summary>
        /// 클라이언트 값을 rAthena 값으로 바꿀 때 나눠야 하는 배율.
        ///
        /// 크리티컬만 클라이언트가 10배 내부단위로 들고 있다.
        /// (설명문 "CRI + 3" 인 아이템의 클라이언트 값이 30)
        /// rAthena 는 bonus bCritical,val 에서 다시 val*10 을 하므로
        /// 그대로 넣으면 10배가 된다.
        ///
        /// 244/245 는 구현된 아이템의 보유 여부로 갈랐다.
        ///   244 만 쓰는 14건 → bRes 12건 / bMRes 0건
        ///   245 만 쓰는 11건 → bMRes 11건 / bRes 0건
        ///   둘 다 쓰는 69건 → 69건 모두 bRes 와 bMRes 를 함께 가짐
        /// 어긋난 2건(470444/470445)은 서버 쪽 스크립트가 미완성인 경우다.
        ///
        /// 이미 구현된 아이템 303건을 전수 대조해서 확정했다.
        /// 나머지 파라미터(bDef 307, bHit 152, bFlee 175, bPAtk 434,
        /// bSMatk 230, bCRate 87, bCrt 35)는 전부 1:1 이었다.
        /// </summary>
        private static readonly Dictionary<int, int> ExtParamDiv = new Dictionary<int, int>
        {
            { 52, 10 },   // bCritical
        };

        /// <summary>속성 인덱스 → rAthena Ele_ 상수.</summary>
        private static readonly string[] Element =
        {
            "Ele_Neutral", "Ele_Water", "Ele_Earth", "Ele_Fire", "Ele_Wind",
            "Ele_Poison", "Ele_Holy", "Ele_Dark", "Ele_Ghost", "Ele_Undead", "Ele_All",
        };

        /// <summary>
        /// 종족 인덱스 → rAthena RC_ 상수.
        /// rAthena e_race 순서와 그대로 일치한다 (map.hpp).
        /// 이미 구현된 아이템으로 대조해서 확인했다 (AddMdamage_Race 12종 전부).
        /// </summary>
        private static readonly string[] Race =
        {
            "RC_Formless", "RC_Undead", "RC_Brute", "RC_Plant", "RC_Insect", "RC_Fish",
            "RC_Demon", "RC_DemiHuman", "RC_Angel", "RC_Dragon",
            "RC_Player_Human", "RC_Player_Doram", "RC_All",
        };

        /// <summary>
        /// 몬스터 등급 인덱스 → rAthena Class_ 상수.
        /// script_constants.hpp 의 CLASS_NORMAL / BOSS / GUARDIAN 순서와 같다.
        /// 인덱스를 하나만 쓰는 아이템으로 대조해 0=Normal, 1=Boss 를 확인했다.
        /// (Boss 29건, Normal 1건. 2 는 단독 사례가 없지만 enum 순서가 명확하다)
        /// </summary>
        /// <summary>
        /// 무기 종류 인덱스 → rAthena W_ 상수. pc.hpp 의 weapon_type 과 같은 순서다.
        ///
        /// 확인 방법: 클라 콤보의 조건 집합 {3,5,7,11,16,17,18,19,20,21,22,23} 이
        /// 이 표에서 정확히 양손무기 전체와 겹친다 (양손검/창/도끼/활/카타르/총계열/
        /// 수리검/양손지팡이). 우연히 맞을 확률이 없는 배치다.
        /// </summary>
        private static readonly string[] WeaponName =
        {
            "W_FIST", "W_DAGGER", "W_1HSWORD", "W_2HSWORD", "W_1HSPEAR",
            "W_2HSPEAR", "W_1HAXE", "W_2HAXE", "W_MACE", "W_2HMACE",
            "W_STAFF", "W_BOW", "W_KNUCKLE", "W_MUSICAL", "W_WHIP",
            "W_BOOK", "W_KATAR", "W_REVOLVER", "W_RIFLE", "W_GATLING",
            "W_SHOTGUN", "W_GRENADE", "W_HUUMA", "W_2HSTAFF",
        };

        private static readonly string[] ClassName =
        {
            "Class_Normal", "Class_Boss", "Class_Guardian",
        };

        /// <summary>크기 인덱스 → rAthena Size_ 상수.</summary>
        private static readonly string[] SizeName = { "Size_Small", "Size_Medium", "Size_Large" };

        private readonly Dictionary<int, string> _body = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _skill;

        /// <summary>
        /// 클라이언트 부위 번호 → rAthena EQI_ 상수.
        ///
        /// 부위를 하나만 쓰는 콤보 495건을 대조해 확정했다 (전부 100% 일치).
        /// 쉐도우 6종은 부위 집합 대응으로 모순 없이 풀렸다.
        ///   {34,35}↔{ACC_L,ACC_R} 이므로 31=WEAPON,
        ///   {30,33}↔{ARMOR,SHOES}, {32,33}↔{SHIELD,SHOES} 이므로 33=SHOES …
        /// </summary>
        private static readonly Dictionary<string, string> EqiOf = new Dictionary<string, string>
        {
            { "2",  "EQI_ARMOR"          }, { "3",  "EQI_HAND_L"         },
            { "4",  "EQI_HAND_R"         }, { "5",  "EQI_GARMENT"        },
            { "6",  "EQI_SHOES"          }, { "10", "EQI_HEAD_TOP"       },
            { "30", "EQI_SHADOW_ARMOR"   }, { "31", "EQI_SHADOW_WEAPON"  },
            { "32", "EQI_SHADOW_SHIELD"  }, { "33", "EQI_SHADOW_SHOES"   },
            { "34", "EQI_SHADOW_ACC_R"   }, { "35", "EQI_SHADOW_ACC_L"   },
        };

        /// <summary>
        /// 세트효과를 변환하는 중인가.
        ///
        /// 아이템 자기 스크립트에서는 GetRefineLevel 이 곧 자기 제련도라 getrefine() 이다.
        /// 세트효과는 여러 아이템을 동시에 보므로 부위별로 읽어야 한다.
        /// 안 그러면 "제련도 합 15 이상" 이 getrefine()+getrefine() 이 돼서
        /// 같은 값을 두 번 더하는 꼴이 된다.
        /// </summary>
        private bool _combo;

        /// <summary>직업 ID → rAthena Job_ 상수. rAthena 소스에서 직접 읽는다.</summary>
        private Dictionary<int, string> _job = new Dictionary<int, string>();
        private List<int>? _missing;   // 현재 Convert() 중 발견한 미구현 스킬

        /// <summary>세트 효과. Combiitem 테이블: 조합ID → (구성 아이템, 효과 정의).</summary>
        public readonly Dictionary<int, ComboDef> Combos = new Dictionary<int, ComboDef>();

        public sealed class ComboDef
        {
            public List<int> Items = new List<int>();
            public string Body = "";
        }

        public int Count => _body.Count;

        /// <summary>
        /// lua 의 SkillGroup 표. 그룹번호 → 스킬 ID 들.
        /// SFCT 계열이 "이 스킬군의 고정시전" 을 가리킬 때 쓴다.
        /// </summary>
        private readonly Dictionary<int, List<int>> _skillGroup = new Dictionary<int, List<int>>();

        private EquipProperties(Dictionary<int, string> skill) { _skill = skill; }

        /// <summary>db/re/skill_db.yml 에서 스킬 ID → 이름 표를 만든다.</summary>
        public static Dictionary<int, string> LoadSkillNames(string skillDbPath)
        {
            var map = new Dictionary<int, string>();
            if (!File.Exists(skillDbPath)) return map;
            string t = File.ReadAllText(skillDbPath, LuaItemInfo.Cp949);
            foreach (Match m in Regex.Matches(t, @"^  - Id: (\d+)\s*$\r?\n\s*Name: (\S+)", RegexOptions.Multiline))
                map[int.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
            return map;
        }

        public static EquipProperties Parse(string path, Dictionary<int, string> skillNames)
        {
            var ep = new EquipProperties(skillNames);
            string text = LuaItemInfo.ReadSource(path);

            // SkillGroup = { [1004] = { 19, 14, 20 }, ... }
            var msg = Regex.Match(text, @"(?m)^SkillGroup = \{(.*?)^\}", RegexOptions.Singleline);
            if (msg.Success)
                foreach (Match g in Regex.Matches(msg.Groups[1].Value,
                                                  @"\[(\d+)\]\s*=\s*\{([^}]*)\}"))
                {
                    var ids = new List<int>();
                    foreach (Match n in Regex.Matches(g.Groups[2].Value, @"\d+"))
                        ids.Add(int.Parse(n.Value));
                    if (ids.Count > 0) ep._skillGroup[int.Parse(g.Groups[1].Value)] = ids;
                }

            // Item = { ... } 테이블과 Combiitem = { ... } 테이블이 한 파일에 같이 들어있다.
            int combiAt = text.IndexOf("\nCombiitem = {", StringComparison.Ordinal);

            foreach (Match m in Regex.Matches(text, @"^\t\[(\d+)\] = \{", RegexOptions.Multiline))
            {
                int id = int.Parse(m.Groups[1].Value);
                int open = text.IndexOf('{', m.Index);
                int close = MatchBrace(text, open);
                if (close < 0) continue;
                string body = text.Substring(open, close - open + 1);

                if (combiAt >= 0 && m.Index > combiAt)
                {
                    var def = new ComboDef { Body = body };
                    var mi = Regex.Match(body, @"Item\s*=\s*\{([^}]*)\}");
                    if (mi.Success)
                        foreach (Match n in Regex.Matches(mi.Groups[1].Value, @"\d+"))
                            def.Items.Add(int.Parse(n.Value));
                    if (def.Items.Count >= 2) ep.Combos[id] = def;
                }
                else
                {
                    ep._body[id] = body;
                }
            }
            return ep;
        }

        private static int MatchBrace(string s, int open)
        {
            int depth = 0; bool inStr = false;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) return i; }
            }
            return -1;
        }

        public sealed class Converted
        {
            public readonly List<string> Lines = new List<string>();   // rAthena bonus 구문
            public readonly List<string> Todo = new List<string>();    // 변환 못한 lua 구문

            /// <summary>skill_db.yml 에 없어서 변환 못한 스킬 ID.</summary>
            public readonly List<int> MissingSkills = new List<int>();

            public bool Complete => Todo.Count == 0 && Lines.Count > 0;
            public bool Any => Lines.Count > 0 || Todo.Count > 0;

            /// <summary>왜 자동생성이 안 됐는지 한 줄로.</summary>
            public string Reason()
            {
                if (MissingSkills.Count > 0)
                    return "skill_db.yml 에 없는 스킬 " + string.Join(", ", MissingSkills);
                if (Todo.Count > 0)
                    return "변환 못한 구문: " + string.Join(" / ", Todo.Take(2));
                return "클라이언트에 효과 정의 없음";
            }
        }

        /// <summary>
        /// 클라이언트 Stat 배열의 값. 없으면 0.
        ///
        ///   Stat = { 0, 10, 100, 270, 0,0,0,0,0,0, 5, 0,0,0,0,0,0 }
        ///
        /// 서버에 이미 있는 장비로 자리를 확인했다.
        ///   [0]  Defense       2,610/2,640
        ///   [2]  Attack        1,889/2,270  (무기가 아닌 것은 서버에 값이 없다)
        ///   [3]  MagicAttack     653/655
        ///   [10] ArmorLevel    5,349/5,349  ·  WeaponLevel 1,888/2,273
        ///
        /// 설명문에는 "마법 공격 :" 줄이 없는 장비가 많아서 (우아스처럼 MATK 를
        /// 효과 문장에만 적는다) 이 배열이 유일한 근거인 경우가 있다.
        /// </summary>
        public int StatOf(int itemId, int index)
        {
            string? body;
            if (!_body.TryGetValue(itemId, out body)) return 0;
            var m = Regex.Match(body, @"Stat\s*=\s*\{([^}]*)\}");
            if (!m.Success) return 0;
            var nums = Regex.Matches(m.Groups[1].Value, @"-?\d+");
            return index < nums.Count ? int.Parse(nums[index].Value) : 0;
        }

        /// <summary>클라이언트가 정의한 아이템 종류 ("armor" / "card" / "Mweapon" ...). 없으면 null.</summary>
        public string? TypeOf(int itemId)
        {
            string? body;
            if (!_body.TryGetValue(itemId, out body)) return null;
            var m = Regex.Match(body, @"Type\s*=\s*""(\w+)""");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>해당 아이템 정의에 특정 lua 함수가 나오는지. 종류 판별 보조용.</summary>
        public bool Mentions(int itemId, string token)
        {
            string? body;
            return _body.TryGetValue(itemId, out body) && body.Contains(token);
        }

        /// <summary>아이템 ID 에 대한 rAthena 스크립트를 만든다. 자료가 없으면 null.</summary>
        public Converted? Convert(int itemId)
        {
            string? body;
            if (!_body.TryGetValue(itemId, out body)) return null;
            return ConvertBody(body);
        }

        /// <summary>OnStartEquip 함수 본문을 rAthena 스크립트로. 아이템·세트효과 공용.</summary>
        /// <summary>세트효과 본문 변환. 제련도를 부위별로 읽는다.</summary>
        public Converted? ConvertCombo(string body)
        {
            _combo = true;
            try { return ConvertBody(body); }
            finally { _combo = false; }
        }

        /// <summary>
        /// OnStartEquip 함수의 본문만 잘라낸다.
        ///
        /// 정규식 하나로 "function() ... end" 를 잡으려 하면 안 된다.
        /// 게으른 매칭은 첫 if 블록의 end 에서 멈추고, 탐욕 매칭은 다음 아이템까지
        /// 삼킨다. 실제로 게으른 쪽을 쓰고 있어서 아이템 9,093개 중 4,179개(46%)가
        /// 잘려 나갔고 42,022줄을 잃고 있었다. 첫 조건 블록 뒤의 보너스가 통째로
        /// 사라진 것이다.
        ///
        /// 그래서 줄 단위로 깊이를 센다. lua 는 if/for/while 이 열고 end 가 닫는다.
        /// elseif·else 는 같은 블록이라 깊이를 바꾸지 않는다
        /// (이 파일에는 elseif 320개, else 209개가 있고 "else if" 형태는 없다).
        /// </summary>
        private static string? FunctionBody(string body)
        {
            var m = Regex.Match(body, @"OnStartEquip\s*=\s*function\s*\(\s*\)");
            if (!m.Success) return null;

            var lines = body.Substring(m.Index + m.Length).Split('\n');
            var outp = new List<string>();
            int depth = 1;

            foreach (string raw in lines)
            {
                string t = raw.Trim();

                if (Regex.IsMatch(t, @"^end\b"))
                {
                    depth--;
                    if (depth == 0) return string.Join("\n", outp);
                    outp.Add(raw);
                    continue;
                }

                // 블록을 여는 줄. elseif 는 열지 않는다.
                if (Regex.IsMatch(t, @"^if\b.*\bthen$") ||
                    Regex.IsMatch(t, @"^(for|while)\b.*\bdo$") ||
                    Regex.IsMatch(t, @"\bfunction\s*\("))
                    depth++;

                outp.Add(raw);
            }
            // end 가 모자라면 있는 데까지 쓴다
            return string.Join("\n", outp);
        }

        public Converted? ConvertBody(string body)
        {
            string? fnBody = FunctionBody(body);
            if (fnBody == null) return null;

            var res = new Converted();
            _missing = res.MissingSkills;
            // local 변수 → 이미 rAthena 식으로 번역해 둔 값
            //   temp = GetSkillLevel(2236)              → getskilllv("RA_AIMEDBOLT")
            //   temp = math.floor(GetSkillLevel(2236)/2) → getskilllv("RA_AIMEDBOLT")/2
            var skillVar = new Dictionary<string, string>();

            // 조건 블록 상태.
            //   depth   : 지금 몇 겹 안에 있나
            //   skipTo  : 번역 못 한 if 를 만난 깊이. 그 블록이 끝날 때까지 TODO 로 보낸다.
            //             (안 그러면 조건 안의 보너스가 무조건 적용돼 버린다)
            int depth = 0, skipTo = -1;

            var srcLines = fnBody.Split('\n');
            for (int li = 0; li < srcLines.Length; li++)
            {
                string line = srcLines[li].Trim();
                if (line.Length == 0) continue;

                // ── 상한/하한 고정 ────────────────────────────────
                //   if temp2 > 20 then
                //     temp2 = 20
                //   end
                // 은 temp2 를 min(원래식, 20) 으로 만드는 관용구다.
                // rAthena 도 min/max 를 쓴다 (item_db_equip 에 min 298회).
                //
                // 이걸 못 읽으면 조건이 번역 안 되는 if 로 취급되어 블록 전체가
                // TODO 로 빠지고, 정작 뒤에 오는 보너스까지 같이 사라진다.
                // 클라이언트에 391회 나온다.
                var mcap = Regex.Match(line, @"^if\s+(\w+)\s*([<>])\s*(-?\d+)\s+then$");
                if (mcap.Success && skipTo < 0)
                {
                    string v = mcap.Groups[1].Value, lim = mcap.Groups[3].Value;
                    int a = NextCode(srcLines, li);
                    int b = a >= 0 ? NextCode(srcLines, a) : -1;
                    string cur;
                    if (a >= 0 && b >= 0 && skillVar.TryGetValue(v, out cur)
                        && Regex.IsMatch(srcLines[a].Trim(),
                               @"^" + Regex.Escape(v) + @"\s*=\s*" + Regex.Escape(lim) + @"$")
                        && srcLines[b].Trim() == "end")
                    {
                        skillVar[v] = (mcap.Groups[2].Value == ">" ? "min(" : "max(")
                                      + cur + "," + lim + ")";
                        li = b;
                        continue;
                    }
                }

                // ── 조건 블록 ──────────────────────────────────────
                var mif = Regex.Match(line, @"^(else\s*if|elseif|if)\s+(.+?)\s+then$");
                if (mif.Success)
                {
                    bool isElse = !mif.Groups[1].Value.Equals("if", StringComparison.Ordinal);
                    string? c = skipTo >= 0 ? null : CondExpr(mif.Groups[2].Value, skillVar);
                    depth++;
                    if (c == null)
                    {
                        if (skipTo < 0) skipTo = depth;
                        res.Todo.Add(line);
                    }
                    else
                    {
                        res.Lines.Add((isElse ? "} else if (" : "if (") + c + ") {");
                    }
                    continue;
                }
                if (line == "else")
                {
                    if (skipTo >= 0) res.Todo.Add(line);
                    else res.Lines.Add("} else {");
                    continue;
                }
                if (line == "end")
                {
                    if (skipTo >= 0)
                    {
                        res.Todo.Add(line);
                        if (depth == skipTo) skipTo = -1;
                    }
                    else res.Lines.Add("}");
                    depth--;
                    continue;
                }
                // 번역 못 한 조건 안이면 본문도 손대지 않는다
                if (skipTo >= 0) { res.Todo.Add(line); continue; }

                // local temp = 0  /  선언만 하는 줄은 무시
                if (Regex.IsMatch(line, @"^local\s+\w+\s*=\s*0$")) continue;
                // SetEquipTempValue 는 클라이언트 표시용이라 서버에선 의미 없음
                if (line.StartsWith("SetEquipTempValue")) continue;

                // temp = GetSkillLevel(6548)
                // temp = math.floor(GetSkillLevel(2236) / 2)
                var mv = Regex.Match(line, @"^(\w+)\s*=\s*(.+)$");
                if (mv.Success)
                {
                    string? ex = ValueExpr(mv.Groups[2].Value, skillVar);
                    if (ex != null) skillVar[mv.Groups[1].Value] = ex;
                    else res.Todo.Add(line);
                    continue;
                }

                // AddDamage_SKID(1, 스킬ID, %)   — % 는 상수일 수도 식일 수도 있다
                var ms = Regex.Match(line, @"^AddDamage_SKID\(\s*\d+\s*,\s*(\d+)\s*,\s*(.+?)\s*\)$");
                if (ms.Success)
                {
                    int sid = int.Parse(ms.Groups[1].Value);
                    string? nm;
                    if (!_skill.TryGetValue(sid, out nm))
                    {
                        // 서버에 해당 직업/스킬이 아직 구현 안 된 경우 (예: 드루이드 미적용 빌드)
                        res.MissingSkills.Add(sid);
                        res.Todo.Add(line + "   // 스킬 ID " + sid + " 가 skill_db.yml 에 없음");
                        continue;
                    }
                    string? v = ValueExpr(ms.Groups[2].Value, skillVar);
                    if (v == null) { res.Todo.Add(line); continue; }
                    res.Lines.Add($"bonus2 bSkillAtk,\"{nm}\",{v};");
                    continue;
                }

                // AddSkillSP(스킬ID, 값)  →  bonus2 bSkillUseSP,"<스킬명>",-값
                //
                // 부호가 뒤집힌다. 클라이언트는 "SP 소모량을 25 늘린다" 인데
                // rAthena 의 bSkillUseSP 는 줄이는 쪽이 양수다.
                //   skill.cpp:10050   req.sp -= it.val;
                // 그래서 늘리려면 음수를 넣어야 한다.
                // (520047 플러시 그라인더 액스: "춉춉, 프렌지 팽의 SP 소모량 25 증가")
                var msp = Regex.Match(line, @"^AddSkillSP\(\s*(\d+)\s*,\s*(.+?)\s*\)$");
                if (msp.Success)
                {
                    int sid2 = int.Parse(msp.Groups[1].Value);
                    string? nm2;
                    if (!_skill.TryGetValue(sid2, out nm2))
                    {
                        res.MissingSkills.Add(sid2);
                        res.Todo.Add(line + "   // 스킬 ID " + sid2 + " 가 skill_db.yml 에 없음");
                        continue;
                    }
                    string? v2 = ValueExpr(msp.Groups[2].Value, skillVar);
                    if (v2 == null) { res.Todo.Add(line); continue; }
                    res.Lines.Add($"bonus2 bSkillUseSP,\"{nm2}\",-({v2});");
                    continue;
                }

                // AddExtParam(0, 파라미터, 값)  /  AddExtParam(0, 파라미터, temp * 3)
                var me = Regex.Match(line, @"^AddExtParam\(\s*\d+\s*,\s*(\d+)\s*,\s*(.+?)\s*\)$");
                if (me.Success)
                {
                    int p = int.Parse(me.Groups[1].Value);
                    string expr = me.Groups[2].Value;
                    string? bonus;
                    if (!ExtParam.TryGetValue(p, out bonus))
                    {
                        res.Todo.Add(line + "   // AddExtParam 파라미터 " + p + " 매핑 없음");
                        continue;
                    }

                    string? val = ValueExpr(expr, skillVar);
                    if (val == null) { res.Todo.Add(line); continue; }

                    int div;
                    if (ExtParamDiv.TryGetValue(p, out div))
                    {
                        string? scaled = Divide(val, div);
                        // 나눠떨어지지 않으면 손대지 않고 사람이 보게 남긴다
                        if (scaled == null) { res.Todo.Add(line); continue; }
                        val = scaled;
                    }

                    res.Lines.Add($"bonus {bonus},{val};");
                    continue;
                }

                if (TryOther(line, skillVar, res)) continue;

                res.Todo.Add(line);
            }

            // 클라이언트 함수의 마지막 end 는 바깥 정규식이 이미 먹었다.
            // 그래서 열려 있는 블록이 남으면 여기서 닫아준다.
            // "} else if (...) {" 는 닫으면서 동시에 연다. 예전에는 이런 줄을
            // 여는 쪽으로만 세서 elseif 하나마다 닫는 괄호가 하나씩 남았다.
            // (401176 진노의 관은 elseif 2개 때문에 "}" 가 2개 더 붙어
            //  parse_curly_close 로 아이템 하나가 통째로 죽었다.)
            // Indent() 와 같은 규칙으로 센다. } 로 시작하면 닫고, { 로 끝나면 연다.
            int open = 0;
            foreach (string x in res.Lines)
            {
                string t = x.Trim();
                if (t.StartsWith("}")) open--;
                if (t.EndsWith("{")) open++;
            }
            for (int i = 0; i < open; i++) res.Lines.Add("}");

            CollapseClassAll(res.Lines);
            CollapseRaceAll(res.Lines);

            // 본문이 전부 미변환이라 비어버린 조건 블록은 걷어낸다.
            // "if (...) { }" 만 남으면 문법 오류다.
            for (bool again = true; again; )
            {
                again = false;
                for (int i = 0; i + 1 < res.Lines.Count; i++)
                {
                    if (res.Lines[i].TrimEnd().EndsWith("{") && res.Lines[i + 1].Trim() == "}")
                    {
                        res.Lines.RemoveAt(i + 1);
                        res.Lines.RemoveAt(i);
                        again = true;
                        break;
                    }
                }
            }

            Indent(res.Lines);

            return res.Any ? res : null;
        }

        /// <summary>
        /// 조건 블록 안을 3칸씩 들여쓴다.
        ///
        /// rAthena 기존 스크립트의 관례다. item_db_equip.yml 에서 if 블록 안의
        /// 첫 줄을 세어보면 9칸이 5,990건으로 96% 다. Script 본문 자체가 6칸이니
        /// 블록 하나당 3칸이 붙는 셈이다.
        ///
        /// "} else if (...) {" 는 닫으면서 동시에 열기 때문에, 그 줄 자신은
        /// 바깥 깊이로 찍고 다음 줄부터 다시 들어간다.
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

        /// <summary>
        /// 값을 배율로 나눈다. 상수면 계산해서 돌려주고,
        /// getskilllv 같은 식이면 뒤에 /n 을 붙인다.
        /// 상수인데 나눠떨어지지 않으면 null (사람이 판단해야 한다).
        /// </summary>
        private static string? Divide(string val, int div)
        {
            if (div <= 1) return val;

            int n;
            if (int.TryParse(val, out n))
                return (n % div == 0) ? (n / div).ToString() : null;

            // 같은 수로 곱해져 있으면 약분한다.
            //   getskilllv("X")*10  ÷10  →  getskilllv("X")
            // 안 그러면 "*10/10" 같은 지저분한 식이 남는다.
            var m = Regex.Match(val, @"^(.+)\*" + div + @"$");
            if (m.Success) return m.Groups[1].Value;

            // 곱한 수가 배수면 몫만 남긴다.  X*30 ÷10 → X*3
            m = Regex.Match(val, @"^(.+)\*(\d+)$");
            if (m.Success)
            {
                int k = int.Parse(m.Groups[2].Value);
                if (k % div == 0)
                {
                    int q = k / div;
                    return q == 1 ? m.Groups[1].Value : m.Groups[1].Value + "*" + q;
                }
            }

            return "(" + val + ")/" + div;
        }

        /// <summary>
        /// AddExtParam / AddDamage_SKID 외의 구문들.
        /// 매핑은 전부 이미 구현되어 있는 아이템들과 대조해서 확정했다 (괄호 안은 표본 수).
        /// </summary>
        private bool TryOther(string line, Dictionary<string, string> skillVar, Converted res)
        {
            var m = Regex.Match(line, @"^(\w+)\((.*)\)$");
            if (!m.Success) return false;
            string fn = m.Groups[1].Value;
            var a = SplitArgs(m.Groups[2].Value);

            switch (fn)
            {
                // AddMeleeAttackDamage(1, v) → bonus bShortAtkRate,v;   (표본 34)
                case "AddMeleeAttackDamage":
                case "AddRangeAttackDamage":
                {
                    if (a.Count != 2) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    string b = fn == "AddMeleeAttackDamage" ? "bShortAtkRate" : "bLongAtkRate";
                    res.Lines.Add($"bonus {b},{v};");
                    return true;
                }

                // SubSpellCastTime(v) → bonus bVariableCastrate,-v;     (표본 32)
                // SubSpellDelay(v)    → bonus bDelayrate,-v;            (표본 19)
                case "SubSpellCastTime":
                case "SubSpellDelay":
                {
                    if (a.Count != 1) return false;
                    string? v = ValueExpr(a[0], skillVar); if (v == null) return false;
                    string b = fn == "SubSpellCastTime" ? "bVariableCastrate" : "bDelayrate";
                    res.Lines.Add($"bonus {b},-{Wrap(v)};");
                    return true;
                }

                // SubSkillDelay(스킬ID, ms) → bonus2 bSkillCooldown,"<스킬>",-ms;
                case "SubSkillDelay":
                {
                    if (a.Count != 2) return false;
                    int sid;
                    if (!int.TryParse(a[0], out sid)) return false;
                    string? nm;
                    if (!_skill.TryGetValue(sid, out nm))
                    {
                        if (_missing != null && !_missing.Contains(sid)) _missing.Add(sid);
                        return false;
                    }
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSkillCooldown,\"{nm}\",-{Wrap(v)};");
                    return true;
                }

                // SFCT = Skill Fixed Cast Time. 고정 시전시간.
                //   (자기아이템ID, 값, 스킬그룹)
                //   그룹 0 이면 전체, 아니면 SkillGroup 표의 스킬들만.
                //   Amount 는 ms 그대로, Permill 은 1/1000 이라 10 으로 나눠 %가 된다.
                //
                // 근거: 570002 등 12건의 (…,500,7000) 이 전부
                //   bonus2 bSkillFixedCast,"WM_REVERBERATION",-500;  (7000={2414})
                // 590006 의 (…,500,9001) 이 AB_DUPLELIGHT (9001={2054}),
                // 540110/540091 의 (…,2500,1004) 가 3볼트 (1004={19,14,20}).
                // Permill 은 70→-7, 100→-10, 30→-3, 200→-20 으로 4/4 일치.
                case "SubSFCTEquipAmount":
                case "AddSFCTEquipAmount":
                case "SubSFCTEquipPermill":
                {
                    if (a.Count < 2 || a.Count > 3) return false;
                    bool permill = fn.EndsWith("Permill");
                    string sign = fn.StartsWith("Add") ? "" : "-";

                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    if (permill)
                    {
                        v = Divide(v, 10);
                        if (v == null) return false;
                    }

                    int grp = 0;
                    if (a.Count == 3 && !int.TryParse(a[2].Trim(), out grp)) return false;

                    if (grp == 0)
                    {
                        string b0 = permill ? "bFixedCastrate" : "bFixedCast";
                        res.Lines.Add($"bonus {b0},{sign}{Wrap(v)};");
                        return true;
                    }

                    // 비율 + 스킬군은 rAthena 에 대응 보너스가 없다 (bSkillFixedCastrate 없음)
                    if (permill) return false;

                    List<int> gs;
                    if (!_skillGroup.TryGetValue(grp, out gs)) return false;
                    var names = new List<string>();
                    foreach (int sid3 in gs)
                    {
                        string? gn;
                        if (!_skill.TryGetValue(sid3, out gn))
                        {
                            if (_missing != null && !_missing.Contains(sid3)) _missing.Add(sid3);
                            return false;
                        }
                        names.Add(gn);
                    }
                    foreach (string gn in names)
                        res.Lines.Add($"bonus2 bSkillFixedCast,\"{gn}\",{sign}{Wrap(v)};");
                    return true;
                }

                // AddNeverknockback(?) → bonus bNoKnockback;
                // 구현된 4개 아이템 전부 이 보너스를 갖고 있다 (4/4).
                case "AddNeverknockback":
                {
                    res.Lines.Add("bonus bNoKnockback;");
                    return true;
                }

                // AddSPdrain(확률/10, v) → bonus2 bSPDrainRate,확률,v;
                // 첫 인자에 10 을 곱한 값이 확률이다. 구현된 아이템에서
                // 1→10 (29회), 2→20 (3회), 4→40, 10→100 으로 전부 일치했다.
                case "AddSPdrain":
                {
                    if (a.Count != 2) return false;
                    int rate;
                    if (!int.TryParse(a[0].Trim(), out rate)) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSPDrainRate,{rate * 10},{v};");
                    return true;
                }

                // EnableSkill(스킬, 레벨) → skill "이름",레벨;
                // 2537→ALL_ODINS_POWER, 692→ALL_CATCRY, 26→AL_TELEPORT 로 확인.
                case "EnableSkill":
                {
                    if (a.Count != 2) return false;
                    int esk;
                    if (!int.TryParse(a[0].Trim(), out esk)) return false;
                    string? enm;
                    if (!_skill.TryGetValue(esk, out enm))
                    {
                        if (_missing != null && !_missing.Contains(esk)) _missing.Add(esk);
                        return false;
                    }
                    string? elv = ValueExpr(a[1], skillVar); if (elv == null) return false;
                    res.Lines.Add($"skill \"{enm}\",{elv};");
                    return true;
                }

                // SubSPconsumption(v) → bonus bUseSPrate,-v;
                case "SubSPconsumption":
                {
                    if (a.Count != 1) return false;
                    string? sv = ValueExpr(a[0], skillVar); if (sv == null) return false;
                    res.Lines.Add($"bonus bUseSPrate,-{Wrap(sv)};");
                    return true;
                }

                // PerfectDamage(1) → bonus bNoSizeFix;
                // 크기 보정을 무시한다는 뜻. 구현된 6건 전부 이 보너스였다.
                case "PerfectDamage":
                {
                    res.Lines.Add("bonus bNoSizeFix;");
                    return true;
                }

                // AddMdamage_Class(등급, v) → bonus2 bMagicAddClass,Class_X,v;
                // ClassAddDamage 와 달리 인자가 둘이다.
                case "AddMdamage_Class":
                case "AddDamage_Class":
                {
                    if (a.Count != 2) return false;
                    string? cl = Lookup(ClassName, a[0]); if (cl == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    string bn = fn == "AddMdamage_Class" ? "bMagicAddClass" : "bAddClass";
                    res.Lines.Add($"bonus2 {bn},{cl},{v};");
                    return true;
                }

                // AddSkillDelay(스킬, ms) → bonus2 bSkillCooldown,"이름",ms;
                // rAthena 는 감소를 음수로 쓴다. Add 는 증가이므로 양수 그대로.
                case "AddSkillDelay":
                {
                    if (a.Count != 2) return false;
                    int sid2;
                    if (!int.TryParse(a[0].Trim(), out sid2)) return false;
                    string? nm2;
                    if (!_skill.TryGetValue(sid2, out nm2))
                    {
                        if (_missing != null && !_missing.Contains(sid2)) _missing.Add(sid2);
                        return false;
                    }
                    string? v2 = ValueExpr(a[1], skillVar); if (v2 == null) return false;
                    res.Lines.Add($"bonus2 bSkillCooldown,\"{nm2}\",{v2};");
                    return true;
                }

                // ClassAddDamage(등급, ?, v)  → bonus2 bAddClass,Class_X,v;
                // ClassMAddDamage(등급, ?, v) → bonus2 bMagicAddClass,Class_X,v;
                // ClassTolerace(등급, ?, v)   → bonus2 bSubClass,Class_X,v;
                //
                // 0/1/2 를 다 부르면 rAthena 는 Class_All 하나로 합친다.
                // 그건 Convert 가 끝난 뒤 CollapseClassAll() 이 처리한다.
                case "ClassAddDamage":
                case "ClassMAddDamage":
                case "ClassTolerace":
                {
                    if (a.Count != 3) return false;
                    string? cl = Lookup(ClassName, a[0]); if (cl == null) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    string bn = fn == "ClassAddDamage" ? "bAddClass"
                              : fn == "ClassMAddDamage" ? "bMagicAddClass" : "bSubClass";
                    res.Lines.Add($"bonus2 {bn},{cl},{v};");
                    return true;
                }

                // 방어·마방·저항 무시 계열.
                // 이미 구현된 아이템으로 대조해 정했다.
                //   SetIgnoreDefRace_Percent   → bIgnoreDefRaceRate   (339건)
                //   SetIgnoreMdefRace          → bIgnoreMdefRaceRate  (57건)
                //   AddIgnore_RES_RacePercent  → bIgnoreResRaceRate   (76건)
                //   AddIgnore_MRES_RacePercent → bIgnoreMResRaceRate  (76건)
                case "SetIgnoreDefRace_Percent":
                case "SetIgnoreDEFRace":
                case "SetIgnoreMdefRace":
                case "AddIgnore_RES_RacePercent":
                case "AddIgnore_MRES_RacePercent":
                {
                    if (a.Count != 2) return false;
                    string? rc = RaceOf(a[0]); if (rc == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    string bn = fn == "SetIgnoreMdefRace" ? "bIgnoreMdefRaceRate"
                              : fn == "AddIgnore_RES_RacePercent" ? "bIgnoreResRaceRate"
                              : fn == "AddIgnore_MRES_RacePercent" ? "bIgnoreMResRaceRate"
                              : "bIgnoreDefRaceRate";
                    res.Lines.Add($"bonus2 {bn},{rc},{v};");
                    return true;
                }

                //   SetIgnoreMdefClass        → bIgnoreMdefClassRate
                //   SetIgnoreDefClass_Percent → bIgnoreDefClassRate
                case "SetIgnoreMdefClass":
                case "SetIgnoreDefClass_Percent":
                case "SetIgnoreDEFClass":
                {
                    if (a.Count != 2) return false;
                    string? cl = Lookup(ClassName, a[0]); if (cl == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    string bn = fn == "SetIgnoreMdefClass" ? "bIgnoreMdefClassRate"
                                                          : "bIgnoreDefClassRate";
                    res.Lines.Add($"bonus2 {bn},{cl},{v};");
                    return true;
                }

                // AddAttrTolerace(속성, v) → bonus2 bSubEle,Ele_X,v;
                // AddRaceTolerace(종족, v) → bonus2 bSubRace,RC_X,v;
                case "AddAttrTolerace":
                case "SubAttrTolerace":
                {
                    if (a.Count != 2) return false;
                    string? e = Lookup(Element, a[0]); if (e == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSubEle,{e},{Sign(fn, v)};");
                    return true;
                }
                case "AddRaceTolerace":
                {
                    if (a.Count != 2) return false;
                    string? rc = RaceOf(a[0]); if (rc == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSubRace,{rc},{v};");
                    return true;
                }

                // SubDamage_Size(?, 크기, v)  → bonus2 bSubSize,Size_X,v;
                case "SubDamage_Size":
                case "SubMDamage_Size":
                {
                    if (a.Count != 3) return false;
                    string? sz = Lookup(SizeName, a[1]); if (sz == null) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSubSize,{sz},{v};");
                    return true;
                }

                // SubDamage_Property(?, 속성, v)  → bonus2 bSubEle,Ele_X,v;
                case "SubDamage_Property":
                case "SubMDamage_Property":
                {
                    if (a.Count != 3) return false;
                    string? e = Lookup(Element, a[1]); if (e == null) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bSubEle,{e},{v};");
                    return true;
                }

                // AddReceiveItem_Equip(v) → bonus2 bDropAddRace,RC_All,v;  (30건 대조)
                case "AddReceiveItem_Equip":
                {
                    if (a.Count != 1) return false;
                    string? v = ValueExpr(a[0], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bDropAddRace,RC_All,{v};");
                    return true;
                }

                // 아래 넷은 이미 구현된 아이템에서 대조해 정한 것이다.
                //   AddDamage_HIT   → bNonCritAtkRate   (153건)
                //   AddGuideAttack  → bPerfectHitAddRate (116건)
                //   AddSpellDelay   → bDelayrate        (16건)
                //   AddSpellCastTime→ bVariableCastrate (24건)
                case "AddDamage_HIT":
                case "SubDamage_HIT":
                {
                    if (a.Count != 2) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bNonCritAtkRate,{Sign(fn, v)};");
                    return true;
                }
                case "AddGuideAttack":
                {
                    if (a.Count != 1) return false;
                    string? v = ValueExpr(a[0], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bPerfectHitAddRate,{v};");
                    return true;
                }
                case "AddSpellDelay":
                case "SubSpellDelay2":
                {
                    if (a.Count != 1) return false;
                    string? v = ValueExpr(a[0], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bDelayrate,{Sign(fn, v)};");
                    return true;
                }
                case "AddSpellCastTime":
                {
                    if (a.Count != 1) return false;
                    string? v = ValueExpr(a[0], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bVariableCastrate,{v};");
                    return true;
                }

                // SubXxx 는 AddXxx 의 부호만 뒤집은 것이다
                case "SubMeleeAttackDamage":
                {
                    if (a.Count != 2) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bShortAtkRate,-{Wrap(v)};");
                    return true;
                }
                case "SubDamage_CRI":
                {
                    if (a.Count != 2) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bCritAtkRate,-{Wrap(v)};");
                    return true;
                }
                case "SubSkillMDamage":
                {
                    if (a.Count != 2) return false;
                    string? e = Lookup(Element, a[0]); if (e == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bMagicAtkEle,{e},-{Wrap(v)};");
                    return true;
                }

                // SubExtParam(0, 파라미터, v) : AddExtParam 의 반대
                case "SubExtParam":
                {
                    if (a.Count != 3) return false;
                    int p;
                    if (!int.TryParse(a[1].Trim(), out p)) return false;
                    string? bn;
                    if (!ExtParam.TryGetValue(p, out bn)) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    int dv;
                    if (ExtParamDiv.TryGetValue(p, out dv))
                    {
                        string? sc2 = Divide(v, dv);
                        if (sc2 == null) return false;
                        v = sc2;
                    }
                    res.Lines.Add($"bonus {bn},-{Wrap(v)};");
                    return true;
                }

                // RaceAddDamage(종족, v)   → bonus2 bAddRace,RC_X,v;
                // AddMdamage_Race(종족, v) → bonus2 bMagicAddRace,RC_X,v;
                // SubRaceTolerace(종족, v) → bonus2 bSubRace,RC_X,v;
                case "RaceAddDamage":
                case "AddMdamage_Race":
                case "SubRaceTolerace":
                {
                    if (a.Count != 2) return false;
                    string? rc = RaceOf(a[0]); if (rc == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    string bn = fn == "RaceAddDamage" ? "bAddRace"
                              : fn == "AddMdamage_Race" ? "bMagicAddRace" : "bSubRace";
                    res.Lines.Add($"bonus2 {bn},{rc},{v};");
                    return true;
                }

                // AddEXPPercent_KillRace(종족, v) → bonus2 bExpAddRace,RC_X,v;
                case "AddEXPPercent_KillRace":
                {
                    if (a.Count != 2) return false;
                    string? rc = RaceOf(a[0]); if (rc == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bExpAddRace,{rc},{v};");
                    return true;
                }

                // AddDamage_CRI(?, v) → bonus bCritAtkRate,v;   (구현 아이템 대조 확인)
                case "AddDamage_CRI":
                {
                    if (a.Count != 2) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus bCritAtkRate,{v};");
                    return true;
                }

                // AddSkillMDamage(속성, v) → bonus2 bMagicAtkEle,Ele_X,v;   (표본 33)
                case "AddSkillMDamage":
                {
                    if (a.Count != 2) return false;
                    string? e = Lookup(Element, a[0]); if (e == null) return false;
                    string? v = ValueExpr(a[1], skillVar); if (v == null) return false;
                    res.Lines.Add($"bonus2 bMagicAtkEle,{e},{v};");
                    return true;
                }

                // AddDamage_Property(1, 속성, v)  → bonus2 bAddEle,Ele_X,v;
                // AddMDamage_Property(1, 속성, v) → bonus2 bMagicAddEle,Ele_X,v;
                case "AddDamage_Property":
                case "AddMDamage_Property":
                {
                    if (a.Count != 3) return false;
                    string? e = Lookup(Element, a[1]); if (e == null) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    string b = fn == "AddDamage_Property" ? "bAddEle" : "bMagicAddEle";
                    res.Lines.Add($"bonus2 {b},{e},{v};");
                    return true;
                }

                // AddDamage_Size(1, 크기, v)  → bonus2 bAddSize,Size_X,v;
                // AddMDamage_Size(1, 크기, v) → bonus2 bMagicAddSize,Size_X,v;
                case "AddDamage_Size":
                case "AddMDamage_Size":
                {
                    if (a.Count != 3) return false;
                    string? s = Lookup(SizeName, a[1]); if (s == null) return false;
                    string? v = ValueExpr(a[2], skillVar); if (v == null) return false;
                    string b = fn == "AddDamage_Size" ? "bAddSize" : "bMagicAddSize";
                    res.Lines.Add($"bonus2 {b},{s},{v};");
                    return true;
                }
            }
            return false;
        }

        private static string? Lookup(string[] table, string arg)
        {
            int i;
            if (!int.TryParse(arg.Trim(), out i)) return null;
            return (i >= 0 && i < table.Length) ? table[i] : null;
        }

        /// <summary>다음 빈 줄이 아닌 줄의 위치. 없으면 -1.</summary>
        private static int NextCode(string[] lines, int from)
        {
            for (int i = from + 1; i < lines.Length; i++)
                if (lines[i].Trim().Length > 0) return i;
            return -1;
        }

        /// <summary>괄호 안 인자를 콤마로 나눈다. 중첩 괄호는 유지한다.</summary>
        private static List<string> SplitArgs(string s)
        {
            var outp = new List<string>();
            int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')') depth--;
                else if (s[i] == ',' && depth == 0) { outp.Add(s.Substring(start, i - start).Trim()); start = i + 1; }
            }
            string last = s.Substring(start).Trim();
            if (last.Length > 0 || outp.Count > 0) outp.Add(last);
            return outp;
        }

        /// <summary>
        /// lua 값 식을 rAthena 식으로 옮긴다.
        ///   12                          → 12
        ///   GetSkillLevel(2236)         → getskilllv("RA_AIMEDBOLT")
        ///   temp                        → (temp 에 대입돼 있던 식)
        ///   temp * 10 / 5 * temp        → getskilllv("...")*10
        ///   math.floor(temp / 2)        → getskilllv("...")/2
        /// rAthena 스크립트의 / 는 정수 나눗셈이라 math.floor 는 그냥 벗겨내면 된다.
        /// </summary>
        private string? ValueExpr(string expr, Dictionary<string, string> vars)
        {
            expr = expr.Trim();
            if (expr.Length == 0) return null;
            if (Regex.IsMatch(expr, @"^-?\d+$")) return expr;

            // math.floor(...) → 껍데기만 벗긴다
            var f = Regex.Match(expr, @"^math\.floor\s*\(\s*(.+)\s*\)$");
            if (f.Success) return ValueExpr(f.Groups[1].Value, vars);

            // 통째로 감싼 괄호는 벗긴다.  "(temp * 7)" → temp * 7
            if (expr.StartsWith("(") && expr.EndsWith(")") && Balanced(expr.Substring(1, expr.Length - 2)))
            {
                string? inner = ValueExpr(expr.Substring(1, expr.Length - 2), vars);
                if (inner != null) return inner;
            }

            // 덧셈·뺄셈이 먼저다 (곱셈보다 결합력이 약하므로 바깥쪽에서 자른다)
            var add = SplitTop(expr, "+-");
            if (add != null)
            {
                string? l = ValueExpr(add.Item1, vars);
                string? r = ValueExpr(add.Item3, vars);
                if (l == null || r == null) return null;
                return l + add.Item2 + Wrap(r);
            }

            // get(N) : 캐릭터 상태값. 이미 구현된 아이템으로 대조해서 확정했다.
            //   11 → BaseLevel (430건)   55 → JobLevel (7건)
            //   32~37 → STR AGI VIT INT DEX LUK  (readparam, 각 19~48건)
            // get(19) 는 신호가 약해서(BaseJob 14) 넣지 않는다. 틀리면 조용히 어긋난다.
            var gp = Regex.Match(expr, @"^get\s*\(\s*(\d+)\s*\)$");
            if (gp.Success)
            {
                switch (gp.Groups[1].Value)
                {
                    case "11": return "BaseLevel";
                    case "55": return "JobLevel";
                    case "32": return "readparam(bStr)";
                    case "33": return "readparam(bAgi)";
                    case "34": return "readparam(bVit)";
                    case "35": return "readparam(bInt)";
                    case "36": return "readparam(bDex)";
                    case "37": return "readparam(bLuk)";
                    // 신규 스탯 (POW STA WIS SPL CON CRT). 각 6건씩 대조 확인.
                    case "255": return "readparam(bPow)";
                    case "256": return "readparam(bSta)";
                    case "257": return "readparam(bWis)";
                    case "258": return "readparam(bSpl)";
                    case "259": return "readparam(bCon)";
                    case "260": return "readparam(bCrt)";
                    // 룬 강화도. rAthena 에 getupgrade_rune() 이 있다 (script.cpp).
                    case "264": return "getupgrade_rune()";
                    // get(263) 은 활성 룬북 수인데, rAthena 는 그걸 조건으로 쓰지 않고
                    // rune_db.yml 의 Scripts.Amount 로 표현한다. 그래서 여기선 안 만든다.
                    // get(19) 는 직업 ID 라 클라이언트 번호 → rAthena Job_ 표가 따로 필요하다.
                    default: return null;
                }
            }

            // GetEquipWeaponLv(부위) → getequipweaponlv()
            // rAthena 에 같은 명령이 있다 (script.cpp, DB 에서 13회 사용).
            if (Regex.IsMatch(expr, @"^GetEquipWeaponLv\s*\(.*\)$"))
                return "getequipweaponlv()";

            // GetRefineLevel(부위) → getrefine()
            //
            // 클라이언트는 부위 번호를 넘기지만 rAthena 의 getrefine() 은
            // 지금 판정 중인 장비 자신의 제련도라서 인자가 없다.
            // 기존 스크립트 6,115회 중 5,151회가 .@r 에 담아 쓰는 관례다.
            var mr = Regex.Match(expr, @"^GetRefineLevel\s*\(\s*(\d+)\s*\)$");
            if (mr.Success)
            {
                string eqi;
                if (_combo && EqiOf.TryGetValue(mr.Groups[1].Value, out eqi))
                    return "getequiprefinerycnt(" + eqi + ")";
                return "getrefine()";
            }
            // GetRefineLevel(GetLocation()) 처럼 부위를 못 집으면 자기 자신으로 본다
            if (Regex.IsMatch(expr, @"^GetRefineLevel\s*\(.*\)$"))
                return "getrefine()";

            // GetEquipGradeLevel(부위) → getenchantgrade()
            // 제련도와 같은 이유로 세트효과에서는 부위를 명시해야 한다.
            var mg = Regex.Match(expr, @"^GetEquipGradeLevel\s*\(\s*(\d+)\s*\)$");
            if (mg.Success)
            {
                string geqi;
                if (_combo && EqiOf.TryGetValue(mg.Groups[1].Value, out geqi))
                    return "getenchantgrade(" + geqi + ")";
                return "getenchantgrade()";
            }
            if (Regex.IsMatch(expr, @"^GetEquipGradeLevel\s*\(.*\)$"))
                return "getenchantgrade()";

            // GetWeaponClass(부위) → getiteminfo(getequipid(EQI_X),ITEMINFO_VIEW)
            // 장비의 view 값이 곧 무기 종류다. rAthena DB 도 이 관용구를 쓴다.
            var mw = Regex.Match(expr, @"^GetWeaponClass\s*\(\s*(\d+)\s*\)$");
            if (mw.Success)
            {
                string weqi;
                if (!EqiOf.TryGetValue(mw.Groups[1].Value, out weqi)) weqi = "EQI_HAND_R";
                return "getiteminfo(getequipid(" + weqi + "),ITEMINFO_VIEW)";
            }

            // GetSkillLevel(2236)
            var g = Regex.Match(expr, @"^GetSkillLevel\s*\(\s*(\d+)\s*\)$");
            if (g.Success)
            {
                int sid = int.Parse(g.Groups[1].Value);
                string? nm;
                if (!_skill.TryGetValue(sid, out nm))
                {
                    if (_missing != null && !_missing.Contains(sid)) _missing.Add(sid);
                    return null;
                }
                return $"getskilllv(\"{nm}\")";
            }

            // 이미 풀어둔 지역 변수
            string? known;
            if (vars.TryGetValue(expr, out known)) return known;

            // 이항 연산: 좌우 어느 쪽이 숫자여도 된다 (temp * 10, 5 * temp, temp / 2)
            //
            // 괄호 안의 연산자를 잘라버리면 안 된다.
            // "12 * math.floor(temp / 3)" 을 단순 정규식으로 자르면
            // 안쪽 / 에 걸려 통째로 실패한다. SplitTop 은 깊이를 센다.
            var b = SplitTop(expr, "*/");
            if (b != null)
            {
                string? l = ValueExpr(b.Item1, vars);
                string? r = ValueExpr(b.Item3, vars);
                if (l == null || r == null) return null;
                string op = b.Item2;

                // 곱셈은 교환법칙이 성립하니 "5 * temp" 는 "temp*5" 로 정규화한다.
                // 나눗셈은 순서를 바꾸면 안 된다.
                if (op == "*" && Regex.IsMatch(l, @"^-?\d+$") && !Regex.IsMatch(r, @"^-?\d+$"))
                    return Wrap(r) + "*" + l;
                return Wrap(l) + op + Wrap(r);
            }
            return null;
        }

        /// <summary>
        /// 플레이어를 뺀 10개 종족에 같은 값을 주면 rAthena 관례대로 줄인다.
        ///   bonus2 bAddRace,RC_All,v;
        ///   bonus2 bAddRace,RC_Player_Human,-v;
        ///   bonus2 bAddRace,RC_Player_Doram,-v;
        /// 결과는 같고 기존 DB 가 쓰는 형태다. 안 줄이면 멀쩡한 스크립트를
        /// 열 줄짜리로 바꿔놓는 꼴이 된다.
        /// </summary>
        private static void CollapseRaceAll(List<string> lines)
        {
            string[] mobs = { "RC_Formless", "RC_Undead", "RC_Brute", "RC_Plant", "RC_Insect",
                              "RC_Fish", "RC_Demon", "RC_DemiHuman", "RC_Angel", "RC_Dragon" };

            foreach (string bn in new[] { "bAddRace", "bMagicAddRace", "bSubRace",
                                          "bIgnoreDefRaceRate", "bIgnoreMdefRaceRate",
                                          "bIgnoreResRaceRate", "bIgnoreMResRaceRate" })
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    var m = Regex.Match(lines[i], @"^bonus2 " + bn + @",(RC_\w+),(.+);$");
                    if (!m.Success || Array.IndexOf(mobs, m.Groups[1].Value) < 0) continue;

                    string v = m.Groups[2].Value;
                    var idx = new List<int>();
                    foreach (string r in mobs)
                    {
                        int at = lines.IndexOf($"bonus2 {bn},{r},{v};");
                        if (at < 0) { idx.Clear(); break; }
                        idx.Add(at);
                    }
                    if (idx.Count != mobs.Length) continue;

                    idx.Sort();
                    int keep = idx[0];
                    for (int k = idx.Count - 1; k >= 1; k--) lines.RemoveAt(idx[k]);
                    lines[keep] = $"bonus2 {bn},RC_All,{v};";
                    lines.Insert(keep + 1, $"bonus2 {bn},RC_Player_Human,-{Wrap(v)};");
                    lines.Insert(keep + 2, $"bonus2 {bn},RC_Player_Doram,-{Wrap(v)};");
                    i = -1;
                }
            }
        }

        /// <summary>
        /// Normal / Boss / Guardian 세 등급에 같은 값을 주면 Class_All 로 합친다.
        /// rAthena 가 실제로 그렇게 쓴다 (Class_All 362회).
        /// </summary>
        private static void CollapseClassAll(List<string> lines)
        {
            foreach (string bn in new[] { "bAddClass", "bMagicAddClass", "bSubClass" })
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    var m = Regex.Match(lines[i],
                        @"^bonus2 " + bn + @",Class_Normal,(.+);$");
                    if (!m.Success) continue;
                    string v = m.Groups[1].Value;
                    int bo = lines.IndexOf($"bonus2 {bn},Class_Boss,{v};");
                    int gu = lines.IndexOf($"bonus2 {bn},Class_Guardian,{v};");
                    if (bo < 0 || gu < 0) continue;

                    lines[i] = $"bonus2 {bn},Class_All,{v};";
                    lines.RemoveAt(Math.Max(bo, gu));
                    lines.RemoveAt(Math.Min(bo, gu));
                    i = -1;   // 목록이 바뀌었으니 처음부터
                }
            }
        }

        /// <summary>함수 이름이 Sub 로 시작하면 부호를 뒤집는다.</summary>
        private static string Sign(string fn, string v)
        {
            return fn.StartsWith("Sub", StringComparison.Ordinal) ? "-" + Wrap(v) : v;
        }

        /// <summary>
        /// rAthena 소스에서 직업 ID 표를 읽는다.
        ///   src/common/mmo.hpp   enum e_job     : 이름 → 값
        ///   src/map/script_constants.hpp        : 스크립트에서 쓸 수 있는 것만 추림
        ///
        /// 클라이언트의 GetPureJob() / get(19) 가 넘기는 값이 이 enum 값과 같다.
        /// 실제로 클라가 비교하는 94종을 전부 대조해 빠짐없이 맞는 걸 확인했다.
        ///
        /// 서버 소스에서 직접 읽으므로 그 서버에 있는 직업만 쓰게 된다.
        /// </summary>
        public void LoadJobNames(string rathenaRoot)
        {
            try
            {
                string mmo = Path.Combine(rathenaRoot, "src", "common", "mmo.hpp");
                string cst = Path.Combine(rathenaRoot, "src", "map", "script_constants.hpp");
                if (!File.Exists(mmo) || !File.Exists(cst)) return;

                var em = Regex.Match(File.ReadAllText(mmo), @"enum e_job\s*(?::[^{]*)?\{(.*?)
\};",
                                     RegexOptions.Singleline);
                if (!em.Success) return;

                var val = new Dictionary<string, int>(StringComparer.Ordinal);
                int cur = 0;
                foreach (string raw in em.Groups[1].Value.Split((char)10))
                {
                    string line = Regex.Replace(raw, @"//.*$", "").Trim().TrimEnd(',').Trim();
                    var mm = Regex.Match(line, @"^(JOB_\w+)\s*(?:=\s*(.+))?$");
                    if (!mm.Success) continue;
                    if (mm.Groups[2].Success)
                    {
                        string e = mm.Groups[2].Value.Trim();
                        int n;
                        if (Regex.IsMatch(e, @"^-?\d+$")) cur = int.Parse(e);
                        else if (e.StartsWith("0x") && int.TryParse(e.Substring(2),
                                 System.Globalization.NumberStyles.HexNumber, null, out n)) cur = n;
                        else if (val.TryGetValue(e, out n)) cur = n;
                        else continue;
                    }
                    val[mm.Groups[1].Value] = cur;
                    cur++;
                }

                string sc = File.ReadAllText(cst);
                var job = new Dictionary<int, string>();
                foreach (Match mm in Regex.Matches(sc, @"export_constant2\(\s*""(Job_[A-Za-z_0-9]+)""\s*,\s*(JOB_\w+)\s*\)"))
                {
                    int v;
                    if (val.TryGetValue(mm.Groups[2].Value, out v) && !job.ContainsKey(v))
                        job[v] = mm.Groups[1].Value;
                }
                foreach (Match mm in Regex.Matches(sc, @"export_constant\(\s*(JOB_\w+)\s*\)"))
                {
                    int v;
                    if (val.TryGetValue(mm.Groups[1].Value, out v) && !job.ContainsKey(v))
                        job[v] = JobName(mm.Groups[1].Value);
                }
                _job = job;
            }
            catch { /* 못 읽으면 직업 조건만 TODO 로 남는다 */ }
        }

        /// <summary>JOB_HIGH_WIZARD → Job_High_Wizard (기존 DB 표기와 같다).</summary>
        private static string JobName(string sym)
        {
            var parts = sym.Substring(4).Split('_');
            var sb = new StringBuilder("Job");
            foreach (string p in parts)
            {
                if (p.Length == 0) continue;
                sb.Append('_').Append(char.ToUpperInvariant(p[0]))
                  .Append(p.Substring(1).ToLowerInvariant());
            }
            return sb.ToString();
        }

        /// <summary>종족 인덱스 → RC_ 상수. 9999 는 전 종족을 뜻한다.</summary>
        private static string? RaceOf(string arg)
        {
            int n;
            if (!int.TryParse(arg.Trim(), out n)) return null;
            if (n == 9999) return "RC_All";
            return (n >= 0 && n < Race.Length) ? Race[n] : null;
        }

        /// <summary>괄호 짝이 맞는지.</summary>
        private static bool Balanced(string s)
        {
            int d = 0;
            foreach (char c in s)
            {
                if (c == '(') d++;
                else if (c == ')') { d--; if (d < 0) return false; }
            }
            return d == 0;
        }

        /// <summary>
        /// 괄호 밖에 있는 마지막 연산자에서 자른다.
        /// "15 + (temp4 * 7)" → ("15", "+", "(temp4 * 7)")
        /// </summary>
        private static Tuple<string, string, string>? SplitTop(string expr, string ops)
        {
            int d = 0;
            for (int i = expr.Length - 1; i > 0; i--)
            {
                char c = expr[i];
                if (c == ')') d++;
                else if (c == '(') d--;
                else if (d == 0 && ops.IndexOf(c) >= 0)
                {
                    // 단항 부호는 건너뛴다
                    char prev = expr[i - 1];
                    if (prev == '*' || prev == '/' || prev == '+' || prev == '-') continue;
                    return Tuple.Create(expr.Substring(0, i).Trim(),
                                        c.ToString(),
                                        expr.Substring(i + 1).Trim());
                }
            }
            return null;
        }

        /// <summary>
        /// lua 비교식 → rAthena 조건식.
        /// rAthena 는 >= 로 쓰는 게 관례라(8,796 vs 249) &gt; 는 +1 해서 &gt;= 로 바꾼다.
        /// 변수의 정체를 모르면 null 을 돌려 통째로 포기한다.
        /// </summary>
        private string? CondExpr(string expr, Dictionary<string, string> vars)
        {
            expr = expr.Trim();

            // "A or B or C" / "A and B" 는 각 항을 따로 옮긴 뒤 || && 로 잇는다.
            var or = SplitLogic(expr, " or ");
            if (or != null) return JoinLogic(or, "||", vars);
            var and = SplitLogic(expr, " and ");
            if (and != null) return JoinLogic(and, "&&", vars);

            // 직업 비교.
            //   GetPureJob() == N → BaseClass == Job_X   (1차 직업)
            //   get(19)     == N → Class     == Job_X   (지금 직업 그대로)
            // rAthena 관례는 BaseClass 248 / BaseJob 347 / Class 62 회다.
            var mj = Regex.Match(expr, @"^(GetPureJob\s*\(\s*\)|get\s*\(\s*19\s*\))\s*(==|~=)\s*(\d+)$");
            if (mj.Success)
            {
                if (_job.Count == 0) return null;
                string jn;
                if (!_job.TryGetValue(int.Parse(mj.Groups[3].Value), out jn)) return null;
                string lhs = mj.Groups[1].Value.StartsWith("GetPureJob") ? "BaseClass" : "Class";
                string jop = mj.Groups[2].Value == "~=" ? "!=" : "==";
                return lhs + jop + jn;
            }

            var m = Regex.Match(expr, @"^(.+?)\s*(>=|<=|==|~=|>|<)\s*(.+)$");
            if (!m.Success) return null;

            string? l = ValueExpr(m.Groups[1].Value, vars);
            string? r = ValueExpr(m.Groups[3].Value, vars);
            if (l == null || r == null) return null;

            // 무기 종류 비교면 우변 숫자를 W_ 상수로 바꾼다. 숫자만 남으면 못 읽는다.
            if (l.Contains("ITEMINFO_VIEW"))
            {
                string? wn = Lookup(WeaponName, r);
                if (wn == null) return null;
                r = wn;
            }

            string op = m.Groups[2].Value;
            int n;
            if (op == ">" && int.TryParse(r, out n)) { op = ">="; r = (n + 1).ToString(); }
            else if (op == "<" && int.TryParse(r, out n)) { op = "<="; r = (n - 1).ToString(); }
            else if (op == "~=") op = "!=";

            // 인챈트 등급은 상수로 쓴다.
            //   getenchantgrade()>=1  →  getenchantgrade()>=ENCHANTGRADE_D
            // 기존 DB 의 등급 비교 2,635건이 전부 상수고 숫자로 쓴 건 하나도 없다.
            //
            // 반드시 부등호를 >= 로 맞춘 다음에 바꿔야 한다. 먼저 상수로 만들면
            // 우변이 숫자가 아니게 되어 "temp > 1" 이 ">= 2" 로 안 바뀌고
            // "> ENCHANTGRADE_D" 로 남는다. 그러면 한 등급씩 밀린다.
            if (l.Contains("getenchantgrade"))
            {
                int g;
                if (int.TryParse(r, out g) && g >= 1 && g <= 4)
                    r = "ENCHANTGRADE_" + "DCBA"[g - 1];
            }

            return l + op + r;
        }

        /// <summary>괄호 밖에서 or / and 로 자른다. 없으면 null.</summary>
        private static List<string>? SplitLogic(string expr, string kw)
        {
            var outp = new List<string>();
            int d = 0, last = 0;
            for (int i = 0; i + kw.Length <= expr.Length; i++)
            {
                char c = expr[i];
                if (c == '(') d++;
                else if (c == ')') d--;
                else if (d == 0 && string.CompareOrdinal(expr, i, kw, 0, kw.Length) == 0)
                {
                    outp.Add(expr.Substring(last, i - last).Trim());
                    i += kw.Length - 1;
                    last = i + 1;
                }
            }
            if (outp.Count == 0) return null;
            outp.Add(expr.Substring(last).Trim());
            return outp;
        }

        private string? JoinLogic(List<string> parts, string op, Dictionary<string, string> vars)
        {
            var got = new List<string>();
            foreach (string p in parts)
            {
                string? c = CondExpr(p, vars);
                if (c == null) return null;      // 하나라도 못 옮기면 통째로 포기
                got.Add(c);
            }
            return string.Join(" " + op + " ", got);
        }

        /// <summary>연산이 섞인 식은 괄호로 감싸 우선순위 사고를 막는다.</summary>
        private static string Wrap(string e) =>
            Regex.IsMatch(e, @"[*/+\-]") && !Regex.IsMatch(e, @"^-?\d+$") && !e.StartsWith("(")
                ? "(" + e + ")" : e;
    }
}
