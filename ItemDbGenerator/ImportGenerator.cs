using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    public sealed class ImportOptions
    {
        public string RathenaRoot = "";
        public string LuaPath = "";        // itemInfo_true.lub  (필수)
        public string EquipPropPath = "";  // equipmentproperties.lub
        public string NameTblPath = "";    // itemdbnametbl.lub
        public string MoveInfoPath = "";   // itemmoveinfov5.txt
        public string SlotCntPath = "";    // itemslotcounttable.txt
        public string PackagePath = "";    // probabilityinfo/packageitem.lub (상자 구성표)
        public string ReformPath = "";     // itemreform/itemreformsystem.lub (조율 도구 목록)
        public string SkillDescPath = ""; // skillinfoz/skilldescript.lub (한글 스킬명)
        public string GrfPath = "";        // 지정 시 위 넷을 여기서 찾는다
        public bool DoCombos = true;
        public string ApiKey = "";      // divine-pride (선택). 비면 API 를 안 쓴다.
        public bool UseApi;             // lua 로 판별 못한 것만 조회
        public bool Backup = true;
        public bool DryRun = true;
    }

    public sealed class ImportResult
    {
        public readonly List<string> Log = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly Dictionary<string, string> Written = new Dictionary<string, string>();
        public bool Failed;
        /// <summary>
        /// 한 줄 생길 때마다 부를 곳. 화면이 실행 중에 로그를 흘려보내려면
        /// 단계가 끝나기를 기다리면 안 된다. UnifiedRunner 가 여기에
        /// 자기 로그로 넘기는 함수를 꽂아 둔다.
        /// </summary>
        public Action<string>? Live;

        public void L(string s) { Log.Add(s); Live?.Invoke(s); }
        public void W(string s) { Warnings.Add(s); Log.Add("  [주의] " + s); }
    }

    /// <summary>
    /// itemInfo 에는 있는데 서버 item_db 에 없는 아이템을 전부 추가한다.
    ///
    /// 근거가 확실한 것만 바로 쓸 수 있게 넣고, Type 을 알 수 없는 것은 버리지 않고
    /// '#' 로 주석 처리해 둔다. 이름·무게·설명·거래제한은 채워두므로 나중에
    /// Type 한 줄만 정하고 '#' 를 지우면 된다.
    ///
    /// 기존 항목은 절대 건드리지 않는다. 파일 끝에 추가만 한다.
    /// </summary>
    public sealed class ImportGenerator
    {
        private static readonly Regex ReColorless = new Regex(@"\^[0-9a-fA-F]{6}", RegexOptions.Compiled);

        private const char NL = (char)10;
        private const string LVL_PAT = @"요구\s*레벨\s*:\s*(\d+)";
        private const string WLV_PAT = @"무기\s*레벨\s*:\s*(\d+)";
        private const string FIELD_PAT = @"(계열|위치|무게|요구\s*레벨|장착|방어|공격|무기\s*레벨)\s*:";
        private const string ONLY_DASH = @"^[\s\-]+$";
        private const string EFFECT_PAT = @"[+\-]\s*\d|\d\s*%|\d+\s*(분|초)간|회복|증가|감소|부여|상태|확률";
        private readonly ImportOptions _o;

        /// <summary>
        /// 리폼(조율) 도구의 AegisName 들. itemreformsystem.lub 의 ReformItemList 키.
        ///
        /// 이런 아이템의 설명문은 "+10 이상 제련된 잠식된 도끼에 사용 가능하다" 처럼
        /// 재료 조건을 적는데, 그건 Script 로 옮길 성질이 아니라 item_reform.yml
        /// 소관이다. 그대로 두면 구현 다 해놓고도 TODO 가 27건 남는다.
        /// </summary>
        private readonly HashSet<string> _reformTools =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// manual_scripts.txt — 어떤 자료에도 없어서 손으로 적어둔 스크립트.
        /// 아이템ID → (Type 또는 "", 스크립트 줄들)
        /// </summary>
        private readonly Dictionary<int, KeyValuePair<string, List<string>>> _manual =
            new Dictionary<int, KeyValuePair<string, List<string>>>();

        private void LoadManual()
        {
            string p = DataFile.Path("manual_scripts.txt");
            if (!File.Exists(p)) return;
            foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var f = raw.Split('\t');
                if (f.Length < 3) continue;
                int id;
                if (!int.TryParse(f[0].Trim(), out id)) continue;
                string ty = f[1].Trim();
                if (ty == "-") ty = "";
                string body = string.Join("\t", f.Skip(2)).Trim();
                if (body.Length == 0) continue;

                KeyValuePair<string, List<string>> cur;
                if (_manual.TryGetValue(id, out cur)) cur.Value.Add(body);
                else _manual[id] = new KeyValuePair<string, List<string>>(
                        ty, new List<string> { body });
            }
            if (_manual.Count > 0) _r.L($"      수동 스크립트 {_manual.Count}건");
        }

        /// <summary>packageitem.lub 구성표. 상자ID → 구성품.</summary>
        private Dictionary<int, List<PackageEntry>> _pkg = new Dictionary<int, List<PackageEntry>>();

        /// <summary>이번 실행에서 만든 상자 그룹. 그룹명 → 상자 아이템 ID.</summary>
        private readonly SortedDictionary<string, int> _newGroups = new SortedDictionary<string, int>();
        private readonly ImportResult _r = new ImportResult();
        private EffectRules _eff = new EffectRules();
        private int _autoScript;
        private int _descFill;

        public ImportGenerator(ImportOptions o) { _o = o; }

        public static string? Validate(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return "rAthena 폴더가 존재하지 않습니다.";
            if (!File.Exists(Path.Combine(root, "db", "re", "item_db_etc.yml"))) return "db/re/item_db_etc.yml 이 없습니다.";
            return null;
        }

        /// <summary>한 줄 생길 때마다 부를 곳. 화면이 실행 중에 로그를 보여주려고 쓴다.</summary>
        public Action<string>? Live { get => _r.Live; set => _r.Live = value; }

        public ImportResult Run()
        {
            try { return RunCore(); }
            catch (Exception ex)
            {
                _r.Failed = true;
                _r.L(""); _r.L("!!! 예외: " + ex.Message); _r.L(ex.StackTrace ?? "");
                return _r;
            }
        }

        private ImportResult RunCore()
        {
            _r.L("=== Item DB Generator ===");
            _r.L("rAthena : " + _o.RathenaRoot);
            _r.L(_o.DryRun ? "모드    : 미리보기" : "모드    : 적용");
            _r.L("");

            if (!string.IsNullOrWhiteSpace(_o.GrfPath)) PullFromGrf();
            if (!File.Exists(_o.LuaPath)) { _r.Failed = true; _r.L("!!! itemInfo 를 찾지 못했습니다."); return _r; }

            // 이 저장소 서버가 아는 직업 이름을 먼저 읽는다. 모르는 이름을
            // Jobs 에 적으면 itemdb.cpp 가 전 직업으로 열어버린다.
            EquipFields.LoadKnownJobs(_o.RathenaRoot);
            JobTiers.Load(_o.RathenaRoot);   // Classes 를 map.hpp 에서 유도하려면 필요하다
            if (EquipFields.KnownJobs.Count > 0)
                _r.L($"      서버가 아는 직업 {EquipFields.KnownJobs.Count}종 "
                     + (EquipFields.KnownJobs.Contains("DRUID") ? "(드루이드 있음)" : "(드루이드 없음)"));

            _r.L("[1/5] 클라이언트 자료 읽는 중...");
            var lua = LuaItemInfo.Parse(_o.LuaPath);
            _r.L($"      itemInfo {lua.Count:N0}건");

            EquipProperties? prop = null;
            if (File.Exists(_o.EquipPropPath))
            {
                var skills = EquipProperties.LoadSkillNames(Path.Combine(_o.RathenaRoot, "db", "re", "skill_db.yml"));
                prop = EquipProperties.Parse(_o.EquipPropPath, skills);
                prop.LoadJobNames(_o.RathenaRoot);
                _r.L($"      효과표 {prop.Count:N0}건 / 세트효과 {prop.Combos.Count:N0}건");
            }
            else _r.W("equipmentproperties 가 없어 Type·효과 자동생성을 못 합니다.");

            // 상자 구성표. 없으면 상자를 만들되 그룹은 TODO 로 남긴다.
            if (File.Exists(_o.PackagePath))
            {
                _pkg = PackageItem.Parse(_o.PackagePath);
                _r.L($"      상자 구성표 {_pkg.Count:N0}건");
            }
            else _r.W("packageitem 이 없어 상자 구성품을 만들지 못합니다.");

            // 조율 도구 목록. 이 아이템들은 효과가 item_reform.yml 에 있다.
            if (File.Exists(_o.ReformPath))
            {
                string rf = LuaItemInfo.ReadSource(_o.ReformPath);
                int at = rf.IndexOf("ReformItemList", StringComparison.Ordinal);
                if (at > 0)
                    foreach (Match m in Regex.Matches(rf.Substring(at), @"\[""([^""]+)""\]\s*=\s*\{"))
                        _reformTools.Add(m.Groups[1].Value);
                _r.L($"      조율 도구 {_reformTools.Count:N0}개");
            }

            var name2id = new Dictionary<string, int>(StringComparer.Ordinal);
            var id2name = new Dictionary<int, string>();
            if (File.Exists(_o.NameTblPath))
            {
                string nt = LuaItemInfo.ReadSource(_o.NameTblPath);

                // itemdbnametbl 은 키 형식이 두 가지다.
                //   Thanos_TSword_AD = 600016        보통은 이렇게 맨 이름
                //   ["26_5_Circlet_AT"] = 401340     숫자로 시작하면 Lua 식별자가
                //                                    못 되어서 대괄호+따옴표로 감싼다
                // 예전 정규식 ([^\s=,{}]+) 은 대괄호와 따옴표를 이름에 포함시켜서
                // 키가 ["26_5_Circlet_AT"] 로 들어갔다. 그래서 그 22개 아이템이
                // 이름을 못 찾고 aegis_401340 같은 대체 이름으로 떨어졌다.
                foreach (Match m in Regex.Matches(nt,
                             @"(?m)^\s*(?:\[""([^""]+)""\]|([^\s=\[\]]+))\s*=\s*(\d+)\s*,?\s*$"))
                {
                    string key = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    int id = int.Parse(m.Groups[3].Value);
                    name2id[key] = id;
                    if (!id2name.ContainsKey(id)) id2name[id] = key;
                }
                _r.L($"      이름표 {id2name.Count:N0}건");
            }

            ItemMoveInfo? move = File.Exists(_o.MoveInfoPath) ? ItemMoveInfo.Parse(_o.MoveInfoPath) : null;
            if (move != null) _r.L($"      거래제한 {move.Count:N0}건");

            var slots = new Dictionary<int, int>();
            if (File.Exists(_o.SlotCntPath))
            {
                foreach (string line in File.ReadAllLines(_o.SlotCntPath, LuaItemInfo.Cp949))
                {
                    var p = line.Split('#');
                    int a, b;
                    if (p.Length >= 2 && int.TryParse(p[0].Trim(), out a) && int.TryParse(p[1].Trim(), out b) && b > 0)
                        slots[a] = b;
                }
                _r.L($"      슬롯표 {slots.Count:N0}건");
            }

            _eff = EffectRules.Load(EffectRules.DefaultPath, _r.Warnings);
            LoadSkillKorean();
            LoadManual();
            if (_eff.Count > 0) _r.L($"      효과규칙 {_eff.Count}개");

            _r.L("[2/5] 서버 item_db 읽는 중...");
            string dbRe = Path.Combine(_o.RathenaRoot, "db", "re");
            var files = new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" };
            var dbs = new Dictionary<string, YamlBlockDb>();
            var known = new HashSet<int>();
            var aegisTaken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var id2aegis = new Dictionary<int, string>();

            foreach (string f in files)
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                var db = YamlBlockDb.LoadItemDb(p);
                dbs[f] = db;
                foreach (string k in db.Keys)
                {
                    int id;
                    if (int.TryParse(k, out id)) known.Add(id);
                    string? a = db.GetField(k, "AegisName");
                    if (!string.IsNullOrEmpty(a))
                    {
                        aegisTaken.Add(a!);
                        if (int.TryParse(k, out id)) id2aegis[id] = a!;
                    }
                }
            }
            string extra = Path.Combine(dbRe, "item_db.yml");
            if (File.Exists(extra))
                foreach (Match m in Regex.Matches(DbText.Read(extra), @"^  - Id: (\d+)", RegexOptions.Multiline))
                    known.Add(int.Parse(m.Groups[1].Value));

            _r.L($"      서버 아이템 {known.Count:N0}건");

            var missing = lua.Values.Where(x => !known.Contains(x.Id)).OrderBy(x => x.Id).ToList();
            _r.L($"      → 서버에 없는 아이템 {missing.Count:N0}건");

            _r.L("[3/5] 아이템 생성...");
            var live = new Dictionary<string, StringBuilder>();
            var dead = new Dictionary<string, StringBuilder>();
            foreach (string f in files) { live[f] = new StringBuilder(); dead[f] = new StringBuilder(); }

            int okCount = 0, commented = 0;
            var byReason = new SortedDictionary<string, int>();

            // lua 로 판별 못한 것만 외부 조회한다. 어디까지나 보조 수단이라
            // 실패해도 그냥 주석 처리로 넘어간다.
            // API 키가 없어도 만든다. 캐시를 읽는 데는 키가 필요없기 때문이다.
            //
            // 예전에는 키가 없으면 통째로 껐는데, 그러면 이미 받아둔 캐시까지
            // 못 쓰게 된다. 실제로 캐시에 232건이 있는데도 키를 안 준 실행에서
            // 그 232개가 전부 "근거 없음" 으로 주석 처리됐고, 그걸 참조하던
            // 아이템그룹·리폼 48건이 서버에서 "Unknown Item" 을 냈다.
            // 네트워크 조회는 DivinePride.Get 안에서 키가 없으면 알아서 건너뛴다.
            DivinePride? dp = null;
            if (_o.UseApi)
            {
                string cache = DataFile.Path("divinepride_cache.txt");
                dp = new DivinePride(_o.ApiKey.Trim(), cache);
                _r.L(_o.ApiKey.Trim().Length > 0
                     ? "      divine-pride 보조조회 켜짐"
                     : "      divine-pride 캐시만 사용 (API 키 없음 — 새 아이템은 조회 못 함)");
            }

            foreach (var it in missing)
            {
                string? pType = prop?.TypeOf(it.Id);
                bool pet = prop != null && prop.Mentions(it.Id, "GetPetRelationship");
                var kind = ItemClassifier.Classify(it, pType, pet);

                // packageitem 에 구성품이 등록돼 있으면 상자로 확정한다.
                //
                // ItemClassifier.IsContainer 는 설명문 문구만 본다
                // ("…들어 있는 상자", "무게:" 두 번 등). 그 문구가 없는 상자가
                // 실제로 88개 있었고, 전부 여는 코드(getgroupitem) 없이 나가서
                // 까도 아무것도 안 나오는 빈 상자가 됐다.
                // 구성품이 등록돼 있다는 건 설명문 추측보다 확실한 근거다.
                if (!kind.IsContainer && _pkg.ContainsKey(it.Id) && _pkg[it.Id].Count > 0
                    && kind.Type != "Card" && kind.File != "item_db_equip.yml")
                {
                    kind.IsContainer = true;
                    kind.Reason = "packageitem 에 구성품 있음 → 상자";
                    if (kind.Type != "Cash" && kind.Type != "DelayConsume")
                    {
                        kind.Type = "Usable";
                        kind.File = "item_db_usable.yml";
                    }
                    kind.Confident = true;
                }

                // 외부 조회가 필요한 경우
                //   (1) lua 로 종류를 아예 판별 못 했을 때
                //   (2) 장비인데 설명문에 "위치 :" 가 없어 부위를 못 뽑았을 때
                bool needLoc = (kind.Type == "Armor" || kind.Type == "Weapon" || kind.Type == "ShadowGear")
                               && ItemClassifier.Locations(it.DescJoined, it.Costume).Count == 0
                               && kind.Type != "Weapon";
                DpItem? dpi = null;
                // 상자는 Cash 냐 Usable 이냐를 설명문으로 못 가른다. API 에 물어본다.
                if ((!kind.Confident || needLoc || kind.IsContainer) && dp != null && !dp.GaveUp)
                {
                    // 키가 있으면 캐시에 없는 것마다 실제로 네트워크를 탄다.
                    // 순정 rathena 는 400건이 넘어서 10분 넘게 걸리는데, 그동안
                    // 로그가 한 줄도 안 나오면 멈춘 줄로 보인다. 25건마다 남긴다.
                    int before = dp.Hits + dp.Misses;
                    dpi = dp.Get(it.Id);
                    if (dp.Hits + dp.Misses != before && (dp.Hits + dp.Misses) % 25 == 0)
                        _r.L($"      divine-pride 조회 {dp.Hits + dp.Misses}건"
                             + $" (캐시 {dp.FromCache} / 실패 {dp.Errors})");
                }
                // divine-pride 가 subType 을 Regeneration 으로 주면 회복 아이템이다.
                // 상자는 제외한다. "회복제 50개가 들어있는 상자" 도 Regeneration 으로 올 수 있다.
                if (!kind.IsContainer && dpi != null
                    && dpi.SubTypeName == "Regeneration"
                    && (kind.Type == "Usable" || kind.Type == "Etc"))
                {
                    kind.Type = "Healing";
                    kind.File = "item_db_usable.yml";
                    kind.Confident = true;
                    kind.Reason = "divine-pride:Regeneration → Healing";
                }

                if (kind.IsContainer && dpi != null)
                {
                    string? ct = DivinePride.MapType(dpi.TypeId);
                    if (ct == "Cash" || ct == "Usable" || ct == "Etc")
                    {
                        kind.Type = ct;
                        kind.File = ct == "Etc" ? "item_db_etc.yml" : "item_db_usable.yml";
                        kind.Reason = "상자/패키지 · divine-pride:" + ct;
                    }
                }
                if (!kind.Confident && dpi != null)
                {
                    string? t = DivinePride.MapType(dpi.TypeId);
                    if (t != null)
                    {
                        kind.Type = t;
                        kind.Confident = true;
                        kind.Reason = "divine-pride:" + dpi!.TypeId;
                        kind.File = (t == "Weapon" || t == "Armor" || t == "ShadowGear" || t == "Ammo")
                                    ? "item_db_equip.yml"
                                    : (t == "Usable" || t == "Cash") ? "item_db_usable.yml"
                                    : "item_db_etc.yml";
                    }
                }
                // 부위를 끝내 못 구한 장비는 장비로 넣으면 안 된다.
                // rAthena 가 "no equip location" 으로 IT_ETC 강등시키면서
                // ArmorLevel 까지 연쇄로 경고를 뱉는다. 애초에 Etc 로 넣는다.
                if (kind.Type == "Armor" || kind.Type == "ShadowGear")
                {
                    var chk = ItemClassifier.Locations(it.DescJoined, it.Costume);
                    if (chk.Count == 0 && (dpi == null || dpi.Loca <= 0 ||
                                           DivinePride.Locations(dpi.Loca).Count == 0))
                    {
                        kind.Type = "Etc";
                        kind.SubType = "";
                        kind.File = "item_db_etc.yml";
                        kind.Reason = "장착 부위 불명 → Etc";
                    }
                }

                byReason[kind.Reason] = byReason.TryGetValue(kind.Reason, out int c) ? c + 1 : 1;

                string aegis;
                string? nm;
                if (id2name.TryGetValue(it.Id, out nm) && Regex.IsMatch(nm, @"^[A-Za-z0-9_]+$") && aegisTaken.Add(nm))
                    aegis = nm;
                else if (dpi != null && Regex.IsMatch(dpi.AegisName, @"^[A-Za-z0-9_]+$") && aegisTaken.Add(dpi.AegisName))
                    aegis = dpi.AegisName;
                else
                {
                    aegis = "aegis_" + it.Id;
                    aegisTaken.Add(aegis);
                }
                id2aegis[it.Id] = aegis;

                // 만들어진 블록의 Script 부분을 rAthena 관례에 맞춘다
                // (if 블록 들여쓰기, getrefine() 을 .@r 로)
                string block = ScriptStyle.FormatBlock(
                                   BuildItem(it, kind, aegis, move, slots, prop, dpi));
                if (kind.Confident) { live[kind.File].Append(block); okCount++; }
                else
                {
                    dead[kind.File].Append("  # TODO ").Append(kind.Reason)
                        .Append(". Type 을 정하고 '#' 를 지우면 된다\n");
                    dead[kind.File].Append(Comment(block));
                    commented++;
                }
            }

            if (dp != null)
            {
                dp.Save();
                _r.L($"      API 조회  성공 {dp.Hits} / 정보없음 {dp.Misses} / 실패 {dp.Errors} / 캐시 {dp.FromCache}");
                if (dp.GaveUp) _r.W("API 연속 실패로 조회를 중단했습니다 (키 만료·차단 가능). 나머지는 주석 처리됩니다.");
            }
            _r.L($"      활성 {okCount} / 주석 {commented}" +
                 (_autoScript > 0 ? $" / Script 자동생성 {_autoScript}" : "") +
                 (_materialScript > 0 ? $" / 재료라 Script 제외 {_materialScript}" : "") +
                 (_descFill > 0 ? $" / 설명문 보완 {_descFill}" : ""));
            foreach (var kv in byReason) _r.L($"        {kv.Key,-40} {kv.Value}");

            foreach (string f in files)
            {
                if (!dbs.ContainsKey(f)) continue;
                if (live[f].Length == 0 && dead[f].Length == 0) continue;
                string p = Path.Combine(dbRe, f);
                string text = DbText.Read(p).Replace("\r\n", "\n");
                text = StripDeadTail(text);
                if (!text.EndsWith("\n")) text += "\n";
                var sb = new StringBuilder(text).Append(live[f]);
                if (dead[f].Length > 0)
                {
                    sb.Append('\n');
                    sb.Append("# ───────────────────────────────────────────────────────────\n");
                    sb.Append("# 아래는 클라이언트에 Type 근거가 없어 주석 처리한 아이템이다.\n");
                    sb.Append("# Type 을 정하고 각 줄 앞의 '#' 를 지우면 그대로 쓸 수 있다.\n");
                    sb.Append("# ───────────────────────────────────────────────────────────\n");
                    sb.Append(dead[f]);
                }
                _r.Written[p] = sb.ToString();
            }

            WriteGroups(dbRe, id2aegis);

            if (_o.DoCombos && prop != null) WriteCombos(prop, id2aegis, dbRe, lua, missing);

            _r.L("[5/5] 저장");
            if (_r.Written.Count == 0) { _r.L("      변경사항 없음."); return _r; }
            if (_o.DryRun) { _r.L("      미리보기 - 저장하지 않았습니다."); return _r; }

            foreach (var kv in _r.Written)
            {
                if (_o.Backup && File.Exists(kv.Key))
                {
                    string bak = kv.Key + ".bak";
                    for (int i = 1; File.Exists(bak); i++) bak = kv.Key + ".bak" + i;
                    File.Copy(kv.Key, bak);
                }
                DbText.Write(kv.Key, kv.Value);
                _r.L("      저장: " + Path.GetFileName(kv.Key));
            }
            return _r;
        }

        /// <summary>
        /// packageitem.lub 구성표 → item_group_db.yml 그룹 본문.
        ///
        ///   id → Item(AegisName),  group → SubGroup,  prob → Rate
        ///   name 끝의 "N개" → Amount
        ///
        /// group 0 은 확정 지급이다. rAthena 는 SubGroup 0 + Algorithm: All 로 쓴다.
        /// 서버에 이미 있는 상자로 대조해 1,659/1,669 가 이 형태였고,
        /// 수량도 name 의 "N개" 와 4,100/4,126 (99.4%) 일치했다.
        /// </summary>
        private string? BuildGroup(string gKey, int boxId, Dictionary<int, string> id2aegis)
        {
            List<PackageEntry>? entries;
            if (!_pkg.TryGetValue(boxId, out entries) || entries.Count == 0) return null;

            var bySub = new SortedDictionary<int, List<string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int unresolved = 0;

            foreach (var e in entries)
            {
                string? aeg;
                if (!id2aegis.TryGetValue(e.Id, out aeg) || string.IsNullOrEmpty(aeg))
                {
                    unresolved++;
                    continue;
                }
                if (!seen.Add(e.Group + "/" + aeg)) continue;

                int amount = 1;
                var ma = Regex.Match(e.Name ?? "", @"\s(\d+)\s*개\s*$");
                if (ma.Success) int.TryParse(ma.Groups[1].Value, out amount);

                var row = new StringBuilder();
                row.Append("            Item: ").Append(aeg).Append(NL);
                if (amount > 1) row.Append("            Amount: ").Append(amount).Append(NL);
                // 확정 지급(SubGroup 0)은 Rate 를 보지 않는다.
                if (e.Group > 0) row.Append("            Rate: ").Append(e.Prob > 0 ? e.Prob : 100).Append(NL);

                List<string>? l;
                if (!bySub.TryGetValue(e.Group, out l)) bySub[e.Group] = l = new List<string>();
                l.Add(row.ToString());
            }

            if (bySub.Count == 0)
            {
                _r.W($"상자 {boxId}: 구성품 {entries.Count}종을 모두 못 찾아 그룹을 만들지 못했습니다.");
                return null;
            }
            if (unresolved > 0)
                _r.W($"상자 {boxId}: 구성품 {unresolved}종이 DB 에 없어 제외했습니다.");

            var sbg = new StringBuilder();
            sbg.Append("  - Group: ").Append(gKey).Append(NL);
            sbg.Append("    SubGroups:").Append(NL);
            foreach (var kv in bySub)
            {
                sbg.Append("      - SubGroup: ").Append(kv.Key).Append(NL);
                if (kv.Key == 0) sbg.Append("        Algorithm: All").Append(NL);
                sbg.Append("        List:").Append(NL);
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    sbg.Append("          - Index: ").Append(i).Append(NL);
                    sbg.Append(kv.Value[i]);
                }
            }
            return sbg.ToString();
        }

        /// <summary>새로 만든 상자 그룹을 item_group_db.yml 끝에 붙인다. 기존 것은 건드리지 않는다.</summary>
        private void WriteGroups(string dbRe, Dictionary<int, string> id2aegis)
        {
            if (_newGroups.Count == 0) return;
            string p = Path.Combine(dbRe, "item_group_db.yml");
            if (!File.Exists(p)) { _r.W("item_group_db.yml 이 없어 상자 그룹을 넣지 못했습니다."); return; }

            string text = DbText.Read(p).Replace("\r\n", "\n");
            var add = new StringBuilder();
            int made = 0, skipped = 0, failed = 0;
            foreach (var kv in _newGroups)
            {
                // 같은 이름이 이미 있으면 손대지 않는다.
                if (Regex.IsMatch(text, @"(?m)^  - Group: " + Regex.Escape(kv.Key) + @"\s*$")) { skipped++; continue; }
                string? body = BuildGroup(kv.Key, kv.Value, id2aegis);
                if (body == null) { failed++; continue; }
                add.Append(body);
                made++;
            }
            _r.L($"      상자 그룹 {made}개 추가" +
                 (skipped > 0 ? $" / 이미 있음 {skipped}" : "") +
                 (failed > 0 ? $" / 실패 {failed}" : ""));
            if (add.Length == 0) return;
            if (!text.EndsWith("\n")) text += "\n";
            _r.Written[p] = text + add.ToString();
        }

        /// <summary>
        /// 한글 스킬 이름 → rAthena 스킬 이름 표를 만들어 EffectRules 에 넘긴다.
        ///
        /// 클라이언트 skilldescript 는
        ///   [SKID.IG_SHIELD_SLAM] = { "쉴드 슬램(Shield Slam)", ... }
        /// 형태다. 키가 곧 rAthena 이름이고 첫 문자열이 한글 이름이다.
        ///
        /// 표는 전부 넘기고, 서버에 있는 이름 목록을 따로 준다.
        /// 서버에 없는 스킬은 EffectRules 가 주석으로 내보낸다.
        /// 없는 이름을 그냥 쓰면 아이템 DB 파일 전체가 로드에 실패한다.
        /// </summary>
        private void LoadSkillKorean()
        {
            if (!File.Exists(_o.SkillDescPath)) return;

            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string sp = Path.Combine(_o.RathenaRoot, "db", "re", "skill_db.yml");
            if (File.Exists(sp))
                foreach (Match m in Regex.Matches(File.ReadAllText(sp, LuaItemInfo.Cp949),
                             @"(?m)^\s*Name: (\S+)\s*$"))
                    have.Add(m.Groups[1].Value);
            if (have.Count == 0) return;

            string t = LuaItemInfo.ReadSource(_o.SkillDescPath);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            int skipped = 0;
            foreach (Match m in Regex.Matches(t, @"\[SKID\.(\w+)\]\s*=\s*\{\s*""([^""]*)"))
            {
                string aegis = m.Groups[1].Value;
                if (!have.Contains(aegis)) skipped++;

                // "쉴드 슬램(Shield Slam)" → "쉴드 슬램"
                string kor = Regex.Replace(m.Groups[2].Value, @"\s*\([^()]*\)\s*$", "").Trim();
                kor = ReColorless.Replace(kor, "").Trim();
                if (kor.Length == 0) continue;

                // 별칭도 같이 등록한다.
                //   "제0격 : 파천격"  → "파천격" 으로도 찾을 수 있게
                //   "서번트 웨폰-클리브" → 공백 뗀 형태로도
                var keys = new List<string> { kor };
                int colon = kor.IndexOf(" : ", StringComparison.Ordinal);
                if (colon > 0) keys.Add(kor.Substring(colon + 3).Trim());
                foreach (string k0 in keys.ToList())
                {
                    string sq = Regex.Replace(k0, @"\s+", "");
                    if (sq != k0) keys.Add(sq);
                }

                foreach (string k in keys)
                {
                    if (k.Length == 0) continue;
                    // 같은 이름이 둘 이상이면 애매하다. 아예 빼서 오역을 막는다.
                    if (map.ContainsKey(k) && map[k] != aegis) map[k] = "";
                    else map[k] = aegis;
                }
            }
            foreach (string k in map.Where(x => x.Value.Length == 0).Select(x => x.Key).ToList())
                map.Remove(k);

            _eff.SetSkillNames(map, have);
            _r.L($"      한글 스킬명 {map.Count:N0}개" +
                 (skipped > 0 ? $" (그 중 서버에 없는 스킬 {skipped}개 → 주석으로 출력)" : ""));
        }

        /// <summary>
        /// 재료 아이템에는 Script 를 붙이지 않는다.
        ///
        /// Type: Etc 이면서 SubType 이 없으면 장착할 수도 슬롯에 박을 수도 없어서
        /// Script 가 아예 실행되지 않는다. 그런데 설명문에는 효과가 적혀 있다.
        ///   "오토매틱 모듈(거스트 헤일) … 오토매틱 오브(거스트 헤일)의 효능을 부여할 수 있다"
        /// 이건 이 아이템의 효과가 아니라, 이걸 재료로 만들어지는 인챈트 카드의 효과다.
        /// 실제로 그 효과는 314272 오토매틱 오브(Type: Card / SubType: Enchant)에 이미 있다.
        ///
        /// rAthena 원본에는 이런 항목이 0건이라 규칙이 분명하다. 그래서 떼어낸다.
        /// "구현하세요" TODO 도 같이 지운다. 여기에 구현할 게 아니기 때문이다.
        /// </summary>
        /// <summary>설명문의 "방어구 레벨 : N" 을 읽는다. 없으면 1.</summary>
        private static int ArmorLevelOf(string desc)
        {
            var m = Regex.Match(Regex.Replace(desc, @"\^[0-9a-fA-F]{6}", ""),
                                @"방어구\s*레벨\s*:\s*(\d+)");
            int v;
            return m.Success && int.TryParse(m.Groups[1].Value, out v) && v > 0 ? v : 1;
        }

        private string BuildItem(LuaItem it, ItemKind kind, string aegis,
                                 ItemMoveInfo? move, Dictionary<int, int> slots, EquipProperties? prop,
                                 DpItem? dpi)
        {
            string built = AddGradable(BuildItemCore(it, kind, aegis, move, slots, prop, dpi));

            if (!Regex.IsMatch(built, @"(?m)^    Type: Etc\s*$")) return built;
            if (Regex.IsMatch(built, @"(?m)^    SubType:")) return built;
            if (!Regex.IsMatch(built, @"(?m)^    Script:")) return built;

            _materialScript++;
            built = Regex.Replace(built, @"(?m)^    Script: \|
(?:      .*
?)*", "");
            // TODO 블록이 항목 맨 끝이면 마지막 줄에 개행이 없다.
            // 그래서 줄 끝을 "개행 또는 문자열 끝" 으로 받는다.
            built = Regex.Replace(built,
                "(?m)^    # TODO.*(?:\\n|$)(?:^    #   .*(?:\\n|$))*", "");
            return built;
        }

        /// <summary>
        /// 스크립트가 인챈트 등급을 보면 Gradable: true 가 있어야 한다.
        ///
        /// 없으면 그 장비엔 등급 자체가 안 붙는다. getenchantgrade() 는 늘 0 이고
        /// "[D등급] …" 같은 등급별 추가 옵션이 통째로 죽는다. 로딩 에러도 안 난다.
        ///
        /// rAthena 원본을 보면 getenchantgrade() 를 쓰는 장비 712개 중 699개가
        /// Gradable: true 를 갖고 있다. 사실상 규칙이다.
        ///
        /// 넣는 자리는 스키마 순서를 따른다. Refineable 다음, View 앞이다.
        /// </summary>
        private static string AddGradable(string block)
        {
            if (!block.Contains("getenchantgrade")) return block;
            if (Regex.IsMatch(block, @"(?m)^    Gradable:")) return block;

            const string line = "    Gradable: true\n";

            var m = Regex.Match(block, @"(?m)^    Refineable: .*\n");
            if (m.Success) return block.Insert(m.Index + m.Length, line);

            foreach (string f in new[] { "View", "Trade", "Script" })
            {
                m = Regex.Match(block, @"(?m)^    " + f + @":");
                if (m.Success) return block.Insert(m.Index, line);
            }
            return block.TrimEnd('\n') + "\n" + line;
        }

        /// <summary>재료 아이템이라 Script 를 떼어낸 건수.</summary>
        private int _materialScript;

        private string BuildItemCore(LuaItem it, ItemKind kind, string aegis,
                                     ItemMoveInfo? move, Dictionary<int, int> slots, EquipProperties? prop,
                                     DpItem? dpi)
        {
            var sb = new StringBuilder();
            string d = it.DescJoined;

            // manual_scripts.txt 에 적어둔 아이템은 Type 을 덮어쓸 수 있다.
            KeyValuePair<string, List<string>> man;
            bool hasMan = _manual.TryGetValue(it.Id, out man);
            if (hasMan && man.Key.Length > 0)
            {
                kind.Type = man.Key;
                kind.Confident = true;
                kind.Reason = "manual_scripts.txt";
                kind.File = (man.Key == "Usable" || man.Key == "Cash" || man.Key == "Healing"
                             || man.Key == "DelayConsume") ? "item_db_usable.yml"
                          : (man.Key == "Weapon" || man.Key == "Armor" || man.Key == "ShadowGear"
                             || man.Key == "Ammo") ? "item_db_equip.yml"
                          : "item_db_etc.yml";
            }

            sb.Append("  - Id: ").Append(it.Id).Append('\n');
            sb.Append("    AegisName: ").Append(aegis).Append('\n');
            sb.Append("    Name: ").Append(YamlBlockDb.Scalar(it.DisplayName.Length > 0 ? it.DisplayName : aegis)).Append('\n');
            sb.Append("    Type: ").Append(kind.Type).Append('\n');
            if (kind.SubType.Length > 0) sb.Append("    SubType: ").Append(kind.SubType).Append('\n');

            // 상자는 설명문에 무게가 두 번 나온다. 앞엣것은 안에 든 장비 것이고
            // 뒤엣것이 상자 자신이다. API 값이 있으면 그쪽을 더 믿는다.
            int w = Num(d, @"무게\s*:\s*([\d.]+)", 10);
            if (kind.IsContainer)
            {
                var wm = Regex.Matches(d, @"무게\s*:\s*([\d.]+)");
                if (wm.Count > 1)
                {
                    double lastW;
                    if (double.TryParse(wm[wm.Count - 1].Groups[1].Value,
                            System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out lastW))
                        w = (int)System.Math.Round(lastW * 10);
                }
                if (dpi != null) w = (int)System.Math.Round(dpi.Weight * 10);
            }
            if (w > 0) sb.Append("    Weight: ").Append(w).Append('\n');

            // 설명문에 없으면 클라이언트 Stat 배열에서 가져온다.
            int atk = Num(d, @"공격\s*:\s*(\d+)", 1);
            if (atk <= 0 && prop != null) atk = prop.StatOf(it.Id, 2);
            if (kind.Type == "Weapon" && atk > 0) sb.Append("    Attack: ").Append(atk).Append('\n');
            int def = Num(d, @"방어\s*:\s*(\d+)", 1);
            if (def <= 0 && prop != null) def = prop.StatOf(it.Id, 0);
            if (kind.Type == "Armor" && def > 0) sb.Append("    Defense: ").Append(def).Append('\n');

            bool isGear = kind.Type == "Armor" || kind.Type == "Weapon" || kind.Type == "ShadowGear";
            if (isGear)
            {
                var loc = ItemClassifier.Locations(d, it.Costume);
                // 설명문에 부위가 없으면 API 의 LOCA 비트로 채운다
                if (loc.Count == 0 && dpi != null && dpi.Loca > 0)
                    loc = DivinePride.Locations(dpi.Loca);
                if (kind.Type == "Weapon" && loc.Count == 0) loc.Add("Right_Hand");
                if (loc.Count > 0)
                {
                    sb.Append("    Locations:").Append(NL);
                    foreach (string l in loc) sb.Append("      ").Append(l).Append(": true").Append(NL);
                }

                sb.Append(EquipFields.Jobs(d));

                // Jobs 만 적고 Classes 를 빼면 단계 제한이 없어진다. 나이트 워치
                // 관을 그냥 리벨리온이 입게 된다. 이름이 가리키는 직업의 단계를
                // map.hpp 에서 읽어 같이 적는다.
                sb.Append(EquipFields.Classes(d));

                // 악기는 남성, 채찍은 여성 전용이다. 안 적으면 rAthena 가
                // "always male-only / female-only" 로 경고한다 (itemdb.cpp:1259).
                // 악기·채찍만이 아니다. "민스트럴 전용" 반지처럼 방어구도
                // 한쪽 성별만 가리키면 서버가 성별을 둔다.
                string gd = EquipFields.Gender(d, kind.SubType);
                if (gd.Length > 0) sb.Append("    Gender: ").Append(gd).Append(NL);

                int lv = Num(d, LVL_PAT, 1);
                if (lv <= 1 && dpi != null && dpi.RequiredLevel > 1) lv = dpi.RequiredLevel;
                if (lv > 1) sb.Append("    EquipLevelMin: ").Append(lv).Append(NL);

                if (kind.Type == "Weapon")
                {
                    int wl = Num(d, WLV_PAT, 1);
                    if (wl <= 0 && prop != null) wl = prop.StatOf(it.Id, 10);
                    if (wl > 0) sb.Append("    WeaponLevel: ").Append(wl).Append(NL);
                    string rg = EquipFields.Range(kind.SubType);
                    if (rg.Length == 0 && dpi != null && dpi.Range > 1)
                        rg = "    Range: " + dpi.Range + NL;
                    sb.Append(rg);
                    // MagicAttack 은 설명문에 "마법 공격 :" 으로 안 적히는 장비가 많다.
                    // 우아스(550195)처럼 "MATK + 270" 이라고 효과 문장에만 쓴다.
                    // 클라이언트 Stat[3] 이 그 값이다 (서버 대조 653/655).
                    string ma = EquipFields.MagicAttack(d);
                    if (ma.Length == 0 && prop != null)
                    {
                        int m3 = prop.StatOf(it.Id, 3);
                        if (m3 > 0) ma = "    MagicAttack: " + m3 + NL;
                    }
                    if (ma.Length == 0 && dpi != null && dpi.Matk > 0)
                        ma = "    MagicAttack: " + dpi.Matk + NL;
                    sb.Append(ma);
                    sb.Append("    Refineable: true").Append(NL);
                }
                else
                {
                    // ArmorLevel 은 IT_ARMOR 전용이다. 쉐도우 장비에 붙이면
                    // rAthena 가 "Item type is not an armor" 로 경고한다.
                    //
                    // 값은 설명문에 그대로 적혀 있다.  "방어구 레벨 : ^7777772"
                    // 예전에는 무조건 1 을 박아서 2레벨 방어구 30개가 틀려 있었다.
                    // (480854 순환하는 기도의 망토 등)
                    if (kind.Type == "Armor")
                        sb.Append("    ArmorLevel: ").Append(ArmorLevelOf(d)).Append(NL);
                    sb.Append(EquipFields.Refineable(loc));
                }

                if (it.ClassNum > 0) sb.Append("    View: ").Append(it.ClassNum).Append(NL);
            }

            int sc;
            if (slots.TryGetValue(it.Id, out sc) && sc > 0) sb.Append("    Slots: ").Append(sc).Append('\n');
            else if (it.SlotCount > 0) sb.Append("    Slots: ").Append(it.SlotCount).Append('\n');

            if (move != null) sb.Append(move.TradeBlock(it.Id));

            // 손으로 적어둔 스크립트가 있으면 그걸 쓰고 끝낸다.
            if (hasMan)
            {
                sb.Append("    Script: |").Append(NL);
                foreach (string l in man.Value) sb.Append("      ").Append(l).Append(NL);
                _autoScript++;
                return sb.ToString();
            }

            // 회복 아이템.
            //
            // divine-pride 가 subType 을 "Regeneration" 으로 준다. 그게 rAthena 의
            // Type: Healing 이다. 기존 463개 중 444개가 Script 에 itemheal 을 갖는다.
            //
            // 회복량은 설명문에 적힌 것만 쓴다 ("HP 를 3250 가량 회복 시켜준다").
            // 숫자가 없으면 Type 만 바꾸고 회복량은 TODO 로 남긴다. 0 으로 넣으면
            // 먹어도 아무 일이 없는 아이템이 된다.
            int healHp = 0, healSp = 0;
            if (kind.Type == "Healing")
            {
                var mh = Regex.Match(d, @"HP\s*(?:를|을)?\s*([\d,]+)\s*(?:가량|정도)?\s*회복");
                if (mh.Success) int.TryParse(mh.Groups[1].Value.Replace(",", ""), out healHp);
                var ms2 = Regex.Match(d, @"SP\s*(?:를|을)?\s*([\d,]+)\s*(?:가량|정도)?\s*회복");
                if (ms2.Success) int.TryParse(ms2.Groups[1].Value.Replace(",", ""), out healSp);
                if (healHp > 0 || healSp > 0)
                {
                    sb.Append("    Script: |").Append(NL);
                    sb.Append("      itemheal ").Append(healHp).Append(',').Append(healSp)
                      .Append(';').Append(NL);
                    _autoScript++;
                    return sb.ToString();
                }

                // 비율 회복. "HP와 SP를 30% 회복시켜준다" → percentheal 30,30;
                //
                // 좁게 잡는다. "HP 회복력 + 40%" 는 bHPrecovRate 이고
                // "5초마다 MHP의 5% 회복" 은 지속 회복이라 둘 다 percentheal 이 아니다.
                var mp = Regex.Match(d,
                    @"(?<!회복력\s)(?<!최대\s)(HP\s*(?:와|\s*/\s*)\s*SP|HP|SP)\s*(?:를|을)?\s*"
                    + @"(\d+)\s*%\s*(?:가량|정도)?\s*회복(?!력)");
                if (mp.Success && !Regex.IsMatch(d, @"\d+\s*(?:초|분)\s*(?:마다|간)"))
                {
                    int pc = int.Parse(mp.Groups[2].Value);
                    bool both = mp.Groups[1].Value.Contains("와") || mp.Groups[1].Value.Contains("/");
                    int ph = both || mp.Groups[1].Value.StartsWith("HP") ? pc : 0;
                    int ps = both || mp.Groups[1].Value.StartsWith("SP") ? pc : 0;
                    sb.Append("    Script: |").Append(NL);
                    sb.Append("      percentheal ").Append(ph).Append(',').Append(ps)
                      .Append(';').Append(NL);
                    _autoScript++;
                    return sb.ToString();
                }

                sb.Append("    # TODO 회복량을 모릅니다. itemheal <HP>,<SP>; 를 넣으세요").Append(NL);
                return sb.ToString();
            }

            // 펫 알·펫 장비.
            //
            // 친밀도에 따른 효과는 아이템이 아니라 pet_db.yml 의 Mob 항목에
            // Script 로 들어간다 (포링·드롭스 등 기존 112종이 전부 그 형태다).
            //
            // 아이템 쪽에 만들면 두 가지가 잘못된다.
            //   - 친밀도 조건이 규칙에 없어 조건이 통째로 떨어져 나간다.
            //     실제로 "보통 1% / 친함 2% / 절친 3% 감소" 가 전부 무조건
            //     적용되는 스크립트가 나왔다.
            //   - 알을 들고만 있어도 효과가 붙는 꼴이 된다.
            // 알·펫장비 항목 자체에는 아무것도 안 적는다. 주석으로 옮겨 적어봐야
            // pet_db.yml 을 손볼 때 쓰이지도 않고 파일만 지저분해진다.
            if (kind.Type == "PetEgg" || kind.Type == "PetArmor")
                return sb.ToString();

            // 상자/패키지.
            //
            // 설명문에 든 장비의 효과가 통째로 들어 있지만 그건 상자가 아니라
            // 안에 든 장비 것이다. 그대로 Script 로 만들면 상자를 장착한 셈이 된다.
            // 실제 구성품은 packageitem.lub 에 있으므로 그걸로 그룹을 만든다.
            //
            // 그룹 본문은 여기서 만들지 않는다. 구성품 중에 이번 실행에서
            // 뒤늦게 추가될 아이템이 있을 수 있어서, 전부 만든 뒤에 채운다.
            if (kind.IsContainer)
            {
                if (_pkg.ContainsKey(it.Id))
                {
                    string gKey = aegis.ToUpperInvariant();
                    _newGroups[gKey] = it.Id;
                    sb.Append("    Flags:").Append(NL);
                    sb.Append("      Container: true").Append(NL);
                    sb.Append("    Script: |").Append(NL);
                    sb.Append("      getgroupitem(IG_").Append(gKey).Append(");").Append(NL);
                }
                else
                {
                    sb.Append("    # TODO 구성품을 packageitem 에서 찾지 못했습니다.").Append(NL);
                    foreach (string l in it.Description
                                           .Select(x => ReColorless.Replace(x, "").Trim())
                                           .Where(x => x.Length > 0).Take(6))
                        sb.Append("    #   ").Append(l).Append(NL);
                }
                return sb.ToString();
            }

            // "파괴 불가" 는 부위마다 상수가 다르다.
            //   무기 bUnbreakableWeapon 592 / 투구 Helm 149 / 갑옷 Armor 95
            //   방패 Shield 21 / 걸칠것 Garment 17 / 신발 Shoes 11
            // 규칙 파일은 부위를 모르므로 여기서 붙인다.
            string unbreak = "";
            if (isGear && Regex.IsMatch(d, @"파괴\s*불가"))
            {
                var loc2 = ItemClassifier.Locations(d, it.Costume);
                if (kind.Type == "Weapon") unbreak = "bonus bUnbreakableWeapon;";
                else if (loc2.Contains("Left_Hand")) unbreak = "bonus bUnbreakableShield;";
                else if (loc2.Contains("Armor")) unbreak = "bonus bUnbreakableArmor;";
                else if (loc2.Contains("Garment")) unbreak = "bonus bUnbreakableGarment;";
                else if (loc2.Contains("Shoes")) unbreak = "bonus bUnbreakableShoes;";
                else if (loc2.Exists(x => x.StartsWith("Head"))) unbreak = "bonus bUnbreakableHelm;";
            }

            // 효과: 클라이언트 정의가 있으면 변환, 없으면 한글 설명을 주석으로
            var conv = prop?.Convert(it.Id);
            if (conv != null && conv.Lines.Count > 0)
            {
                // equipmentproperties 가 다 못 바꾼 게 있으면 설명문 쪽을 쓴다.
                //
                // 클라이언트 lua 의 제어흐름(temp = GetRefineLevel(7) / if temp > 6)을
                // 그대로 옮기려 하면 정확도가 42% 밖에 안 된다. temp 가 제련도인지
                // 레벨인지 스킬레벨인지 구분할 방법이 없기 때문이다.
                // 반면 설명문에는 "9제련 시" 라고 조건이 그대로 적혀 있다.
                //
                // 둘을 섞지는 않는다. 설명문은 아이템 전체를 서술하므로
                // 반쪽짜리 equipProp 결과와 합치면 같은 보너스가 두 번 붙거나
                // 조건이 떨어져 나간다. 설명문이 더 완전하면 그쪽으로 통째로 바꾼다.
                var byDesc = new List<string>();
                if (conv.Todo.Count > 0)
                {
                    var effects = it.Description
                        .Select(x => ReColorless.Replace(x, "").Trim())
                        .Where(IsEffectLine).ToList();
                    int _s;
                    byDesc = _eff.Convert(effects, kind.Type, out _s);
                }

                // 설명문 결과가 equipProp 이 만든 줄 수보다 많아야 "더 완전하다"고 본다
                int descBonus = byDesc.Count(x => x.TrimStart().StartsWith("bonus"));
                bool useDesc = descBonus > conv.Lines.Count;

                sb.Append("    Script: |\n");
                if (unbreak.Length > 0) sb.Append("      ").Append(unbreak).Append(NL);
                if (useDesc)
                {
                    foreach (string l in byDesc) sb.Append("      ").Append(l).Append('\n');
                    sb.Append("      // 위는 설명문으로 만들었습니다. 아래는 클라이언트 원본입니다\n");
                    foreach (string l in conv.Lines) sb.Append("      // ").Append(l).Append('\n');
                    _descFill++;
                }
                else
                {
                    foreach (string l in conv.Lines) sb.Append("      ").Append(l).Append('\n');
                }

                foreach (string t in conv.Todo) sb.Append("      // TODO ").Append(t).Append('\n');
            }
            else
            {
                // 설명문을 통째로 붙이면 분위기 문장까지 들어와 지저분하다.
                // 실제로 구현해야 할 "효과" 문장만 골라서 남긴다.
                var effects = it.Description
                    .Select(x => ReColorless.Replace(x, "").Trim())
                    .Where(IsEffectLine)
                    .Take(6).ToList();

                if (effects.Count > 0)
                {
                    // effect_rules.txt 로 바꿀 수 있는 문구는 진짜 Script 를 만든다.
                    // 규칙에 없는 문구만 TODO 로 남긴다.
                    int secs;
                    var bonuses = _eff.Convert(effects, kind.Type, out secs);
                    string body = EffectRules.Build(bonuses, secs, kind.Type);

                    if (body.Length > 0 || unbreak.Length > 0)
                    {
                        sb.Append("    Script: |").Append(NL);
                        if (unbreak.Length > 0) sb.Append("      ").Append(unbreak).Append(NL);
                        foreach (string l in body.Split(NL))
                            if (l.Length > 0) sb.Append("      ").Append(l).Append(NL);
                        _autoScript++;
                    }

                    // 어떤 줄이 규칙에 걸렸는지 다시 확인해서, 남은 것만 TODO
                    var left = new List<string>();
                    foreach (string e in effects)
                    {
                        int _s;
                        if (_eff.Convert(new[] { e }, kind.Type, out _s).Count == 0
                            && !Regex.IsMatch(e, @"^아래의 효과가"))
                            left.Add(e);
                    }
                    if (left.Count > 0)
                    {
                        // 조율 도구는 효과가 item_reform.yml 에 있다. TODO 가 아니고,
                        // 안내 주석을 남겨봐야 파일만 지저분해지니 아무것도 안 적는다.
                        // "어떠한 능력도 발휘하지 못하는" 아이템도 마찬가지다.
                        if (_reformTools.Contains(aegis)
                            || Regex.IsMatch(d, @"어떠한\s*능력도\s*발휘하지\s*못하"))
                        {
                        }
                        else
                        {
                            sb.Append("    # TODO 아래 효과를 Script 로 구현하세요").Append(NL);
                            foreach (string t in left) sb.Append("    #   ").Append(t).Append(NL);
                        }
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 본문이 비어버린 if 블록을 걷어낸다.
        /// 중복 제거로 본문이 다 빠지면 "if (...) { }" 만 남아 문법 오류가 된다.
        /// </summary>
        private static List<string> DropEmptyBlocks(List<string> lines)
        {
            var outp = new List<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                string tr = lines[i].TrimStart();
                if (tr.StartsWith("if (") && tr.EndsWith("{"))
                {
                    int close = -1, bodyCount = 0;
                    for (int j = i + 1; j < lines.Count; j++)
                    {
                        if (lines[j].Trim() == "}") { close = j; break; }
                        bodyCount++;
                    }
                    if (close >= 0 && bodyCount == 0) { i = close; continue; }
                }
                outp.Add(lines[i]);
            }
            // 앞에 .@r/.@g 만 남고 쓸 게 없으면 통째로 버린다
            if (outp.All(x => x.TrimStart().StartsWith(".@"))) outp.Clear();
            return outp;
        }

        /// <summary>세트 효과. 새로 넣은 아이템이 하나라도 낀 조합만 만든다.</summary>
        private void WriteCombos(EquipProperties prop, Dictionary<int, string> id2aegis, string dbRe,
                                 Dictionary<int, LuaItem> lua, List<LuaItem> fresh)
        {
            string p = Path.Combine(dbRe, "item_combos.yml");
            if (!File.Exists(p)) { _r.W("item_combos.yml 이 없어 세트효과를 건너뜁니다."); return; }

            _r.L("[4/5] 세트효과...");
            string text = DbText.Read(p).Replace("\r\n", "\n");
            var have = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(text, @"^      - Combo:\n((?:          - .*\n)+)", RegexOptions.Multiline))
                have.Add(string.Join("|", Regex.Matches(m.Groups[1].Value, @"^          - (\S+)", RegexOptions.Multiline)
                        .Cast<Match>().Select(x => x.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal)));

            var sb = new StringBuilder();
            int added = 0;
            foreach (var kv in prop.Combos.OrderBy(x => x.Key))
            {
                var names = new List<string>();
                bool ok = true;
                foreach (int id in kv.Value.Items)
                {
                    string? a;
                    if (!id2aegis.TryGetValue(id, out a)) { ok = false; break; }
                    names.Add(a!);
                }
                if (!ok) continue;

                string key = string.Join("|", names.OrderBy(x => x, StringComparer.Ordinal));
                if (!have.Add(key)) continue;

                // 세트효과는 제련도를 부위별로 읽어야 한다 (getrefine() 두 번 더하면 안 됨)
                var conv = prop.ConvertCombo(kv.Value.Body);
                if (conv == null || conv.Lines.Count == 0) continue;

                sb.Append("  - Combos:\n      - Combo:\n");
                for (int i = 0; i < names.Count; i++)
                    sb.Append("          - ").Append(names[i]).Append("    # ").Append(kv.Value.Items[i]).Append('\n');
                sb.Append("    Script: |\n");
                // 세트효과도 같은 형식으로 맞춘다. 다만 부위별 제련도를 읽는
                // getequiprefinerycnt(EQI_X) 는 부위마다 값이 달라 변수로 못 묶는다.
                foreach (string l in ScriptStyle.Format(conv.Lines))
                    sb.Append("      ").Append(l).Append('\n');
                foreach (string t in conv.Todo) sb.Append("      // TODO ").Append(t).Append('\n');
                added++;
            }

            added += DescCombos(sb, have, id2aegis, lua, fresh);

            _r.L($"      세트효과 추가 {added}");
            if (added > 0)
            {
                if (!text.EndsWith("\n")) text += "\n";
                _r.Written[p] = text + sb.ToString();
            }
        }

        /// <summary>의상 인챈트 카드 대역인가 (31xxxx).</summary>
        private static bool Card(int id) => id >= 310000 && id < 320000;

        /// <summary>
        /// 설명문에만 적혀 있는 세트효과를 만든다.
        ///
        ///   "카르노스 스톤(걸칠것)과 함께 장착 시, 썬더링 오브 데미지 10% 증가."
        ///
        /// equipmentproperties 의 Combiitem 에 없는 아이템이 있다. 실제로 신규
        /// 708개 중 63건이 그렇다. 클라이언트 효과표에 아예 항목이 없으니
        /// 세트효과가 통째로 빠진다.
        ///
        /// 상대 아이템은 이름으로 찾는다. 63건 전부 itemInfo 표시이름과 정확히
        /// 일치했다 (못 찾은 것 0건). 못 찾으면 그 줄은 그냥 버린다.
        /// </summary>
        private int DescCombos(StringBuilder sb, HashSet<string> have,
                               Dictionary<int, string> id2aegis,
                               Dictionary<int, LuaItem> lua, List<LuaItem> fresh)
        {
            // 표시이름 → 아이템 ID.
            //
            // 의상 스톤은 같은 이름이 둘씩 있다. 스톤(100xxxx) 과
            // 인챈트 카드(31xxxx) 가 짝이다.
            //   "카르노스 스톤(걸칠것)" → 314848 (카드) / 1002625 (스톤)
            //
            // 세트효과는 카드 쪽을 쓴다. 기존 item_combos.yml 이 참조하는
            // 2,110건이 전부 31xxxx 대역이고 스톤 대역은 한 건도 없다.
            // 실제로 장비에 박히는 게 카드라서 그렇다.
            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in lua)
            {
                string n = ReColorless.Replace(kv.Value.DisplayName ?? "", "").Trim();
                if (n.Length == 0) continue;
                int cur;
                if (byName.TryGetValue(n, out cur) && Card(cur) && !Card(kv.Key)) continue;
                if (!byName.ContainsKey(n) || Card(kv.Key)) byName[n] = kv.Key;
            }

            var rx = new Regex(@"^(.+?)(?:과|와)\s*함께\s*장착\s*시[,:]?\s*(.+)$");
            int made = 0;

            foreach (LuaItem it in fresh)
            {
                // 자기 자신도 카드 쪽 ID 로 바꾼다. 스톤끼리 묶으면
                // 기존 세트효과와 참조 대역이 어긋난다.
                int selfId = it.Id;
                string selfName = ReColorless.Replace(it.DisplayName ?? "", "").Trim();
                int twin;
                if (selfName.Length > 0 && byName.TryGetValue(selfName, out twin)) selfId = twin;

                string? selfAegis;
                if (!id2aegis.TryGetValue(selfId, out selfAegis)) continue;

                foreach (string raw in it.Description)
                {
                    string line = ReColorless.Replace(raw, "").Trim();
                    var m = rx.Match(line);
                    if (!m.Success) continue;

                    int pid;
                    string? partner;
                    if (!byName.TryGetValue(m.Groups[1].Value.Trim(), out pid)) continue;
                    if (!id2aegis.TryGetValue(pid, out partner)) continue;
                    if (pid == selfId) continue;

                    var pair = new[] { selfAegis!, partner! };
                    Array.Sort(pair, StringComparer.Ordinal);
                    string key = string.Join("|", pair);
                    if (have.Contains(key)) continue;

                    int secs;
                    var lines = _eff.Convert(new[] { m.Groups[2].Value }, "Armor", out secs);
                    string body = EffectRules.Build(lines, secs, "Armor");
                    if (body.Length == 0) continue;

                    have.Add(key);
                    sb.Append("  - Combos:\n      - Combo:\n");
                    sb.Append("          - ").Append(pair[0]).Append('\n');
                    sb.Append("          - ").Append(pair[1]).Append('\n');
                    sb.Append("    Script: |\n");
                    foreach (string l in body.Split(NL))
                        if (l.Length > 0) sb.Append("      ").Append(l).Append(NL);
                    made++;
                }
            }
            if (made > 0) _r.L($"        그 중 설명문에서 만든 것 {made}");
            return made;
        }

        /// <summary>
        /// 설명문 한 줄이 "구현해야 할 효과" 인지 판별한다.
        ///
        /// 버리는 것 : 분위기 문장, 이벤트 삭제 안내, NAVI 태그,
        ///             이미 필드로 들어간 계열/위치/무게/요구레벨/장착
        /// 남기는 것 : 수치나 지속시간이 들어간 문장
        /// </summary>
        private static bool IsEffectLine(string t)
        {
            if (t.Length == 0 || t == "_") return false;
            if (t.StartsWith("<NAVI>") || t.Contains("<INFO>")) return false;
            if (Regex.IsMatch(t, FIELD_PAT)) return false;
            if (t.Contains("삭제됩니다") || t.Contains("삭제 됩니다") || t.Contains("비매품")) return false;
            // "N개 들어있는 상자" 는 구성품 설명이지 효과가 아니다 (getgroupitem 소관)
            if (Regex.IsMatch(t, @"들어\s*있는\s*상자|들어있다|획득할 수 있다|개가 들어")) return false;
            // "체력 회복제 상자(고급) 40개" 처럼 수량만 붙은 줄은 상자 구성품이다.
            // 효과가 아니라 item_group_db 소관이라 TODO 로 띄우면 안 된다.
            if (Regex.IsMatch(t, @"^[^+%]*\s\d+\s*개$")) return false;
            if (Regex.IsMatch(t, ONLY_DASH)) return false;
            return Regex.IsMatch(t, EFFECT_PAT);
        }

        private static string Comment(string block)
        {
            var sb = new StringBuilder();
            foreach (string line in block.Split('\n'))
            {
                if (line.Length == 0) continue;
                sb.Append('#').Append(line).Append('\n');
            }
            return sb.ToString();
        }

        private static int Num(string d, string pattern, double scale)
        {
            var m = Regex.Match(d, pattern);
            if (!m.Success) return 0;
            double v;
            if (!double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Any,
                                 System.Globalization.CultureInfo.InvariantCulture, out v)) return 0;
            return (int)Math.Round(v * scale);
        }

        private void PullFromGrf()
        {
            _r.L("[0/5] GRF 에서 자료 찾는 중...");
            string tmp = Path.Combine(Path.GetTempPath(), "ItemDbGen_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            using (var src = LubSource.Open(_o.GrfPath))
            {
                if (string.IsNullOrWhiteSpace(_o.EquipPropPath))
                    _o.EquipPropPath = Pull(src, tmp, "equipmentproperties.lub") ?? _o.EquipPropPath;
                if (string.IsNullOrWhiteSpace(_o.NameTblPath))
                    _o.NameTblPath = Pull(src, tmp, "itemdbnametbl.lub") ?? _o.NameTblPath;
                if (string.IsNullOrWhiteSpace(_o.MoveInfoPath))
                    _o.MoveInfoPath = Pull(src, tmp, "itemmoveinfov5.txt") ?? _o.MoveInfoPath;
                if (string.IsNullOrWhiteSpace(_o.SlotCntPath))
                    _o.SlotCntPath = Pull(src, tmp, "itemslotcounttable.txt") ?? _o.SlotCntPath;
                if (!File.Exists(_o.PackagePath))
                    _o.PackagePath = Pull(src, tmp, "packageitem.lub") ?? _o.PackagePath;
                if (!File.Exists(_o.ReformPath))
                    _o.ReformPath = Pull(src, tmp, "itemreformsystem.lub") ?? _o.ReformPath;
                if (!File.Exists(_o.SkillDescPath))
                    _o.SkillDescPath = Pull(src, tmp, "skilldescript.lub") ?? _o.SkillDescPath;
            }
        }

        private string? Pull(LubSource src, string dir, string fileName)
        {
            string? found;
            byte[]? data = src.Read(fileName, out found);
            if (data == null) { _r.W($"GRF 에서 {fileName} 을 찾지 못했습니다."); return null; }
            string p = Path.Combine(dir, fileName);
            File.WriteAllBytes(p, data);
            _r.L($"      {fileName,-26} ({data.Length:N0} bytes)");
            return p;
        }

        /// <summary>
        /// 지난 실행이 파일 끝에 붙여둔 "주석 처리한 아이템" 꼬리를 걷어낸다.
        ///
        /// 이 꼬리는 매번 새로 만들어 덧붙이므로, 안 지우면 돌릴 때마다 같은
        /// 블록이 통째로 쌓인다. 실제로 item_db_etc.yml 에서 4번까지 늘어나
        /// 22593 한 항목의 TODO 가 3줄이 되어 있었다.
        ///
        /// 머리 4줄과 그 뒤로 이어지는 주석·빈 줄만 지운다. 진짜 항목
        /// ("  - Id:" 로 시작하는 줄)을 만나면 거기서 멈춘다.
        /// </summary>
        private static string StripDeadTail(string text)
        {
            string cleaned = Regex.Replace(text,
                @"(?m)^# [\u2500\-]{5,}\n"
              + @"# 아래는 클라이언트에 Type 근거가 없어[^\n]*\n"
              + @"# Type 을 정하고[^\n]*\n"
              + @"# [\u2500\-]{5,}\n"
              + @"(?:[ \t]*#[^\n]*\n|[ \t]*\n)*", "");
            return cleaned.TrimEnd('\n') + "\n";
        }
    }
}
