using System.Text;
using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    public sealed class GenOptions
    {
        public string RathenaRoot = "";
        public string LuaPath = "";
        public string PackagePath = "";       // probabilityinfo/packageitem.lub (선택)
        public string EquipPropPath = "";     // equipmentproperties/equipmentproperties.lub (선택)

        /// <summary>GRF/GPF 또는 data 폴더. 지정하면 위 세 경로 대신 여기서 자동으로 찾는다.</summary>
        public string GrfPath = "";

        /// <summary>data/itemmoveinfov5.txt (선택). 신규 아이템의 Trade 제한에 쓴다.</summary>
        public string MoveInfoPath = "";
        public bool DoStones = true;          // 의상 스톤 + 인챈트 결과 카드 → item_db_etc.yml
        public bool DoBoxes = true;           // 스톤 상자 → item_db_usable.yml + item_group_db.yml
        public bool DoSrc = true;             // IG_ 상수 → src/map/itemdb.hpp, script_constants.hpp
        public bool DoNpc = false;            // 스톤→인챈트 매핑 → malangdo_costume.txt (선택 시에만)

        /// <summary>
        /// 말랑도 NPC 파일 형식.
        ///
        /// 같은 NPC 인데 배열 형식이 두 가지다.
        ///   Rathena : setarray .@stone_id[0], 6636, 4700, … ;      (rAthena 영문 원본)
        ///   Santa   : setarray .raw_stone_0_0$[0], "6636|4700|…";  (한글 커스텀본)
        ///
        /// Auto 는 파일을 열어보고 스스로 고른다. 형식을 못 알아보면 아무것도
        /// 안 하고 조용히 끝나므로, 어느 쪽인지 아는 경우엔 직접 지정하는 게 낫다.
        /// 지정한 형식이 파일과 안 맞으면 경고를 남긴다.
        /// </summary>
        public NpcFormat NpcStyle = NpcFormat.Auto;
        public bool DoCostumeEquip = false;   // 의상 장비 → item_db_equip.yml
        public bool DoCombos = false;         // 인챈트 세트효과 → item_combos.yml (선택 시에만)
        public bool PreserveScripts = true;   // 기존 엔트리의 Script 블록 보존
        public bool FixScripts;               // 클라이언트와 다르면 클라이언트 기준으로 덮어쓴다
        public bool Backup = true;
        public bool DryRun = false;
    }

    public enum NpcFormat { Auto, Rathena, Santa }

    public sealed class StoneInfo
    {
        public LuaItem Stone = null!;
        public LuaItem? Enchant;
        public StoneSlot Slot;
        public string StoneAegis = "";
        public string EnchantAegis = "";
        public bool StoneIsNew;
        public bool EnchantIsNew;
    }

    public sealed class GenResult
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

    public sealed class Generator
    {
        // "의상 상단 슬롯에 ... 부여한다"      (능력치 스톤)
        // "걸칠것 의상 장비의 4번째 슬롯에 ..."  (발자국 등 이펙트 스톤)
        private static readonly Regex ReSlotLine =
            new Regex(@"의상\s*(상단|중단|하단|걸칠것|걸치는것)\s*슬롯에", RegexOptions.Compiled);

        private static readonly Regex ReSlotLine2 =
            new Regex(@"(상단|중단|하단|걸칠\s*것|걸치는\s*것)\s*의상\s*장비의?\s*\d*\s*번?째?\s*슬롯에", RegexOptions.Compiled);

        private static readonly Regex ReStoneName =
            new Regex(@"스톤\s*(?:II|Ⅱ)?\s*\((상단|중단|하단|걸칠것|걸치는것|듀얼)\)\s*$", RegexOptions.Compiled);

        private static readonly Regex ReBoxName =
            new Regex(@"^의상\s*인챈트\s*스톤\s*상자\s*(\d*)\s*$", RegexOptions.Compiled);

        private readonly GenOptions _o;
        private readonly GenResult _r = new GenResult();
        private readonly Action<string>? _progress;

        private Dictionary<int, LuaItem> _lua = new Dictionary<int, LuaItem>();
        private Dictionary<string, List<LuaItem>> _byName = new Dictionary<string, List<LuaItem>>();
        private Dictionary<int, List<PackageEntry>> _pkg = new Dictionary<int, List<PackageEntry>>();
        private EquipProperties? _prop;
        private ItemMoveInfo? _move;
        private int _scriptAuto, _scriptPartial, _scriptNone;
        private int _scriptMatch, _scriptMismatch, _scriptManual, _scriptFixed;
        private int _tradeApplied;
        private const char NewLineChar = (char)10;
        private string? _lastReason;

        /// <summary>skill_db.yml 에 없어서 변환 못한 스킬 ID 전체.</summary>
        private readonly SortedSet<int> _missingSkills = new SortedSet<int>();

        /// <summary>아이템 ID → AegisName (기존 DB + 이번에 생성한 것).</summary>
        private readonly Dictionary<int, string> _aegisById = new Dictionary<int, string>();

        private YamlBlockDb _etc = null!, _usable = null!, _equip = null!, _group = null!;
        private readonly HashSet<string> _aegisTaken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<StoneInfo> _stones = new List<StoneInfo>();

        /// <summary>이번에 새로 만든 아이템그룹의 IG_ 상수 이름.</summary>
        private readonly List<string> _newGroupNames = new List<string>();

        public Generator(GenOptions o, Action<string>? progress = null)
        {
            _o = o;
            _progress = progress;
        }

        private void P(string s) { _r.L(s); _progress?.Invoke(s); }

        // ── 경로 ────────────────────────────────────────────────────────────
        private string DbRe => Path.Combine(_o.RathenaRoot, "db", "re");
        private string SrcMap => Path.Combine(_o.RathenaRoot, "src", "map");
        private string NpcFile => Path.Combine(_o.RathenaRoot, "npc", "re", "merchants", "malangdo_costume.txt");

        public static string? Validate(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return "rAthena 폴더가 존재하지 않습니다.";
            if (!Directory.Exists(Path.Combine(root, "db", "re"))) return "db/re 폴더가 없습니다. rAthena 최상위 폴더를 선택하세요.";
            if (!File.Exists(Path.Combine(root, "db", "re", "item_db_etc.yml"))) return "db/re/item_db_etc.yml 이 없습니다.";
            if (!Directory.Exists(Path.Combine(root, "src", "map"))) return "src/map 폴더가 없습니다.";
            return null;
        }

        /// <summary>한 줄 생길 때마다 부를 곳. 화면이 실행 중에 로그를 보여주려고 쓴다.</summary>
        public Action<string>? Live { get => _r.Live; set => _r.Live = value; }

        public GenResult Run()
        {
            try { return RunCore(); }
            catch (Exception ex)
            {
                _r.Failed = true;
                _r.L("");
                _r.L("!!! 예외 발생: " + ex.Message);
                _r.L(ex.StackTrace ?? "");
                return _r;
            }
        }

        private GenResult RunCore()
        {
            P("=== Costume DB Generator ===");
            P("rAthena : " + _o.RathenaRoot);
            P(_o.DryRun ? "모드    : 미리보기 (파일 저장 안 함)" : "모드    : 적용");
            P("");

            if (!string.IsNullOrWhiteSpace(_o.GrfPath)) ExtractFromGrf();
            P("itemInfo: " + _o.LuaPath);

            P("[1/6] itemInfo lua 읽는 중...");
            if (string.IsNullOrWhiteSpace(_o.LuaPath) || !File.Exists(_o.LuaPath))
            {
                _r.Failed = true;
                _r.L("");
                _r.L("!!! itemInfo 를 찾지 못했습니다.");
                _r.L("    itemInfo 는 보통 GRF 가 아니라 클라이언트의 System 폴더에 있습니다.");
                _r.L("    [파일 직접 선택] 으로 System 폴더의 itemInfo_true.lub 을 지정하세요.");
                return _r;
            }
            _lua = LuaItemInfo.Parse(_o.LuaPath);
            P($"      항목 {_lua.Count:N0}개");

            _byName.Clear();
            foreach (var it in _lua.Values)
            {
                if (it.DisplayName.Length == 0) continue;
                if (!_byName.TryGetValue(it.DisplayName, out var l))
                    _byName[it.DisplayName] = l = new List<LuaItem>();
                l.Add(it);
            }

            P("[2/6] rAthena DB 읽는 중...");
            _etc    = YamlBlockDb.LoadItemDb(Path.Combine(DbRe, "item_db_etc.yml"));
            _usable = YamlBlockDb.LoadItemDb(Path.Combine(DbRe, "item_db_usable.yml"));
            _equip  = YamlBlockDb.LoadItemDb(Path.Combine(DbRe, "item_db_equip.yml"));
            _group  = YamlBlockDb.LoadGroupDb(Path.Combine(DbRe, "item_group_db.yml"));
            P($"      etc {_etc.Count:N0} / usable {_usable.Count:N0} / equip {_equip.Count:N0} / group {_group.Count:N0}");

            foreach (var db in new[] { _etc, _usable, _equip })
                foreach (string k in db.Keys)
                {
                    string? a = db.GetField(k, "AegisName");
                    if (string.IsNullOrEmpty(a)) continue;
                    _aegisTaken.Add(a!);
                    int id;
                    if (int.TryParse(k, out id)) _aegisById[id] = a!;
                }

            if (!string.IsNullOrWhiteSpace(_o.PackagePath) && File.Exists(_o.PackagePath))
            {
                P("      packageitem 읽는 중...");
                _pkg = PackageItem.Parse(_o.PackagePath);
                P($"      상자 구성표 {_pkg.Count:N0}건 (id/prob/group 실데이터)");
            }
            else if (_o.DoBoxes)
            {
                _r.W("packageitem.lub 이 지정되지 않았습니다. 상자 구성품을 만들 수 없어 아이템그룹은 건너뜁니다.");
            }

            if (!string.IsNullOrWhiteSpace(_o.MoveInfoPath) && File.Exists(_o.MoveInfoPath))
            {
                _move = ItemMoveInfo.Parse(_o.MoveInfoPath);
                P($"      거래제한표 {_move.Count:N0}건 (itemmoveinfov5)");
            }

            if (!string.IsNullOrWhiteSpace(_o.EquipPropPath) && File.Exists(_o.EquipPropPath))
            {
                P("      equipmentproperties 읽는 중...");
                var skills = EquipProperties.LoadSkillNames(Path.Combine(DbRe, "skill_db.yml"));
                _prop = EquipProperties.Parse(_o.EquipPropPath, skills);
                _prop.LoadJobNames(_o.RathenaRoot);
                P($"      아이템 효과표 {_prop.Count:N0}건 / 스킬명 {skills.Count:N0}건");
            }

            string ovPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "aegisname_override.txt");
            int ovCount = AegisNamer.LoadOverrides(ovPath);
            if (ovCount > 0) P($"      AegisName 수동지정 {ovCount}건 로드 (aegisname_override.txt)");

            P("[3/6] 의상 스톤 분류 중...");
            CollectStones();

            if (_o.DoStones) WriteStones();
            if (_o.DoCostumeEquip) WriteCostumeEquip();
            if (_o.DoCombos) WriteCombos();
            if (_o.DoBoxes) WriteBoxes();
            if (_o.DoSrc) WriteSrcConstants();
            if (_o.DoNpc) WriteNpc();

            P("");
            P("[6/6] 저장");
            if (_o.DryRun)
            {
                P("      미리보기 모드 - 아무 파일도 쓰지 않았습니다.");
            }
            else if (_r.Written.Count == 0)
            {
                P("      변경사항 없음.");
            }
            else
            {
                foreach (var kv in _r.Written)
                {
                    if (_o.Backup && File.Exists(kv.Key)) MakeBackup(kv.Key);
                    DbText.Write(kv.Key, kv.Value);
                    P("      저장: " + Rel(kv.Key));
                }
            }

            P("");
            P($"=== 완료 (경고 {_r.Warnings.Count}건) ===");
            return _r;
        }

        /// <summary>GRF/GPF(또는 data 폴더)에서 필요한 lua 세 개를 꺼내 임시폴더에 푼다.</summary>
        private void ExtractFromGrf()
        {
            P("[0/6] GRF 에서 lua 찾는 중...");
            P("      " + _o.GrfPath);

            string tmp = Path.Combine(Path.GetTempPath(), "CostumeDbGen_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);

            using (var src = LubSource.Open(_o.GrfPath))
            {
                // itemInfo 는 보통 GRF 가 아니라 System 폴더에 있다.
                // 직접 지정한 게 있으면 그걸 쓰고, 없을 때만 GRF 를 뒤져본다.
                if (string.IsNullOrWhiteSpace(_o.LuaPath))
                    _o.LuaPath = Pull(src, tmp, "itemInfo",
                        new[] { "itemInfo_true.lub", "iteminfo_true.lub", "itemInfo.lub", "iteminfo.lub" }, "iteminfo") ?? _o.LuaPath;

                _o.PackagePath = Pull(src, tmp, "packageitem",
                    new[] { "packageitem.lub" }, "packageitem") ?? _o.PackagePath;

                _o.EquipPropPath = Pull(src, tmp, "equipmentproperties",
                    new[] { "equipmentproperties.lub" }, "equipmentproperties") ?? _o.EquipPropPath;

                if (string.IsNullOrWhiteSpace(_o.MoveInfoPath))
                    _o.MoveInfoPath = Pull(src, tmp, "itemmoveinfo",
                        new[] { "itemmoveinfov5.txt" }, "itemmoveinfo") ?? _o.MoveInfoPath;
            }
        }

        private string? Pull(LubSource src, string tmpDir, string label, string[] candidates, string keyword)
        {
            string? found, matched;
            byte[]? data = src.ReadAny(candidates, out found, out matched);

            if (data == null)
            {
                // 이름이 조금씩 다른 판본이 많아서, 키워드가 들어간 파일을 훑어본다
                var hits = src.Search(keyword);
                if (hits.Count > 0)
                {
                    string pick = hits.OrderBy(h => h.Length).First();
                    matched = Path.GetFileName(pick);
                    data = src.Read(matched, out found);
                    if (data != null) _r.L($"      ({label}: 이름이 달라 '{pick}' 로 대체)");
                }
            }

            if (data == null)
            {
                var hits = src.Search(keyword);
                _r.W($"{label}: GRF 에서 찾지 못했습니다 ({string.Join(", ", candidates)})"
                     + (hits.Count > 0 ? "  후보: " + string.Join(", ", hits.Take(5)) : ""));
                return null;
            }
            string outPath = Path.Combine(tmpDir, matched!);
            File.WriteAllBytes(outPath, data);
            P($"      {label,-20} {found}  ({data.Length:N0} bytes)");
            return outPath;
        }

        private string Rel(string p) =>
            p.StartsWith(_o.RathenaRoot, StringComparison.OrdinalIgnoreCase)
                ? p.Substring(_o.RathenaRoot.Length).TrimStart('\\', '/')
                : p;

        private void MakeBackup(string path)
        {
            string bak = path + ".bak";
            for (int i = 1; File.Exists(bak); i++) bak = path + ".bak" + i;
            File.Copy(path, bak);
        }

        // ── 분류 ────────────────────────────────────────────────────────────

        private void CollectStones()
        {
            // 스톤 아이템과 인챈트 결과 카드는 표시명이 똑같다.
            //   스톤  : 설명문에 "의상 OO 슬롯에 ... 부여한다" 가 있다.
            //   카드  : 효과문만 있고 그 문장이 없다.
            // 그래서 설명문 문구를 1순위 근거로 삼고, 이름 패턴은 짝이 없을 때만 쓴다.
            var stoneIds = new HashSet<int>();
            var claimed = new HashSet<string>(StringComparer.Ordinal);

            foreach (var it in _lua.Values)
            {
                var m = ReSlotLine.Match(it.DescJoined);
                if (!m.Success) m = ReSlotLine2.Match(it.DescJoined);
                if (!m.Success) continue;
                StoneSlot slot = AegisNamer.SlotFromKorean(m.Groups[1].Value.Replace(" ", ""));
                if (slot == StoneSlot.None) continue;

                // 이름이 "...(듀얼)" 이면 듀얼 슬롯 스톤이다 (설명문에는 걸칠것으로 적혀 있다)
                var dn = ReStoneName.Match(it.DisplayName);
                if (dn.Success && dn.Groups[1].Value == "듀얼") slot = StoneSlot.Dual;

                stoneIds.Add(it.Id);
                claimed.Add(it.DisplayName);
                _stones.Add(new StoneInfo { Stone = it, Slot = slot });
            }

            // 설명문 문구가 없는 옛 스톤 구제: 같은 이름의 "진짜 스톤" 이 없을 때만 인정한다.
            foreach (var it in _lua.Values)
            {
                if (stoneIds.Contains(it.Id)) continue;
                if (claimed.Contains(it.DisplayName)) continue;

                // 이름이 "...스톤(듀얼)" 이어도 DB 가 이미 인챈트 카드라고 하면 그게 맞다.
                // (예: 310654 ASPD_Robe_D 는 Type: Card + Script 를 가진 결과 카드다)
                // 이런 걸 스톤으로 보고 Type: Etc 로 바꾸면 SubType: Enchant 가 남아
                // "Item sub type is not supported for this item type" 로딩 오류가 난다.
                if (_etc.GetField(it.Id, "Type") == "Card") continue;

                var n = ReStoneName.Match(it.DisplayName);
                if (!n.Success) continue;
                StoneSlot slot = AegisNamer.SlotFromKorean(n.Groups[1].Value);
                if (slot == StoneSlot.None) continue;

                stoneIds.Add(it.Id);
                _stones.Add(new StoneInfo { Stone = it, Slot = slot });
            }

            // 인챈트 결과 카드 = 같은 표시명을 가진 다른 아이템 중 "슬롯에" 문구가 없는 것.
            //   능력치 스톤 : 스톤과 카드가 이름이 완전히 같다.  "미케닉 스톤II(상단)"
            //   발자국      : 카드 쪽에 슬롯 표기가 없다.        "푸른별 발자국(걸칠것)" ↔ "푸른별 발자국"
            // 그래서 완전일치를 먼저 보고, 없으면 슬롯 표기를 뗀 이름으로 한 번 더 찾는다.
            var byStripped = new Dictionary<string, List<LuaItem>>();
            foreach (var it in _lua.Values)
            {
                if (it.DisplayName.Length == 0) continue;
                string k = AegisNamer.StripSlot(it.DisplayName);
                if (!byStripped.TryGetValue(k, out var l)) byStripped[k] = l = new List<LuaItem>();
                l.Add(it);
            }

            foreach (var si in _stones)
            {
                si.Enchant = PickTwin(si.Stone, _byName, si.Stone.DisplayName, stoneIds)
                          ?? PickTwin(si.Stone, byStripped, AegisNamer.StripSlot(si.Stone.DisplayName), stoneIds);
            }

            _stones.Sort((a, b) => a.Stone.Id.CompareTo(b.Stone.Id));

            int withEnchant = _stones.Count(s => s.Enchant != null);
            var orphan = _stones.Where(s => s.Enchant == null).ToList();

            // 짝을 못 찾으면 NPC 배열에 자동으로 못 넣는다. 그런데 대부분은
            // 옛날 스톤이라 NPC 에 이미 손으로 들어가 있다. 그런 것까지 줄줄이
            // 찍으면 68줄이 그대로 로그를 덮는다(단계가 둘이라 136줄이었다).
            // 그래서 "NPC 에도 없는 것" 만 남긴다. 그게 진짜 손볼 대상이다.
            var mapped = MappedStoneIds();
            var real = orphan.Where(s => !mapped.Contains(s.Stone.Id)).ToList();

            _r.L($"      (짝 못 찾은 스톤 {orphan.Count}개"
                 + (orphan.Count > real.Count
                    ? $" — 그 중 {orphan.Count - real.Count}개는 NPC 에 이미 있어 조치 불필요"
                    : "") + ")");

            foreach (var s in real)
                _r.L($"        ※ NPC 에도 없음  {s.Stone.Id}  {s.Slot,-6}  {s.Stone.DisplayName}");
            int newStone = _stones.Count(s => !_etc.Contains(s.Stone.Id) && !_usable.Contains(s.Stone.Id) && !_equip.Contains(s.Stone.Id));
            P($"      스톤 {_stones.Count}개 (신규 {newStone}개 / 인챈트카드 짝 확인 {withEnchant}개)");
        }

        /// <summary>말랑도 NPC 배열에 이미 들어 있는 스톤 ID. 파일이 없으면 빈 집합.</summary>
        private HashSet<int> MappedStoneIds()
        {
            var set = new HashSet<int>();
            if (!File.Exists(NpcFile)) return set;

            string t;
            try { t = DbText.Read(NpcFile); }
            catch { return set; }

            // Santa 형식 : "6636|4700|STR + 1을"
            foreach (Match m in Regex.Matches(t, @"""(\d+)\|\d+\|"))
                set.Add(int.Parse(m.Groups[1].Value));

            // rAthena 형식 : setarray .@stone_id[0], 6636, 4700, …
            foreach (Match a in Regex.Matches(t, @"setarray\s+\.@(?:stone_id|data\$)\[0\],(.*?);",
                                              RegexOptions.Singleline))
                foreach (Match n in Regex.Matches(a.Groups[1].Value, @"(?<!\d)(\d{3,})"))
                    set.Add(int.Parse(n.Groups[1].Value));

            return set;
        }

        /// <summary>같은 이름 후보 중 스톤이 아닌 것(=인챈트 카드)을 고른다. ID 가 작은 쪽 우선.</summary>
        private static LuaItem? PickTwin(LuaItem stone, Dictionary<string, List<LuaItem>> index,
                                         string key, HashSet<int> stoneIds)
        {
            List<LuaItem>? same;
            if (!index.TryGetValue(key, out same)) return null;
            LuaItem? best = null;
            foreach (var cand in same)
            {
                if (cand.Id == stone.Id) continue;
                if (stoneIds.Contains(cand.Id)) continue;
                if (best == null || cand.Id < best.Id) best = cand;
            }
            return best;
        }

        // ── item_db_etc.yml : 스톤 + 인챈트 카드 ─────────────────────────────

        private void WriteStones()
        {
            P("[4/6] item_db_etc.yml 갱신 (의상 스톤 / 인챈트 카드)");
            int addS = 0, updS = 0, addE = 0, updE = 0;

            foreach (var si in _stones)
            {
                // --- 스톤 본체 (Type: Etc) ---
                if (_usable.Contains(si.Stone.Id) || _equip.Contains(si.Stone.Id))
                {
                    _r.W($"스톤 {si.Stone.Id} ({si.Stone.DisplayName}) 이 usable/equip 에 있습니다. 건너뜁니다.");
                }
                else
                {
                    bool isNew = !_etc.Contains(si.Stone.Id);
                    si.StoneIsNew = isNew;
                    si.StoneAegis = isNew
                        ? AegisNamer.ForStone(si.Stone, si.Slot, _aegisTaken, out bool g1) : (_etc.GetField(si.Stone.Id, "AegisName") ?? "");
                    if (isNew && si.StoneAegis == AegisNamer.Unknown(si.Stone.Id))
                        _r.W($"AegisName 을 만들지 못해 {si.StoneAegis} 로 두었습니다 (\"{si.Stone.DisplayName}\"). 필요하면 aegisname_override.txt 로 지정하세요.");
                    if (si.StoneAegis.Length > 0) _aegisById[si.Stone.Id] = si.StoneAegis;

                    string block = BuildEtcStone(si);
                    string? old = _etc.Get(si.Stone.Id);
                    if (old != block)
                    {
                        _etc.Upsert(si.Stone.Id, block);
                        if (isNew) addS++; else updS++;
                    }
                }

                // --- 인챈트 결과 카드 (Type: Card / SubType: Enchant) ---
                if (si.Enchant != null)
                {
                    var e = si.Enchant;
                    if (_usable.Contains(e.Id) || _equip.Contains(e.Id))
                    {
                        si.EnchantAegis = (_usable.GetField(e.Id, "AegisName") ?? _equip.GetField(e.Id, "AegisName") ?? "");
                    }
                    else
                    {
                        bool isNew = !_etc.Contains(e.Id);
                        si.EnchantIsNew = isNew;
                        si.EnchantAegis = isNew
                            ? AegisNamer.ForEnchant(e, si.Slot, _aegisTaken, out bool g2) : (_etc.GetField(e.Id, "AegisName") ?? "");
                        if (si.EnchantAegis.Length > 0) _aegisById[e.Id] = si.EnchantAegis;

                        _lastReason = null;
                        string block = BuildEtcEnchant(e, si);
                        string? old = _etc.Get(e.Id);
                        if (old != block)
                        {
                            _etc.Upsert(e.Id, block);
                            if (isNew) addE++; else updE++;
                        }
                        if (isNew && !block.Contains("    Script: |"))
                            _r.W($"인챈트카드 {e.Id} \"{e.DisplayName}\" Script 수동작성 필요"
                                 + (_lastReason != null ? " — " + _lastReason : "")
                                 + $". 효과: {string.Join(" / ", e.Description.Take(2))}");
                    }
                }
                else if (si.StoneIsNew)
                {
                    _r.W($"스톤 {si.Stone.Id} \"{si.Stone.DisplayName}\" 의 인챈트 카드를 lua 에서 찾지 못했습니다. NPC 매핑 불가.");
                }
            }

            P($"      스톤    추가 {addS} / 수정 {updS}"
              + (_deadScript > 0 ? $" / 재료라 Script 제거 {_deadScript}" : ""));
            P($"      인챈트  추가 {addE} / 수정 {updE}");
            if (_prop != null)
            {
                P($"      Script  자동생성 완전 {_scriptAuto} / 일부 {_scriptPartial} / 실패 {_scriptNone}");
                if (_scriptMatch + _scriptMismatch + _scriptManual > 0)
                    P($"      기존 Script 대조   일치 {_scriptMatch} / 불일치 {_scriptMismatch} / 수동로직 {_scriptManual}"
                      + (_scriptFixed > 0 ? $" / 교체 {_scriptFixed}" : "")
                      + (_scriptMismatch > 0 ? "  (보존했습니다. 경고 목록 확인)" : ""));
                if (_missingSkills.Count > 0)
                    P($"      ※ 서버에 없는 스킬 {_missingSkills.Count}개 때문에 일부 실패: "
                      + string.Join(", ", _missingSkills.Take(15))
                      + (_missingSkills.Count > 15 ? " …" : "")
                      + "  (해당 직업이 아직 서버에 구현 안 된 상태)");
            }
            if (addS + updS + addE + updE > 0) _r.Written[_etc.Path] = _etc.Render();
        }

        /// <summary>스톤을 Etc 로 바꾸면서 떼어낸 죽은 Script 건수.</summary>
        private int _deadScript;

        private string BuildEtcStone(StoneInfo si)
        {
            int w = ParseWeight(si.Stone);

            // 기존 항목은 통째로 다시 쓰지 않는다. Trade / Flags / Script /
            // UnEquipScript 같이 손으로 넣은 값이 전부 날아가기 때문이다.
            if (_etc.Contains(si.Stone.Id))
            {
                string blk = _etc.Get(si.Stone.Id)!;
                if (_etc.GetField(si.Stone.Id, "Name") != si.Stone.DisplayName)
                    blk = PatchScalar(blk, "Name", YamlBlockDb.Scalar(si.Stone.DisplayName));
                if (_etc.GetField(si.Stone.Id, "Type") != "Etc")
                {
                    blk = PatchScalar(blk, "Type", "Etc");
                    blk = RemoveScalar(blk, "SubType");   // Etc 는 SubType 을 못 가진다
                }

                // 스톤에 붙은 Script 는 떼어낸다. 스톤은 NPC 가 재료로 먹는 아이템이라
                // 장착도 슬롯 삽입도 안 돼서 Script 가 실행될 일이 없다.
                // 효과는 인챈트 카드 쪽에 있다.
                //   6908 ASPD스톤(걸칠것) → 카드는 4807 Atk_Speed1
                // 6908 은 rAthena 원본이 Type: Card 에 Script 까지 달아놨지만, 말랑도
                // NPC 는 이걸 delitem 으로 소비하고 4807 을 꽂아준다. 같은 종류인
                // 25068 ASPD스톤(상단)은 원본도 Type: Etc 에 Script 가 없다.
                //
                // Type 을 바꾸는 순간에만 지우면 안 된다. 이미 Etc 로 바뀐 뒤에는
                // 그 분기를 안 타서 죽은 Script 가 계속 남는다.
                string noScript = RemoveBlock(blk, "Script");
                if (noScript != blk) { blk = noScript; _deadScript++; }
                if (w > 0 && _etc.GetField(si.Stone.Id, "Weight") != w.ToString())
                    blk = PatchScalar(blk, "Weight", w.ToString());
                return blk;
            }

            var sb = new StringBuilder();
            sb.Append("  - Id: ").Append(si.Stone.Id).Append('\n');
            sb.Append("    AegisName: ").Append(si.StoneAegis).Append('\n');
            sb.Append("    Name: ").Append(YamlBlockDb.Scalar(si.Stone.DisplayName)).Append('\n');
            sb.Append("    Type: Etc\n");
            if (w > 0) sb.Append("    Weight: ").Append(w).Append('\n');
            sb.Append(Trade(si.Stone.Id));
            return sb.ToString();
        }

        private string BuildEtcEnchant(LuaItem e, StoneInfo si)
        {
            // 기존 항목은 통째로 다시 쓰지 않는다.
            // UnEquipScript(hateffect ...,false) 가 날아가면 이펙트가 안 꺼진다.
            if (_etc.Contains(e.Id))
            {
                string blk = _etc.Get(e.Id)!;
                if (_etc.GetField(e.Id, "Name") != e.DisplayName)
                    blk = PatchScalar(blk, "Name", YamlBlockDb.Scalar(e.DisplayName));
                if (_etc.GetField(e.Id, "Type") != "Card")
                    blk = PatchScalar(blk, "Type", "Card");
                if (_etc.GetField(e.Id, "SubType") != "Enchant")
                    blk = PatchScalar(blk, "SubType", "Enchant");

                string? cur = _etc.GetScriptBlock(e.Id);

                // Script 가 아예 없을 때만 새로 만들어 붙인다
                if (!_o.PreserveScripts || cur == null)
                {
                    var gen = BuildEnchantScript(e, si);
                    if (gen.Length > 0)
                    {
                        // 지난 실행이 남긴 TODO 주석을 먼저 걷어낸다. 안 그러면
                        // 돌릴 때마다 같은 줄이 쌓인다. 실제로 311459
                        // "20주년 기념 이펙트" 가 똑같은 TODO 6줄까지 늘어나 있었다.
                        blk = Regex.Replace(blk, @"(?m)^    # TODO.*
?", "");
                        blk = blk.TrimEnd(NewLineChar) + NewLineChar + gen;
                    }
                }
                else
                {
                    // 보존하더라도 클라이언트 정의와 다른지는 알려준다.
                    // "기존 게 맞다" 는 보장이 없으므로 사람이 판단하게 남긴다.
                    CompareScript(e, si, cur);

                    // 옵션이 켜져 있고 교체 대상이면 Script 블록만 갈아끼운다.
                    // UnEquipScript 등 나머지 필드는 그대로 둔다.
                    if (ShouldReplace(e, cur))
                    {
                        var gen = BuildEnchantScript(e, si);
                        if (gen.Length > 0)
                        {
                            blk = blk.Replace(cur, "");
                            blk = blk.TrimEnd(NewLineChar) + NewLineChar + gen;
                        }
                    }
                }
                return blk;
            }

            var sb = new StringBuilder();
            sb.Append("  - Id: ").Append(e.Id).Append('\n');
            sb.Append("    AegisName: ").Append(si.EnchantAegis).Append('\n');
            sb.Append("    Name: ").Append(YamlBlockDb.Scalar(e.DisplayName)).Append('\n');
            sb.Append("    Type: Card\n");
            sb.Append("    SubType: Enchant\n");
            sb.Append(BuildEnchantScript(e, si));
            sb.Append(Trade(e.Id));
            return sb.ToString();
        }

        /// <summary>
        /// 비교용 정규화. 표기만 다르고 뜻이 같은 것들을 같게 만든다.
        ///   곱셈 교환      2*getskilllv("X")  ==  getskilllv("X")*2
        ///   불필요한 괄호  (a/2)              ==  a/2
        ///   크기 축약      Size_All           ==  Small + Medium + Large
        /// </summary>
        private static List<string> Canon(IEnumerable<string> lines)
        {
            var outp = new List<string>();
            foreach (string raw in lines)
            {
                string t = Regex.Replace(raw.Trim(), @"\s+", "");
                if (t.Length == 0 || t.StartsWith("Script:") || t.StartsWith("//")) continue;

                // getskilllv("X") 의 괄호는 보존해야 하니 잠시 치환
                var keep = new List<string>();
                t = Regex.Replace(t, @"getskilllv\(""[^""]+""\)", m2 =>
                {
                    keep.Add(m2.Value);
                    return "" + (keep.Count - 1) + "";
                });

                t = t.Replace("(", "").Replace(")", "");            // 나머지 괄호는 의미 없음
                t = Regex.Replace(t, @"(\d+)\*(\d+)", "$2*$1");

                for (int i = 0; i < keep.Count; i++)
                    t = t.Replace("" + i + "", keep[i]);

                // Size_All 은 세 크기를 합친 축약형이다
                var ms = Regex.Match(t, @"^(bonus2b(?:Magic)?AddSize),Size_All,(.+);$");
                if (ms.Success)
                {
                    foreach (string sz in new[] { "Size_Small", "Size_Medium", "Size_Large" })
                        outp.Add($"{ms.Groups[1].Value},{sz},{ms.Groups[2].Value};");
                    continue;
                }
                outp.Add(t);
            }
            outp.Sort(StringComparer.Ordinal);
            return outp;
        }

        /// <summary>기존 Script 와 클라이언트 정의를 대조해서 다르면 로그에 남긴다 (수정은 안 함).</summary>
        private void CompareScript(LuaItem e, StoneInfo si, string currentBlock)
        {
            var conv = _prop?.Convert(e.Id);
            if (conv == null || conv.Lines.Count == 0 || conv.Todo.Count > 0) return;

            // 조건문·지역변수가 들어간 스크립트는 클라이언트 lua 가 표현 못 하는
            // 수작업 로직이다. 줄 단위 비교가 의미 없으므로 건드리지 않는다.
            if (Regex.IsMatch(currentBlock, @"(^|[^\w])(if|else|for|while|callfunc)([^\w]|$)")
                || currentBlock.Contains(".@"))
            {
                _scriptManual++;
                return;
            }

            var cur = Canon(currentBlock.Split(NewLineChar));
            var want = Canon(conv.Lines);

            if (cur.SequenceEqual(want, StringComparer.Ordinal)) { _scriptMatch++; return; }

            // 기존 쪽이 더 구체적인 경우는 덮어쓰면 안 된다.
            // 클라이언트의 SubSFCTEquipAmount / SubSkillDelay 는 "어느 스킬인지" 를 담지 못해서
            // bonus bFixedCast 같은 전체 적용으로만 나온다. 서버가 스킬 지정형을 쓰고 있으면 그게 맞다.
            bool existingIsMoreSpecific =
                Regex.IsMatch(currentBlock, @"bSkill(FixedCast|VariableCast|Cooldown)")
                && !conv.Lines.Any(x => x.Contains("bSkillFixedCast")
                                     || x.Contains("bSkillVariableCast")
                                     || x.Contains("bSkillCooldown"));

            _scriptMismatch++;
            if (_o.FixScripts && !existingIsMoreSpecific)
            {
                _scriptFixed++;
                _r.W($"Script 교체 {e.Id} \"{e.DisplayName}\""
                     + "  이전: " + string.Join(" ", cur)
                     + "  |  적용: " + string.Join(" ", want));
            }
            else
            {
                _r.W($"Script 불일치 {e.Id} \"{e.DisplayName}\" (보존함"
                     + (existingIsMoreSpecific ? ", 기존이 더 구체적" : "") + ")"
                     + "  현재: " + string.Join(" ", cur)
                     + "  |  클라이언트: " + string.Join(" ", want));
            }
        }

        /// <summary>클라이언트 기준으로 덮어써야 하는지. CompareScript 가 판단해 둔 결과.</summary>
        private bool ShouldReplace(LuaItem e, string currentBlock)
        {
            if (!_o.FixScripts) return false;
            var conv = _prop?.Convert(e.Id);
            if (conv == null || conv.Lines.Count == 0 || conv.Todo.Count > 0) return false;
            if (Regex.IsMatch(currentBlock, @"(^|[^\w])(if|else|for|while|callfunc)([^\w]|$)")
                || currentBlock.Contains(".@")) return false;

            bool existingIsMoreSpecific =
                Regex.IsMatch(currentBlock, @"bSkill(FixedCast|VariableCast|Cooldown)")
                && !conv.Lines.Any(x => x.Contains("bSkillFixedCast")
                                     || x.Contains("bSkillVariableCast")
                                     || x.Contains("bSkillCooldown"));
            if (existingIsMoreSpecific) return false;

            return !Canon(currentBlock.Split(NewLineChar)).SequenceEqual(Canon(conv.Lines), StringComparer.Ordinal);
        }

        /// <summary>인챈트 카드의 Script / UnEquipScript 부분만 만든다.</summary>
        private string BuildEnchantScript(LuaItem e, StoneInfo si)
        {
            var sb = new StringBuilder();

            // 발자국류는 수치 효과가 아니라 이펙트다. rAthena 에 FOOTPRINT_EF_* 상수가
            // 이미 전부 있으므로 hateffect 로 그대로 구현된다.
            string? fp = FootprintEffect(e.DisplayName);
            if (fp != null)
            {
                sb.Append("    Script: |\n      hateffect(").Append(fp).Append(",true);\n");
                sb.Append("    UnEquipScript: |\n      hateffect(").Append(fp).Append(",false);\n");
                _scriptAuto++;
                return sb.ToString();
            }

            // equipmentproperties.lub 의 클라이언트 효과 정의를 rAthena bonus 로 변환
            var conv = _prop?.Convert(e.Id);
            if (conv != null && conv.Lines.Count > 0)
            {
                sb.Append("    Script: |\n");
                foreach (string l in conv.Lines) sb.Append("      ").Append(l).Append('\n');
                foreach (string t in conv.Todo) sb.Append("      // TODO ").Append(t).Append('\n');
                if (conv.Complete) _scriptAuto++; else _scriptPartial++;
                return sb.ToString();
            }

            if (conv != null)
            {
                _lastReason = conv.Reason();
                foreach (int sid in conv.MissingSkills) _missingSkills.Add(sid);
            }

            // 효과를 못 만든 신규 항목은 아이템만 넣고 내용은 주석으로 남긴다
            _scriptNone++;
            if (conv != null)
                foreach (string t in conv.Todo)
                    sb.Append("    # TODO ").Append(t).Append('\n');
            foreach (string line in e.Description.Take(6))
            {
                string t = line.Trim();
                if (t.Length == 0 || t == "_" || t.StartsWith("<NAVI>")) continue;
                sb.Append("    # TODO ").Append(t).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// 발자국 아이템 이름 → rAthena FOOTPRINT_EF_* 상수.
        /// 클라이언트 hateffectids 314종과 rAthena src/map/script.hpp 가 ID까지 일치하므로
        /// 상수 이름만 맞추면 그대로 동작한다.
        /// </summary>
        private static string? FootprintEffect(string displayName)
        {
            if (!displayName.Contains("발자국")) return null;
            string n = displayName.Replace(" ", "");

            if (n.Contains("벚꽃"))       return "FOOTPRINT_EF_BLOSSOM";
            if (n.Contains("새싹"))       return "FOOTPRINT_EF_BUD";
            if (n.Contains("꽃밭"))       return "FOOTPRINT_EF_FLOWER_GARDEN";
            if (n.Contains("푸른별"))     return "FOOTPRINT_EF_BLUESTAR";
            if (n.Contains("보라별"))     return "FOOTPRINT_EF_PURPLESTAR";
            if (n.Contains("노란별"))     return "FOOTPRINT_EF_YELLOWSTAR";
            if (n.Contains("빨간별"))     return "FOOTPRINT_EF_REDSTAR";
            if (n.Contains("강아지"))     return "FOOTPRINT_EF_DOGFOOT";
            if (n.Contains("만두"))       return "FOOTPRINT_EF_DUMPLING";
            if (n.Contains("팬더칼라"))   return "FOOTPRINT_EF_PANDA_COLOR";
            if (n.Contains("팬더"))       return "FOOTPRINT_EF_PANDA_BASIC";
            if (n.Contains("파란나비"))   return "FOOTPRINT_EF_BUTTERFLY_BLUE";
            if (n.Contains("보라나비"))   return "FOOTPRINT_EF_BUTTERFLY_PURPLE";
            if (n.Contains("노란나비"))   return "FOOTPRINT_EF_BUTTERFLY_YELLOW";
            if (n.Contains("여우"))       return "FOOTPRINT_EF_FOOTPRINT_FOX";
            if (n.Contains("버섯"))       return "FOOTPRINT_EF_FOOTPRINT_MUSHROOM";
            if (n.Contains("불새"))       return "FOOTPRINT_EF_PHOENIX";
            if (n.Contains("깃털"))       return "FOOTPRINT_EF_FEATHER";
            if (n.Contains("신성한푸른")) return "FOOTPRINT_EF_DIVINE_BLUE";
            if (n.Contains("신성한"))     return "FOOTPRINT_EF_DIVINE";
            if (n.Contains("냐르의푸른")) return "FOOTPRINT_EF_NYAR_BLUE";
            if (n.Contains("냐르의보랏")) return "FOOTPRINT_EF_NYAR_PURPLE";
            if (n.Contains("튀어오르는투슬리스")) return "FOOTPRINT_EF_DRAGON_FACE_3D";
            if (n.Contains("투슬리스"))   return "FOOTPRINT_EF_DRAGON_FACE_2D";
            if (n.Contains("ROS2025"))    return "FOOTPRINT_EF_VICTORY2025";
            return null;   // 모르는 발자국은 TODO 로 남긴다
        }

        // ── item_db_equip.yml : 의상 장비 ────────────────────────────────────

        private void WriteCostumeEquip()
        {
            P("[4b] item_db_equip.yml 갱신 (의상 장비)");
            int add = 0, upd = 0;

            foreach (var it in _lua.Values.OrderBy(x => x.Id))
            {
                if (!it.Costume) continue;
                string d = it.DescJoined;
                if (!d.Contains("의상")) continue;
                if (d.Contains("쉐도우")) continue;

                var loc = ParseCostumeLocations(d);
                if (loc.Count == 0) continue;
                if (_etc.Contains(it.Id) || _usable.Contains(it.Id))
                {
                    _r.W($"의상 {it.Id} ({it.DisplayName}) 이 etc/usable 에 있습니다. 건너뜁니다.");
                    continue;
                }

                bool isNew = !_equip.Contains(it.Id);
                string aegis = isNew
                    ? (Regex.IsMatch(it.ResourceName, @"^[A-Za-z0-9_]+$")
                        ? "C_" + it.ResourceName
                        : AegisNamer.Unknown(it.Id))
                    : (_equip.GetField(it.Id, "AegisName") ?? "");
                if (isNew && !_aegisTaken.Add(aegis))
                {
                    string b = aegis;
                    for (int n = 2; !_aegisTaken.Add(aegis); n++) aegis = b + "_" + n;
                }

                int w = ParseWeight(it);
                int lvl = ParseInt(it, @"요구\s*레벨\s*:\s*(\d+)", 1);
                string block;

                if (!isNew)
                {
                    // 기존 항목은 절대 통째로 다시 쓰지 않는다.
                    // Trade / Jobs / UnEquipScript / EquipScript / Buy 같은 손으로 넣은 값이
                    // 전부 날아가기 때문이다. lua 가 근거인 필드만 제자리에서 고친다.
                    string blk = _equip.Get(it.Id)!;

                    // 값이 실제로 다를 때만 손댄다. 따옴표 스타일만 다른 걸로
                    // 쓸데없는 diff 를 만들지 않기 위해 의미값끼리 비교한다.
                    if (_equip.GetField(it.Id, "Name") != it.DisplayName)
                        blk = PatchScalar(blk, "Name", YamlBlockDb.Scalar(it.DisplayName));

                    if (it.ClassNum > 0 && _equip.GetField(it.Id, "View") != it.ClassNum.ToString())
                        blk = PatchScalar(blk, "View", it.ClassNum.ToString());

                    if (!SameLocations(blk, loc))
                        blk = PatchLocations(blk, loc);

                    block = blk;
                }
                else
                {
                    var sb = new StringBuilder();
                    sb.Append("  - Id: ").Append(it.Id).Append('\n');
                    sb.Append("    AegisName: ").Append(aegis).Append('\n');
                    sb.Append("    Name: ").Append(YamlBlockDb.Scalar(it.DisplayName)).Append('\n');
                    sb.Append("    Type: Armor\n");
                    if (w > 0) sb.Append("    Weight: ").Append(w).Append('\n');
                    sb.Append("    Locations:\n");
                    foreach (string l in loc) sb.Append("      ").Append(l).Append(": true\n");
                    sb.Append("    ArmorLevel: 1\n");
                    sb.Append("    EquipLevelMin: ").Append(lvl).Append('\n');
                    if (it.ClassNum > 0) sb.Append("    View: ").Append(it.ClassNum).Append('\n');
                    sb.Append(Trade(it.Id));
                    block = sb.ToString();
                }
                if (_equip.Get(it.Id) != block)
                {
                    _equip.Upsert(it.Id, block);
                    if (isNew) add++; else upd++;
                }
            }

            P($"      의상장비 추가 {add} / 수정 {upd}");
            if (add + upd > 0) _r.Written[_equip.Path] = _equip.Render();
        }

        /// <summary>
        /// 블록 안의 <c>    Field: value</c> 한 줄만 교체한다.
        /// 없으면 Type 줄 바로 뒤에 끼워 넣는다. 나머지 줄은 손대지 않는다.
        /// </summary>
        private static string PatchScalar(string block, string field, string value)
        {
            string line = "    " + field + ": " + value;
            var m = Regex.Match(block, @"^    " + Regex.Escape(field) + @":[ \t]*.*$", RegexOptions.Multiline);
            if (m.Success)
                return block.Substring(0, m.Index) + line + block.Substring(m.Index + m.Length);

            var t = Regex.Match(block, @"^    Type:[ \t]*.*$", RegexOptions.Multiline);
            if (!t.Success) return block;
            int at = t.Index + t.Length;
            return block.Substring(0, at) + "\n" + line + block.Substring(at);
        }

        /// <summary>itemmoveinfov5 기준 거래제한 블록. 자료가 없으면 빈 문자열.</summary>
        private string Trade(int itemId)
        {
            if (_move == null) return "";
            string t = _move.TradeBlock(itemId);
            if (t.Length > 0) _tradeApplied++;
            return t;
        }

        /// <summary>블록에서 <c>    Field: value</c> 한 줄을 지운다.</summary>
        /// <summary>"Script: |" 처럼 여러 줄짜리 필드를 통째로 지운다.</summary>
        private static string RemoveBlock(string block, string field)
        {
            var m = Regex.Match(block,
                @"(?m)^    " + Regex.Escape(field) + @": \|
(?:      .*
?)*");
            return m.Success ? block.Remove(m.Index, m.Length) : block;
        }

        private static string RemoveScalar(string block, string field)
        {
            var m = Regex.Match(block, @"^    " + Regex.Escape(field) + @":[ 	]*.*$
?
?",
                                RegexOptions.Multiline);
            return m.Success ? block.Remove(m.Index, m.Length) : block;
        }

        /// <summary>블록의 Locations 가 이미 원하는 값과 같은지.</summary>
        private static bool SameLocations(string block, List<string> loc)
        {
            var cur = new HashSet<string>(
                Regex.Matches(block, @"^      (\w+): true\s*$", RegexOptions.Multiline)
                     .Cast<Match>().Select(m => m.Groups[1].Value)
                     .Where(x => x.StartsWith("Costume_")), StringComparer.Ordinal);
            return cur.SetEquals(loc);
        }

        /// <summary>Locations 섹션만 통째로 갈아끼운다.</summary>
        private static string PatchLocations(string block, List<string> loc)
        {
            if (loc.Count == 0) return block;

            var body = new StringBuilder("    Locations:\n");
            foreach (string l in loc) body.Append("      ").Append(l).Append(": true\n");

            var m = Regex.Match(block, @"^    Locations:[ \t]*$", RegexOptions.Multiline);
            if (!m.Success)
            {
                var t = Regex.Match(block, @"^    Type:[ \t]*.*$", RegexOptions.Multiline);
                if (!t.Success) return block;
                int at = t.Index + t.Length + 1;
                return block.Substring(0, at) + body + block.Substring(at);
            }

            // 기존 Locations 의 들여쓴 하위 줄들을 모두 걷어낸다
            int end = m.Index + m.Length;
            if (end < block.Length && block[end] == '\n') end++;
            while (end < block.Length)
            {
                int nl = block.IndexOf('\n', end);
                if (nl < 0) nl = block.Length - 1;
                string ln = block.Substring(end, nl - end + 1);
                if (!ln.StartsWith("      ")) break;
                end = nl + 1;
            }
            return block.Substring(0, m.Index) + body + block.Substring(end);
        }

        private static List<string> ParseCostumeLocations(string desc)
        {
            var outp = new List<string>();
            var m = Regex.Match(desc, @"위치\s*:\s*([^|]*)");
            if (!m.Success) return outp;
            string v = m.Group1Safe();
            if (v.Contains("걸칠것") || v.Contains("걸치는")) outp.Add("Costume_Garment");
            if (v.Contains("상")) outp.Add("Costume_Head_Top");
            if (v.Contains("중")) outp.Add("Costume_Head_Mid");
            if (v.Contains("하")) outp.Add("Costume_Head_Low");
            return outp.Distinct().ToList();
        }

        // ── 스톤 상자 ────────────────────────────────────────────────────────

        private void WriteBoxes()
        {
            P("[5/6] 스톤 상자 (item_db_usable.yml / item_group_db.yml)");
            int addU = 0, updU = 0, addG = 0;

            // ── 1단계: 대상 상자 확정 + AegisName 선점 ────────────────────
            //   그룹 구성품 안에 또 다른 스톤 상자가 들어있는 경우가 있어서
            //   (예: 상자42 안의 "3차·확장 스톤IV(걸칠것) 상자"),
            //   모든 상자의 AegisName 을 먼저 정한 뒤에 그룹을 만들어야 서로를 참조할 수 있다.
            var boxes = new List<(LuaItem box, string aegis, string gKey)>();
            var pending = new List<LuaItem>(
                _lua.Values.Where(x => ReBoxName.IsMatch(x.DisplayName)).OrderBy(x => BoxNumber(x.DisplayName)));

            // 선택된 상자들이 품고 있는 하위 스톤 상자도 끌어온다
            var queued = new HashSet<int>(pending.Select(x => x.Id));
            for (int i = 0; i < pending.Count; i++)
            {
                List<PackageEntry>? es;
                if (!_pkg.TryGetValue(pending[i].Id, out es)) continue;
                foreach (var e in es)
                {
                    if (queued.Contains(e.Id)) continue;
                    LuaItem? child;
                    if (!_lua.TryGetValue(e.Id, out child)) continue;
                    if (!child.DisplayName.Contains("스톤") || !child.DisplayName.Contains("상자")) continue;
                    if (!_pkg.ContainsKey(e.Id)) continue;
                    queued.Add(e.Id);
                    pending.Add(child);
                }
            }

            foreach (var box in pending)
            {
                int num = BoxNumber(box.DisplayName);
                string aegis, gKey;

                string? cur = _usable.GetField(box.Id, "AegisName");
                if (!string.IsNullOrEmpty(cur))
                {
                    // 기존 항목의 AegisName 을 존중한다 (다른 스크립트가 이미 그 이름을 쓰고 있다)
                    aegis = cur!;

                    // 그룹 이름은 AegisName 에서 유추하면 안 된다.
                    // 예: Stone_Top_Box(100496) 는 IG_THIRD_JOB_STONE_TOP_BOX 를 쓴다.
                    // 이미 있는 getgroupitem 대상이 정답이므로 그걸 그대로 따른다.
                    string? sc = _usable.GetScriptBlock(box.Id);
                    var mg = sc == null ? Match.Empty : Regex.Match(sc, @"getgroupitem\s*\(\s*IG_(\w+)\s*\)");
                    gKey = mg.Success ? mg.Groups[1].Value : aegis;
                }
                else
                {
                    aegis = num > 0 ? "Enchant_Stone_Box" + (num > 1 ? num.ToString() : "")
                                    : "Enchant_Stone_Box_" + box.Id;
                    if (!_aegisTaken.Add(aegis))
                    {
                        _r.W($"상자 {box.Id} \"{box.DisplayName}\" 의 AegisName {aegis} 이 이미 사용 중입니다. 건너뜁니다.");
                        continue;
                    }
                    gKey = aegis.ToUpperInvariant();
                }
                _aegisById[box.Id] = aegis;
                boxes.Add((box, aegis, gKey));
            }

            // ── 2단계: 상자 아이템 + 그룹 생성 ────────────────────────────
            foreach (var (box, aegis, gKey) in boxes)
            {
                bool newItem = !_usable.Contains(box.Id);

                var sb = new StringBuilder();
                sb.Append("  - Id: ").Append(box.Id).Append('\n');
                sb.Append("    AegisName: ").Append(aegis).Append('\n');
                sb.Append("    Name: ").Append(YamlBlockDb.Scalar(box.DisplayName)).Append('\n');
                sb.Append("    Type: Usable\n");
                // 손으로 넣은 가격/거래제한은 살려둔다
                CarryOver(sb, _usable, box.Id, new[] { "Buy", "Sell" });
                int w = ParseWeight(box);
                if (w > 0) sb.Append("    Weight: ").Append(w).Append('\n');
                sb.Append("    Flags:\n      Container: true\n");
                if (newItem) sb.Append(Trade(box.Id));
                else CarrySection(sb, _usable, box.Id, "Trade");
                sb.Append("    Script: |\n      getgroupitem(IG_").Append(gKey).Append(");\n");

                string block = sb.ToString();
                if (_usable.Get(box.Id) != block)
                {
                    _usable.Upsert(box.Id, block);
                    if (newItem) addU++; else updU++;
                }

                // --- 아이템 그룹 (packageitem.lub 실데이터 기반) ---
                if (_pkg.Count > 0 && !_group.Contains(gKey))
                {
                    string? built = BuildGroup(gKey, box);
                    if (built != null)
                    {
                        _group.Upsert(gKey, built);
                        _newGroupNames.Add("IG_" + gKey.ToUpperInvariant());
                        addG++;
                    }
                }
            }

            if (_tradeApplied > 0) P($"      거래제한 적용 {_tradeApplied}건 (신규 항목)");
            P($"      상자 아이템 추가 {addU} / 수정 {updU}");
            P($"      아이템그룹 추가 {addG}");
            if (addU + updU > 0) _r.Written[_usable.Path] = _usable.Render();
            if (addG > 0) _r.Written[_group.Path] = _group.Render();
        }

        private static int BoxNumber(string name)
        {
            var m = ReBoxName.Match(name);
            if (!m.Success) return 0;
            string d = m.Groups[1].Value;
            return d.Length == 0 ? 1 : int.Parse(d);
        }

        /// <summary>
        /// packageitem.lub 의 실제 구성표로 item_group_db.yml 그룹을 만든다.
        ///   id → Item(AegisName) / prob → Rate / group → SubGroup
        /// </summary>
        private string? BuildGroup(string gKey, LuaItem box)
        {
            List<PackageEntry>? entries;
            if (!_pkg.TryGetValue(box.Id, out entries) || entries.Count == 0)
            {
                _r.W($"{gKey}: packageitem 에 상자 {box.Id} 구성표가 없어 그룹을 만들지 못했습니다.");
                return null;
            }

            int unresolved = 0;
            var bySub = new SortedDictionary<int, List<(string aegis, int rate)>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var e in entries)
            {
                string? aegis;
                if (!_aegisById.TryGetValue(e.Id, out aegis) || string.IsNullOrEmpty(aegis))
                {
                    unresolved++;
                    _r.W($"{gKey}: 구성품 {e.Id} \"{e.Name}\" 이 DB에 없어 제외했습니다.");
                    continue;
                }
                int sub = e.Group > 0 ? e.Group : 1;
                string dedupe = sub + "/" + aegis;
                if (!seen.Add(dedupe)) continue;

                List<(string, int)>? l;
                if (!bySub.TryGetValue(sub, out l)) bySub[sub] = l = new List<(string, int)>();
                l.Add((aegis!, e.Prob > 0 ? e.Prob : 100));
            }

            if (bySub.Count == 0)
            {
                _r.W($"{gKey}: 해석 가능한 구성품이 없어 그룹을 생성하지 않았습니다.");
                return null;
            }
            _r.L($"      {gKey}: 구성품 {bySub.Sum(x => x.Value.Count)}종 / 서브그룹 {bySub.Count}개" +
                 (unresolved > 0 ? $" (미해결 {unresolved}종 제외)" : ""));

            var sb = new StringBuilder();
            sb.Append("  - Group: ").Append(gKey).Append('\n');
            sb.Append("    SubGroups:\n");
            foreach (var kv in bySub)
            {
                sb.Append("      - SubGroup: ").Append(kv.Key).Append('\n');
                sb.Append("        List:\n");
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    sb.Append("          - Index: ").Append(i).Append('\n');
                    sb.Append("            Item: ").Append(kv.Value[i].aegis).Append('\n');
                    sb.Append("            Rate: ").Append(kv.Value[i].rate).Append('\n');
                }
            }
            return sb.ToString();
        }

        // ── item_combos.yml : 인챈트 세트 효과 ───────────────────────────────

        /// <summary>
        /// equipmentproperties.lub 의 Combiitem 테이블 → item_combos.yml.
        ///
        ///   [2000003735] = { Item = { 314848, 314852 },
        ///                    OnStartEquip = function() AddDamage_SKID(1, 6562, 10) end }
        ///
        /// "~와 함께 장착 시" 로 설명되는 효과가 이것이다. 아이템 스크립트가 아니라
        /// 세트 효과라서 item_combos.yml 로 나가야 한다.
        ///
        /// 범위는 이 툴이 다루는 인챈트 카드끼리의 조합으로 한정한다.
        /// (전체 4천여 건을 건드리면 이 툴의 소관을 벗어난다)
        /// </summary>
        private void WriteCombos()
        {
            if (_prop == null || _prop.Combos.Count == 0)
            {
                _r.W("equipmentproperties.lub 이 없어 세트 효과를 만들 수 없습니다.");
                return;
            }

            string path = Path.Combine(DbRe, "item_combos.yml");
            if (!File.Exists(path)) { _r.W("db/re/item_combos.yml 을 찾지 못했습니다."); return; }

            // 이 툴이 관리하는 인챈트 카드 ID
            var mine = new HashSet<int>(_stones.Where(s => s.Enchant != null).Select(s => s.Enchant!.Id));

            string text = DbText.Read(path).Replace("\r\n", "\n");

            // 이미 있는 조합은 건너뛴다. AegisName 집합으로 비교한다.
            var existing = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(text, @"^      - Combo:\n((?:          - .*\n)+)", RegexOptions.Multiline))
            {
                var names = Regex.Matches(m.Groups[1].Value, @"^          - (\S+)", RegexOptions.Multiline)
                                 .Cast<Match>().Select(x => x.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal);
                existing.Add(string.Join("|", names));
            }

            var sb = new StringBuilder();
            int added = 0, skipped = 0;

            foreach (var kv in _prop.Combos.OrderBy(x => x.Key))
            {
                var def = kv.Value;
                if (!def.Items.All(mine.Contains)) continue;

                var names = new List<string>();
                bool ok = true;
                foreach (int id in def.Items)
                {
                    string? a;
                    if (!_aegisById.TryGetValue(id, out a) || string.IsNullOrEmpty(a)) { ok = false; break; }
                    names.Add(a!);
                }
                if (!ok) continue;

                string key = string.Join("|", names.OrderBy(x => x, StringComparer.Ordinal));
                if (!existing.Add(key)) { skipped++; continue; }

                // 세트효과는 제련도를 부위별로 읽는다
                var conv = _prop.ConvertCombo(def.Body);
                if (conv == null || conv.Lines.Count == 0)
                {
                    _r.W($"세트효과 {string.Join(" + ", names)} 변환 실패 — {conv?.Reason() ?? "정의 없음"}");
                    continue;
                }

                sb.Append("  - Combos:\n      - Combo:\n");
                for (int i = 0; i < names.Count; i++)
                    sb.Append("          - ").Append(names[i]).Append("    # ").Append(def.Items[i]).Append('\n');
                sb.Append("    Script: |\n");
                foreach (string l in conv.Lines) sb.Append("      ").Append(l).Append('\n');
                foreach (string t in conv.Todo) sb.Append("      // TODO ").Append(t).Append('\n');
                added++;
            }

            P($"      세트효과 추가 {added} / 이미있음 {skipped}");
            if (added > 0)
            {
                if (!text.EndsWith("\n")) text += "\n";
                _r.Written[path] = text + sb.ToString();
            }
        }

        // ── src/map 상수 ────────────────────────────────────────────────────

        private void WriteSrcConstants()
        {
            if (_newGroupNames.Count == 0)
            {
                P("      src: 새 아이템그룹이 없어 상수 추가 불필요");
                return;
            }

            string hpp = Path.Combine(SrcMap, "itemdb.hpp");
            string cst = Path.Combine(SrcMap, "script_constants.hpp");
            if (!File.Exists(hpp) || !File.Exists(cst))
            {
                _r.W("src/map/itemdb.hpp 또는 script_constants.hpp 를 찾지 못했습니다.");
                return;
            }

            // itemdb.cpp 의 ItemGroupDatabase 는 "IG_" + Group 이름을 script_get_constant 로
            // 찾는다. 상수를 넣지 않으면 새 그룹은 로딩 단계에서 통째로 무시된다.
            var names = _newGroupNames.Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();

            // itemdb.hpp : enum e_item_group 의 IG_MAX 바로 앞에 삽입
            string hRaw = File.ReadAllText(hpp, LuaItemInfo.Cp949);
            string h = hRaw.Replace("\r\n", "\n");
            var add = names.Where(n => !Regex.IsMatch(h, @"^\s*" + Regex.Escape(n) + @"\s*,\s*$", RegexOptions.Multiline)).ToList();
            if (add.Count > 0)
            {
                var mMax = Regex.Match(h, @"^([ \t]*)IG_MAX[ \t]*$", RegexOptions.Multiline);
                if (!mMax.Success) { _r.W("itemdb.hpp 에서 IG_MAX 를 찾지 못했습니다."); }
                else
                {
                    string indent = mMax.Groups[1].Value;
                    string ins = string.Concat(add.Select(n => indent + n + ",\n"));
                    h = h.Substring(0, mMax.Index) + ins + h.Substring(mMax.Index);
                    // 원본이 CRLF 면 되돌린다 (core.autocrlf=true 인 저장소라
                    // LF 로 저장하면 손대지 않은 줄까지 전부 diff 에 뜬다)
                    _r.Written[hpp] = hRaw.Contains("\r\n") ? h.Replace("\n", "\r\n") : h;
                    P($"      src/map/itemdb.hpp: 상수 {add.Count}개 추가 ({string.Join(", ", add)})");
                }
            }

            // script_constants.hpp : 마지막 ENCHANT_STONE_BOX export 뒤에 삽입
            string cRaw = File.ReadAllText(cst, LuaItemInfo.Cp949);
            string c = cRaw.Replace("\r\n", "\n");
            var add2 = names.Where(n => !c.Contains("export_constant(" + n + ")")).ToList();
            if (add2.Count > 0)
            {
                var all = Regex.Matches(c, @"^([ \t]*)export_constant\(IG_ENCHANT_STONE_BOX\d*\);[ \t]*$", RegexOptions.Multiline);
                if (all.Count == 0) { _r.W("script_constants.hpp 에서 기존 IG_ENCHANT_STONE_BOX export 를 찾지 못했습니다."); }
                else
                {
                    var last = all[all.Count - 1];
                    string indent = last.Groups[1].Value;
                    int at = last.Index + last.Length;
                    if (at < c.Length && c[at] == '\n') at++;
                    string ins = string.Concat(add2.Select(n => indent + "export_constant(" + n + ");\n"));
                    c = c.Substring(0, at) + ins + c.Substring(at);
                    _r.Written[cst] = cRaw.Contains("\r\n") ? c.Replace("\n", "\r\n") : c;
                    P($"      src/map/script_constants.hpp: export {add2.Count}개 추가");
                }
            }
        }

        // ── NPC 매핑 ────────────────────────────────────────────────────────

        /// <summary>
        /// 말랑도 의상 NPC 에 "스톤 → 인챈트 카드" 매핑을 채운다.
        ///
        /// 파일 형식이 두 가지다.
        ///
        ///   (1) rAthena 기본 : setarray .@stone_id[0], 6636, 4700, ... ;
        ///   (2) 문자열 분해형 : setarray .raw_stone_0_0$[0], "6636|4700|STR + 1을", ... ;
        ///
        /// (2) 는 OnInit 에서 explode(…, "|") 로 쪼개 .stone_id_N_M / .stone_card_N_M /
        /// .stone_desc_N_M$ 에 넣어 쓴다. 예전에는 (1) 만 찾았기 때문에 (2) 인 파일에서는
        /// 배열을 못 찾고 아무것도 안 한 채 조용히 끝났다. 경고조차 안 났다.
        ///
        /// 대사(mes)는 건드리지 않는다. 배열 안의 항목만 늘린다.
        /// </summary>
        private void WriteNpc()
        {
            if (!File.Exists(NpcFile))
            {
                _r.W("npc/re/merchants/malangdo_costume.txt 를 찾지 못했습니다.");
                return;
            }

            string orig = DbText.Read(NpcFile);

            // 이 파일은 CRLF 다. 줄바꿈을 바꿔 저장하면 1,900줄이 통째로 diff 에 뜬다.
            bool crlf = orig.Contains("\r\n");
            string t = orig.Replace("\r\n", "\n");
            int total = 0;

            bool hasSanta = Regex.IsMatch(t, @"setarray\s+\.raw_(stone|garment|effect)_");
            bool hasRathena = Regex.IsMatch(t, @"setarray\s+\.@(stone_id|data\$)\[0\],");

            NpcFormat style = _o.NpcStyle;
            if (style == NpcFormat.Auto)
                style = hasSanta ? NpcFormat.Santa
                      : hasRathena ? NpcFormat.Rathena : NpcFormat.Auto;

            if (style == NpcFormat.Santa)
            {
                if (!hasSanta) { _r.W("NPC: Santa 형식을 골랐는데 파일에 .raw_* 배열이 없습니다."); return; }
                P("      형식: Santa (한글 커스텀본)");
                t = WriteNpcRaw(t, ref total);
            }
            else if (style == NpcFormat.Rathena)
            {
                if (!hasRathena) { _r.W("NPC: rAthena 형식을 골랐는데 파일에 .@stone_id 배열이 없습니다."); return; }
                P("      형식: rAthena (영문 원본)");
                t = WriteNpcPlain(t, ref total);
            }
            else
            {
                _r.W("NPC: 아는 배열 형식이 아닙니다. 아무것도 바꾸지 않았습니다.");
                return;
            }

            P($"      NPC 매핑 추가 {total}건");
            if (total > 0) _r.Written[NpcFile] = crlf ? t.Replace("\n", "\r\n") : t;
        }

        /// <summary>슬롯·종류별로 어느 배열에 넣을지. 한 항목이 배열 여러 개에 들어갈 수 있다.</summary>
        private static readonly (StoneSlot Slot, bool Effect, string[] Arrays)[] RawTargets =
        {
            // 아베르 드 도쉬(상/중/하단) + 구르지오 구르마니(이펙트 전용 NPC) 가
            // 같은 이펙트 데이터를 각자 배열로 들고 있다. 그래서 둘 다 채운다.
            (StoneSlot.Top,    false, new[] { ".raw_stone_0_0$" }),
            (StoneSlot.Top,    true,  new[] { ".raw_stone_0_1$", ".raw_effect_0$" }),
            (StoneSlot.Middle, false, new[] { ".raw_stone_1_0$" }),
            (StoneSlot.Middle, true,  new[] { ".raw_stone_1_1$", ".raw_effect_1$" }),
            (StoneSlot.Bottom, false, new[] { ".raw_stone_2_0$" }),
            (StoneSlot.Bottom, true,  new[] { ".raw_stone_2_1$", ".raw_effect_2$" }),

            // 레이스 라 자드. 걸칠것은 일반/이펙트가 배열이 갈리고, 듀얼은 하나뿐이다.
            (StoneSlot.Robe,   false, new[] { ".raw_garment_0$" }),
            (StoneSlot.Robe,   true,  new[] { ".raw_garment_3$" }),
            (StoneSlot.Dual,   false, new[] { ".raw_garment_1$" }),
            (StoneSlot.Dual,   true,  new[] { ".raw_garment_1$" }),
        };

        /// <summary>
        /// 헤이담 펠로우의 스톤 상자 목록($@hd_box_list)을 이어 붙인다.
        ///
        ///     setarray $@hd_box_list[0],
        ///     22826, ... , 105518;          ← 상자4 ~ 상자41
        ///
        /// 지금 있는 것 중 가장 큰 번호보다 뒤에 나온 상자만 덧붙인다.
        /// 앞쪽에 빠진 번호(1·2·3)는 일부러 안 넣은 것으로 보고 건드리지 않는다.
        /// 순서를 바꾸거나 빼지도 않는다. $@hd_item_list_&lt;i&gt; 가 같은 자리를
        /// 가리키기 때문에 순서가 밀리면 엉뚱한 의상이 엉뚱한 상자로 바뀐다.
        ///
        /// 짝이 되는 의상 목록은 만들지 않는다. "어떤 의상을 내면 이 상자를
        /// 주는가" 는 클라이언트에 없는 서버 컨텐츠다. 그래서 상자만 넣고
        /// 무엇이 비었는지 경고로 남긴다. 배열이 없으면 getarraysize 가 0 이라
        /// 그 상자는 그냥 건너뛰어진다 — 잘못 동작하지는 않는다.
        /// </summary>
        private string SyncBoxList(string t, ref int total)
        {
            var m = Regex.Match(t, @"(setarray\s+\$@hd_box_list\[0\]\s*,)(.*?);", RegexOptions.Singleline);
            if (!m.Success) return t;

            var have = new List<int>();
            foreach (Match d in Regex.Matches(m.Groups[2].Value, @"\d+")) have.Add(int.Parse(d.Value));
            if (have.Count == 0) return t;

            // 아이템 번호 → 상자 번호
            var num = new Dictionary<int, int>();
            foreach (var it in _lua.Values)
            {
                int n = BoxNumber(it.DisplayName);
                if (n > 0) num[it.Id] = n;
            }

            int max = 0;
            foreach (int id in have) { int n; if (num.TryGetValue(id, out n) && n > max) max = n; }
            if (max == 0) return t;

            var add = num.Where(kv => kv.Value > max && !have.Contains(kv.Key))
                         .OrderBy(kv => kv.Value).ToList();

            // 짝이 되는 의상 목록이 없으면 상자를 넣지 않는다.
            //
            // $@hd_item_list_<i> 는 두 방향에 모두 쓰인다.
            //   냥다래 20개 → 그 배열에서 의상 하나를 뽑아 준다 (F_GiveHaedamCostume)
            //   그 의상을 다시 내면 $@hd_box_list[i] 상자를 준다
            // 상자만 늘리면 $@hd_total_boxes 가 커져서 rand() 가 빈 자리를 뽑고,
            // F_GiveHaedamCostume 이 0 을 돌려준다. 그런데 호출부는 이미
            // delitem 으로 냥다래를 회수한 뒤라 손님이 20개를 그냥 잃는다.
            int slot = have.Count;
            var ready = new List<KeyValuePair<int, int>>();
            foreach (var kv in add)
            {
                if (!Regex.IsMatch(t, @"setarray\s+\$@hd_item_list_" + slot + @"\[0\]"))
                {
                    _r.W($"NPC 상자목록: 상자{kv.Value}({kv.Key}) 를 넣지 않았습니다. " +
                         $"짝이 되는 $@hd_item_list_{slot} 이 없어서 그대로 넣으면 " +
                         "냥다래 교환에서 빈 자리가 뽑혀 손님이 냥다래만 잃습니다. " +
                         "교환에 쓸 의상 목록을 채운 뒤 다시 돌리세요.");
                    continue;
                }
                ready.Add(kv);
                slot++;
            }
            add = ready;
            if (add.Count == 0) return t;

            var sb = new StringBuilder(m.Groups[2].Value.TrimEnd());
            foreach (var kv in add)
            {
                sb.Append(",\n\t").Append(kv.Key);
                total++;
            }
            _r.L($"      상자목록 {add.Count}개 추가 (상자{add[0].Value} ~ 상자{add[add.Count - 1].Value})");

            return t.Substring(0, m.Groups[2].Index) + sb + t.Substring(m.Groups[2].Index + m.Groups[2].Length);
        }

        private string WriteNpcRaw(string t, ref int total)
        {
            t = SyncBoxList(t, ref total);

            // 짝 배열 맞추기를 먼저 한다. 한쪽에 이미 있는 이펙트는 그 표기를 그대로
            // 가져오게 되고, 뒤이은 추가에서 중복으로 걸러진다. 순서가 반대면 같은
            // 이펙트가 NPC 마다 다른 이름으로 뜬다 ("그린플로어이펙트" / "그린 플로어 이펙트").
            t = SyncEffectArrays(t, ref total);

            foreach (var (slot, effect, arrays) in RawTargets)
            {
                var target = _stones.Where(s => s.Slot == slot && IsEffectStone(s) == effect
                                             && s.Enchant != null).ToList();
                if (target.Count == 0) continue;

                foreach (string arr in arrays)
                    t = InsertRawArray(t, arr, target, ref total);
            }

            // 새로 넣은 것 때문에 다시 어긋날 수 있으니 한 번 더 맞춘다.
            t = SyncEffectArrays(t, ref total);
            return t;
        }

        /// <summary>같은 이펙트를 배열 두 개가 나눠 갖고 있다. 한쪽에만 있는 걸 반대쪽에 채운다.</summary>
        private static readonly (string A, string B)[] EffectPairs =
        {
            (".raw_stone_0_1$", ".raw_effect_0$"),
            (".raw_stone_1_1$", ".raw_effect_1$"),
            (".raw_stone_2_1$", ".raw_effect_2$"),
        };

        private string SyncEffectArrays(string t, ref int total)
        {
            foreach (var (a, b) in EffectPairs)
            {
                var ea = ReadRawEntries(t, a);
                var eb = ReadRawEntries(t, b);
                if (ea == null || eb == null) continue;

                var ida = new HashSet<int>(ea.Select(RawId));
                var idb = new HashSet<int>(eb.Select(RawId));

                t = AppendRawEntries(t, a, eb.Where(x => !ida.Contains(RawId(x))), ref total);
                t = AppendRawEntries(t, b, ea.Where(x => !idb.Contains(RawId(x))), ref total);
            }
            return t;
        }

        private static int RawId(string entry)
        {
            int id;
            string[] p = entry.Split('|');
            return p.Length > 0 && int.TryParse(p[0], out id) ? id : 0;
        }

        /// <summary>배열 항목을 원문 그대로 읽는다. 배열이 없으면 null.</summary>
        private static List<string>? ReadRawEntries(string text, string arrName)
        {
            var m = Regex.Match(text,
                @"setarray\s+" + Regex.Escape(arrName) + @"\[0\],(.*?);", RegexOptions.Singleline);
            if (!m.Success) return null;
            return Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\"")
                        .Cast<Match>().Select(x => x.Groups[1].Value)
                        .Where(x => x.Length > 0).ToList();
        }

        private string AppendRawEntries(string text, string arrName, IEnumerable<string> add, ref int total)
        {
            var extra = add.ToList();
            if (extra.Count == 0) return text;

            var m = Regex.Match(text,
                @"setarray\s+" + Regex.Escape(arrName) + @"\[0\],(.*?);", RegexOptions.Singleline);
            if (!m.Success) return text;

            var entries = ReadRawEntries(text, arrName)!;
            entries.AddRange(extra);

            var sb = new StringBuilder();
            sb.Append("setarray ").Append(arrName).Append("[0],\n");
            for (int i = 0; i < entries.Count; i++)
                sb.Append("\t\t\"").Append(entries[i]).Append('\"')
                  .Append(i == entries.Count - 1 ? ";" : ",\n");

            total += extra.Count;
            return text.Substring(0, m.Index) + sb + text.Substring(m.Index + m.Length);
        }

        /// <summary>수치가 아니라 화면 이펙트를 붙여주는 스톤인가.</summary>
        private static bool IsEffectStone(StoneInfo s)
        {
            string n = s.Stone.DisplayName + " " + (s.Enchant != null ? s.Enchant.DisplayName : "");
            return n.Contains("이펙트") || n.Contains("발자국");
        }

        /// <summary>
        /// desc 뒤에 목적격 조사가 붙어야 하는 배열인지.
        ///
        /// 대사가 배열마다 다르다.
        ///   .raw_stone_N_0$ : mes … + .@desc$ + " 부여합니다."   → "STR + 1을"    (조사 포함)
        ///   .raw_stone_N_1$ : mes … + .@desc$ + "를 부여합니다." → "트윙클이펙트" (조사 없음)
        ///   .raw_garment_*$ : mes … + .@desc$ + " 부여합니다."   → "ASPD +1을"    (조사 포함)
        ///   .raw_effect_N$  : 메뉴 라벨로만 쓴다                 → "트윙클이펙트" (조사 없음)
        ///
        /// 현재 데이터 401건이 이 규칙에 100% 맞는다(조사 포함 378 / 없음 23).
        /// </summary>
        private static bool NeedsParticle(string arr)
        {
            if (arr.StartsWith(".raw_effect")) return false;
            if (Regex.IsMatch(arr, @"^\.raw_stone_\d_1\$$")) return false;
            return true;
        }

        /// <summary>배열 하나를 통째로 다시 쓴다. 기존 항목은 원문 그대로 둔다.</summary>
        private string InsertRawArray(string text, string arrName, List<StoneInfo> items, ref int total)
        {
            var m = Regex.Match(text,
                @"setarray\s+" + Regex.Escape(arrName) + @"\[0\],(.*?);", RegexOptions.Singleline);
            if (!m.Success) return text;   // 이 파일에 없는 배열이면 그냥 넘어간다

            var entries = new List<string>();
            var have = new HashSet<int>();
            foreach (Match e in Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\""))
            {
                string v = e.Groups[1].Value;
                if (v.Length == 0) continue;      // 자리만 채워둔 빈 항목은 버린다
                entries.Add(v);
                int id;
                string[] p = v.Split('|');
                if (p.Length > 0 && int.TryParse(p[0], out id)) have.Add(id);
            }

            bool particle = NeedsParticle(arrName);
            int added = 0;
            foreach (var s in items)
            {
                if (have.Contains(s.Stone.Id)) continue;
                string d = RawDesc(s, particle);
                if (d.Length == 0) continue;
                entries.Add(s.Stone.Id + "|" + s.Enchant!.Id + "|" + d);
                have.Add(s.Stone.Id);
                added++;
            }
            if (added == 0) return text;

            var sb = new StringBuilder();
            sb.Append("setarray ").Append(arrName).Append("[0],\n");
            for (int i = 0; i < entries.Count; i++)
                sb.Append("\t\t\"").Append(entries[i]).Append('"')
                  .Append(i == entries.Count - 1 ? ";" : ",\n");

            total += added;
            return text.Substring(0, m.Index) + sb + text.Substring(m.Index + m.Length);
        }

        private static readonly Regex ReSlotSuffix =
            new Regex(@"\s*\((상단|중단|하단|걸칠것|듀얼)\)\s*$");
        private static readonly Regex ReColorCode = new Regex(@"\^[0-9a-fA-F]{6}");

        /// <summary>배열 항목의 세 번째 칸(설명)을 만든다.</summary>
        private static string RawDesc(StoneInfo s, bool particle)
        {
            var en = s.Enchant!;

            // 이펙트 메뉴는 이름을 그대로 보여준다. 조사도 안 붙는다.
            if (!particle)
                return Sanitize(ReSlotSuffix.Replace(en.DisplayName, ""));

            string line = en.Description.FirstOrDefault(
                x => x.Trim().Length > 0 && !x.StartsWith("<NAVI>")) ?? "";
            line = Sanitize(line);
            if (line.Length == 0) line = Sanitize(ReSlotSuffix.Replace(en.DisplayName, ""));
            line = line.TrimEnd('.', ' ');
            if (line.Length == 0) return "";
            return line + Particle(line);
        }

        /// <summary>배열이 "id|card|desc" 라 구분자와 따옴표는 못 들어간다.</summary>
        private static string Sanitize(string s)
        {
            s = ReColorCode.Replace(s, "");
            s = s.Replace('"', '\'').Replace('|', '/');
            s = Regex.Replace(s, @"\s+", " ");
            return s.Trim();
        }

        /// <summary>마지막 글자를 보고 목적격 조사를 고른다.</summary>
        private static string Particle(string s)
        {
            char c = s[s.Length - 1];

            if (c >= 0xAC00 && c <= 0xD7A3)
                return (c - 0xAC00) % 28 == 0 ? "를" : "을";

            // 숫자는 읽은 소리로 판단한다. 1(일)·50(오십) 은 받침이 있어 "을",
            // 2(이)·9(구) 는 없어서 "를" 이다. 기존 데이터도 그렇게 되어 있다.
            if (c >= '0' && c <= '9')
                return "0134678".IndexOf(c) >= 0 ? "을" : "를";

            return "를";   // %, ) 같은 기호
        }

        /// <summary>rAthena 기본 형식. setarray .@stone_id[0], … / setarray .@data$[0], …</summary>
        private string WriteNpcPlain(string t, ref int total)
        {
            // 상단/중단/하단 : setarray .@stone_id[0], (등장 순서대로 Top, Middle, Bottom)
            var arrays = Regex.Matches(t, @"setarray\s+\.@stone_id\[0\],", RegexOptions.None);
            var slotOrder = new[] { StoneSlot.Top, StoneSlot.Middle, StoneSlot.Bottom };

            // 뒤에서부터 삽입해야 앞쪽 인덱스가 안 밀린다
            for (int i = Math.Min(arrays.Count, 3) - 1; i >= 0; i--)
            {
                var target = _stones.Where(s => s.Slot == slotOrder[i] && s.Enchant != null
                                             && s.StoneAegis.Length > 0 && s.EnchantAegis.Length > 0).ToList();
                t = InsertIntoArray(t, arrays[i].Index, target, false, ref total);
            }

            // 걸칠것 : setarray .@data$[0],  (id, enchant, "설명" 3개 묶음)
            var mRobe = Regex.Match(t, @"setarray\s+\.@data\$\[0\],");
            if (mRobe.Success)
            {
                var target = _stones.Where(s => (s.Slot == StoneSlot.Robe || s.Slot == StoneSlot.Dual)
                                             && s.Enchant != null && s.StoneAegis.Length > 0 && s.EnchantAegis.Length > 0).ToList();
                t = InsertIntoArray(t, mRobe.Index, target, true, ref total);
            }

            if (arrays.Count == 0 && !mRobe.Success)
                _r.W("NPC 파일에서 스톤 배열을 찾지 못했습니다. 형식이 다른 것 같습니다.");

            return t;
        }

        /// <summary>배열 끝(';')을 찾아 그 앞에 새 항목을 끼워 넣는다. 이미 있는 스톤 ID 는 건너뛴다.</summary>
        private string InsertIntoArray(string text, int arrayStart, List<StoneInfo> items, bool withDesc, ref int count)
        {
            int semi = text.IndexOf(';', arrayStart);
            if (semi < 0) { _r.W("NPC 배열의 끝(;)을 찾지 못했습니다."); return text; }

            string body = text.Substring(arrayStart, semi - arrayStart);
            var existing = new HashSet<int>();
            foreach (Match m in Regex.Matches(body, @"(?<!\d)(\d{3,})\s*,"))
                existing.Add(int.Parse(m.Groups[1].Value));

            var add = items.Where(s => !existing.Contains(s.Stone.Id)).ToList();
            if (add.Count == 0) return text;

            // 마지막 항목 줄의 들여쓰기를 그대로 따라간다
            int lineStart = body.LastIndexOf('\n');
            string indent = "\t\t\t";
            if (lineStart >= 0)
            {
                string lastLine = body.Substring(lineStart + 1);
                var mi = Regex.Match(lastLine, @"^[\t ]*");
                if (mi.Value.Length > 0) indent = mi.Value;
            }

            // ';' 뒤에는 보통 그 줄의 주석이 이어진다.
            //   1000305, 310266;	// WanderMinsStone_Top2	WandMinst_Top2
            // 주석 앞의 ';' 만 ',' 로 바꾸고, 새 항목은 "그 줄 전체" 다음에 넣어야 한다.
            // ';' 자리에 그냥 끼워넣으면 종결자가 주석 안으로 들어가 배열이 안 닫힌다.
            int lineEnd = text.IndexOf('\n', semi);
            if (lineEnd < 0) lineEnd = text.Length;

            var sb = new StringBuilder();
            sb.Append(text, 0, semi).Append(',');            // 기존 마지막 항목 → ','
            sb.Append(text, semi + 1, lineEnd - semi - 1);   // 그 줄의 원래 주석 유지
            sb.Append('\n');

            for (int i = 0; i < add.Count; i++)
            {
                var s = add[i];
                sb.Append(indent).Append(s.Stone.Id).Append(", ").Append(s.Enchant!.Id);
                if (withDesc)
                {
                    string d = s.Enchant!.Description.FirstOrDefault(x => x.Trim().Length > 0 && !x.StartsWith("<NAVI>"))
                               ?? s.Stone.DisplayName;
                    sb.Append(", \"").Append(d.Trim().Replace("\"", "'")).Append('"');
                }
                // 마지막 항목만 ';' 로 닫는다. 반드시 주석보다 앞에 와야 한다.
                sb.Append(i == add.Count - 1 ? ';' : ',');
                sb.Append("\t// ").Append(s.StoneAegis).Append('\t').Append(s.EnchantAegis);
                if (i < add.Count - 1) sb.Append('\n');
            }
            sb.Append(text, lineEnd, text.Length - lineEnd);

            count += add.Count;
            return sb.ToString();
        }

        // ── 잡다한 파서 ─────────────────────────────────────────────────────

        private static int ParseWeight(LuaItem it)
        {
            var m = Regex.Match(it.DescJoined, @"무게\s*:\s*([\d.]+)");
            if (!m.Success) return 0;
            double v;
            if (!double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Any,
                                 System.Globalization.CultureInfo.InvariantCulture, out v)) return 0;
            return (int)Math.Round(v * 10.0);
        }

        private static int ParseInt(LuaItem it, string pattern, int def)
        {
            var m = Regex.Match(it.DescJoined, pattern);
            return m.Success ? int.Parse(m.Groups[1].Value) : def;
        }

        private static void CarryOver(StringBuilder sb, YamlBlockDb db, int id, string[] fields)
        {
            foreach (string f in fields)
            {
                string? v = db.GetField(id, f);
                if (!string.IsNullOrEmpty(v)) sb.Append("    ").Append(f).Append(": ").Append(v).Append('\n');
            }
        }

        private static void CarrySection(StringBuilder sb, YamlBlockDb db, int id, string section)
        {
            string? b = db.Get(id);
            if (b == null) return;
            var m = Regex.Match(b, @"^    " + Regex.Escape(section) + @":\s*$", RegexOptions.Multiline);
            if (!m.Success) return;

            var lines = b.Split('\n');
            int start = b.Substring(0, m.Index).Split('\n').Length - 1;
            sb.Append(lines[start]).Append('\n');
            for (int i = start + 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("      ")) sb.Append(lines[i]).Append('\n');
                else break;
            }
        }
    }

    internal static class MatchExt
    {
        public static string Group1Safe(this Match m) => m.Success ? m.Groups[1].Value : "";
    }
}
