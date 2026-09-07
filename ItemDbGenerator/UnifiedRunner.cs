using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>통합 실행 옵션.</summary>
    public sealed class UnifiedOptions
    {
        public string RathenaRoot = "";
        public string LuaPath = "";
        public string PackagePath = "";
        public string EquipPropPath = "";
        public string NameTblPath = "";
        public string MoveInfoPath = "";
        public string SlotCntPath = "";
        public string GrfPath = "";
        public string LaphineUpgradePath = "";
        public string LaphineSynthPath = "";
        public string MobNamePath = "";
        public string SkillDescPath = "";
        public string ApiKey = "";

        // ── 의상 단계 (CostumeDbGenerator 로직) ──
        public bool DoStones = true;        // 의상 스톤 + 인챈트 카드
        public bool DoBoxes = true;         // 스톤 상자 + 아이템그룹
        public bool DoSrc = true;           // IG_ 상수
        public bool DoRandOpt;
        public bool DoBuffStatus;      // 11단계 소모품 버프 상태이상              // 랜덤옵션 그룹 (gnjoy 확률표)
        public bool DoNpcRathena;           // 말랑도 NPC — rAthena 영문 원본 형식 (선택)
        public bool DoNpcSanta;             // 말랑도 NPC — Santa 한글 커스텀 형식 (선택)
        public bool DoCostumeEquip;         // 의상 장비 (선택)
        public bool DoCostumeCombos;        // 의상 세트효과 (선택)

        // ── 일반 아이템 단계 ──
        public bool DoImport = true;        // 누락 아이템 전체
        public bool DoCombos = true;        // 세트효과
        public bool UseApi;                 // divine-pride 보조조회

        // ── 기존 엔트리 교정 (선택) ──
        public bool DoRepair;
        public bool DoSkill;                // 아이템이 쓰는데 서버에 없는 스킬 보충
        public string SkillIdPath = "";     // skillinfoz/skillid.lub
        public string SkillInfoPath = "";   // skillinfoz/skillinfolist.lub

        // ── 라피네 상자 (선택) ──
        public bool DoLaphine;

        // ── 라피네 보상표 (선택) ──
        public bool DoGnjoy;
        public bool GnjoyRefresh;

        // ── 모자 효과 상수 (선택) ──
        public bool DoHatEffect;
        public string HatEffectPath = "";
        public bool DoReform;
        public string ReformPath = "";

        // ── 한글화 (선택) ──
        public bool DoKorItem;              // item_db  Name
        public bool DoKorMob;               // mob_db   Name
        public bool DoKorSkill;             // skill_db Description
        // 이름을 한글로 바꿔놓고 영문 원본을 주석으로 남기면 줄만 늘어난다.
        // 이름은 루아에서 언제든 다시 뽑을 수 있으므로 기본은 안 남긴다.
        // 남기려면 --kor-keep-original.
        public bool KorKeepOriginal = false;

        public bool PreserveScripts = true;
        public bool FixScripts;             // 기존 Script 가 클라이언트와 다르면 교체
        public bool Backup = true;
        public bool DryRun = true;
    }

    /// <summary>
    /// 의상 단계와 일반 아이템 단계를 순서대로 돌린다.
    ///
    /// 순서가 중요하다. 의상 단계가 먼저 스톤·카드·상자를 넣어야
    /// 일반 단계에서 그것들을 "이미 있는 아이템"으로 보고 건너뛴다.
    /// 반대로 하면 같은 아이템이 두 번 들어간다.
    ///
    /// 세트효과도 의상 단계가 먼저 처리하고, 일반 단계는 남은 것만 채운다.
    /// </summary>
    public sealed class UnifiedRunner
    {
        private readonly UnifiedOptions _o;
        public readonly List<string> Log = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public bool Failed;

        public UnifiedRunner(UnifiedOptions o) { _o = o; }

        private void L(string s) { lock (Log) Log.Add(s); }

        /// <summary>
        /// 지금까지 쌓인 로그 중 <paramref name="from"/> 번째부터를 복사해 준다.
        ///
        /// 화면은 실행이 끝나야 로그를 보여줬다. 그래서 divine-pride 조회처럼
        /// 몇 분씩 걸리는 구간에서 "적용 중..." 만 뜬 채 멈춘 것처럼 보였다.
        /// 화면 쪽에서 이걸 주기적으로 불러 새로 생긴 줄만 이어 붙인다.
        ///
        /// 목록은 일하는 스레드가 계속 덧붙이는 중이므로 그냥 읽으면 안 된다.
        /// L() 과 같은 자물쇠를 잡고 베껴서 넘긴다.
        /// </summary>
        public List<string> LogSince(int from)
        {
            lock (Log)
            {
                if (from >= Log.Count) return new List<string>();
                return Log.GetRange(from, Log.Count - from);
            }
        }

        public void Run()
        {
            // 1단계가 재추출을 막으려고 GrfPath 를 비운다.
            // 3·4단계는 GRF 를 다시 봐야 하므로 원래 목록을 따로 붙잡아 둔다.
            string grfOriginal = _o.GrfPath;

            // 다른 무엇보다 먼저 돈다. 예전 실행이 남긴 잘못된 필드를
            // 고쳐놓아야 이후 단계가 올바른 상태를 기준으로 판단한다.
            if (_o.DoRepair)
            {
                RepairStage.Run(_o.RathenaRoot, _o.LuaPath, _o.DryRun, _o.Backup, Log, Warnings,
                            _o.NameTblPath, _o.GrfPath);
                L("");
            }

            // 아이템 생성보다 먼저 돌아야 한다.
            // 2단계가 skill_db.yml 을 읽어서 "이 스킬이 서버에 있나" 를 판단하고,
            // 없으면 bonus2 bSkillAtk 를 주석으로 내보내기 때문이다.
            // 8단계는 체크 안 해도 한 번 불러본다.
            //
            // 순정 rAthena 처럼 4차 스킬이 없는 서버에 돌리면, 아이템이 쓰는
            // 스킬을 서버가 몰라서 bonus2 bSkillAtk 가 통째로 주석으로 나간다.
            // 그걸 사람이 매번 체크해서 막으라고 하는 건 툴이 할 일을 떠넘기는
            // 것이다. 채울 게 없으면 auto 모드가 아무 말도 안 하고 끝난다.
            if (_o.DoSkill)
            {
                SkillStage.Run(_o.RathenaRoot, grfOriginal, _o.SkillIdPath, _o.SkillInfoPath,
                               _o.EquipPropPath, _o.DryRun, _o.Backup, Log, Warnings);
                L("");
            }
            else
            {
                int before = Log.Count;
                SkillStage.Run(_o.RathenaRoot, grfOriginal, _o.SkillIdPath, _o.SkillInfoPath,
                               _o.EquipPropPath, _o.DryRun, _o.Backup, Log, Warnings, auto: true);
                if (Log.Count > before) L("");
            }

            // NPC 는 여기 없다. 배열이 스톤·카드 아이템 ID 를 참조하므로
            // 아이템이 다 들어간 뒤(9단계)에 돌려야 한다.
            bool costumeStage = _o.DoStones || _o.DoBoxes
                                || _o.DoCostumeEquip || _o.DoCostumeCombos;

            if (costumeStage)
            {
                L("╔══════════════════════════════════════════════════╗");
                L("║  1단계 — 의상 / 인챈트 스톤                        ║");
                L("╚══════════════════════════════════════════════════╝");

                var co = new GenOptions
                {
                    RathenaRoot = _o.RathenaRoot,
                    LuaPath = _o.LuaPath,
                    PackagePath = _o.PackagePath,
                    EquipPropPath = _o.EquipPropPath,
                    MoveInfoPath = _o.MoveInfoPath,
                    GrfPath = _o.GrfPath,
                    DoStones = _o.DoStones,
                    DoBoxes = _o.DoBoxes,
                    DoSrc = _o.DoSrc,
                    DoNpc = false,        // 9단계에서 따로 돈다
                    DoCostumeEquip = _o.DoCostumeEquip,
                    DoCombos = _o.DoCostumeCombos,
                    PreserveScripts = _o.PreserveScripts,
                    FixScripts = _o.FixScripts,
                    Backup = _o.Backup,
                    DryRun = _o.DryRun,
                };

                // 하위 단계 로그도 생기는 대로 위로 올린다. 단계가 끝나야
                // 합쳐지면 화면이 몇 분씩 빈 채로 있게 된다.
                var cgen = new Generator(co);
                cgen.Live = s => { lock (Log) Log.Add(s); };
                var cr = cgen.Run();
                lock (Log) { }   // cr.Log 는 이미 Live 로 올라왔다
                Warnings.AddRange(cr.Warnings);
                if (cr.Failed) { Failed = true; return; }

                // 미리보기가 아니면 이 시점에 파일이 저장되어 있다.
                // 2단계가 그 결과를 읽어야 중복이 안 생긴다.
                if (_o.DryRun && cr.Written.Count > 0)
                {
                    L("");
                    L("  ※ 미리보기라 1단계 결과가 저장되지 않았습니다.");
                    L("     2단계는 저장 전 상태를 기준으로 계산하므로,");
                    L("     실제 적용 시 숫자가 줄어들 수 있습니다.");
                }

                // GRF 에서 뽑은 경로를 2단계가 재활용한다 (중복 추출 방지).
                // GrfPath 는 비우지 않는다. 1단계가 안 쓰는 itemdbnametbl·
                // itemslotcounttable 은 2단계가 GRF 에서 직접 꺼내야 하고,
                // 그게 없으면 신규 아이템 이름이 전부 aegis_<번호> 로 들어간다.
                // (그러면 item_enchant.yml 이 참조하는 진짜 이름과 안 맞는다)
                _o.LuaPath = co.LuaPath;
                _o.PackagePath = co.PackagePath;
                _o.EquipPropPath = co.EquipPropPath;
                _o.MoveInfoPath = co.MoveInfoPath;
                L("");
            }

            if (!_o.DoImport) { Tail(grfOriginal); return; }

            L("╔══════════════════════════════════════════════════╗");
            L("║  2단계 — 나머지 누락 아이템                        ║");
            L("╚══════════════════════════════════════════════════╝");

            var io2 = new ImportOptions
            {
                RathenaRoot = _o.RathenaRoot,
                LuaPath = _o.LuaPath,
                EquipPropPath = _o.EquipPropPath,
                NameTblPath = _o.NameTblPath,
                MoveInfoPath = _o.MoveInfoPath,
                SlotCntPath = _o.SlotCntPath,
                PackagePath = _o.PackagePath,
                ReformPath = _o.ReformPath,
                SkillDescPath = _o.SkillDescPath,
                GrfPath = _o.GrfPath,
                DoCombos = _o.DoCombos,
                ApiKey = _o.ApiKey,
                UseApi = _o.UseApi,
                Backup = _o.Backup,
                DryRun = _o.DryRun,
            };

            var igen = new ImportGenerator(io2);
            igen.Live = s => { lock (Log) Log.Add(s); };
            var ir = igen.Run();
            Warnings.AddRange(ir.Warnings);
            if (ir.Failed) Failed = true;

            Tail(grfOriginal);
        }

        /// <summary>
        /// 아이템이 다 들어간 뒤에 도는 단계들.
        /// 라피네와 한글화는 둘 다 item_db 를 읽어야 하므로 마지막이다.
        /// </summary>
        private void Tail(string grfOriginal)
        {
            // 파일을 직접 고른 게 있으면 그걸 쓰고, 없으면 GRF/data 폴더에서 찾는다.
            string fallback = grfOriginal.Length > 0 ? grfOriginal
                            : _o.GrfPath.Length > 0 ? _o.GrfPath : ClientDir();

            if (_o.DoLaphine)
            {
                L("");
                LaphineStage.Run(_o.RathenaRoot, fallback,
                                 _o.LaphineUpgradePath, _o.LaphineSynthPath, _o.LuaPath,
                                 true, true, _o.DryRun, Log, Warnings);
            }

            if (_o.DoHatEffect)
            {
                L("");
                HatEffectStage.Run(_o.RathenaRoot, fallback, _o.HatEffectPath,
                                   _o.DryRun, _o.Backup, Log, Warnings);
            }

            if (_o.DoReform)
            {
                L("");
                ReformStage.Run(_o.RathenaRoot, fallback, _o.ReformPath, _o.NameTblPath,
                                _o.DryRun, _o.Backup, Log, Warnings);
            }

            // 라피네 항목이 만들어진 뒤라야 보상을 채울 수 있다
            if (_o.DoGnjoy)
            {
                L("");
                string cache = GnjoyRewards.CachePath("raffinebox.html");
                LaphineRewardStage.Run(_o.RathenaRoot, _o.LuaPath, cache, fallback, _o.GnjoyRefresh,
                                       _o.DryRun, _o.Backup, Log, Warnings);
            }

            // 2·6단계가 이번 실행에서 만든 아이템그룹의 IG_ 상수를 채운다.
            // 0단계는 그보다 먼저 돌아서 놓친다.
            //
            // 이건 고치기(--repair)가 아니라 마무리다. itemdb.cpp 의
            // ItemGroupDatabase 는 "IG_" + 그룹이름 을 script_get_constant 로 찾는다.
            // 상수가 없으면 방금 넣은 그룹이 통째로 무시되고, 상자를 열어도
            // 아무것도 안 나온다. 그룹을 넣었으면 상수까지 넣어야 끝난 것이다.
            if (_o.DoSrc)
            {
                L("");
                L("╔══════════════════════════════════════════════════╗");
                L("║  마무리 — 새로 만든 아이템그룹 상수                 ║");
                L("╚══════════════════════════════════════════════════╝");
                RepairStage.GroupConstantsOnly(_o.RathenaRoot, _o.DryRun, _o.Backup, Log, Warnings);
            }

            if (_o.DoRepair)
            {
                RepairStage.FamilyScriptsOnly(_o.RathenaRoot, _o.DryRun, _o.Backup, Log, Warnings);
                RepairStage.LaphineScriptsOnly(_o.RathenaRoot, _o.DryRun, _o.Backup, Log, Warnings);
                RepairStage.PlaceholderNamesOnly(_o.RathenaRoot, _o.NameTblPath, fallback,
                                                 _o.DryRun, _o.Backup, Log, Warnings);

                // 예전부터 서버에 있었지만 Script 칸이 빈 장비를 채운다.
                // 2단계는 "없는 아이템"만 만들기 때문에 이런 건 아무도 안 건드렸다.
                FillScriptStage.Run(_o.RathenaRoot, _o.EquipPropPath,
                                    _o.DryRun, _o.Backup, Log, Warnings);

                // 예전부터 서버에 있던 상자의 빠진 구성품을 채운다.
                // 2단계는 "없는 아이템" 만 만들어서 이런 건 아무도 안 건드렸다.
                FillGroupStage.Run(_o.RathenaRoot, _o.PackagePath,
                                   _o.DryRun, _o.Backup, Log, Warnings);
            }

            if (_o.DoKorItem || _o.DoKorMob || _o.DoKorSkill)
            {
                L("");
                KoreanStage.Run(_o.RathenaRoot, _o.LuaPath, fallback,
                                _o.MobNamePath, _o.SkillDescPath,
                                _o.DoKorItem, _o.DoKorMob, _o.DoKorSkill,
                                _o.KorKeepOriginal, _o.DryRun, _o.Backup, Log, Warnings);
            }

            // 라피네 업그레이드 항목이 만들어진 뒤라야 RandomOptionGroup 을 채운다
            if (_o.DoRandOpt)
            {
                L("");
                RandomOptionStage.Run(_o.RathenaRoot, fallback, _o.LuaPath, _o.GnjoyRefresh,
                                      _o.DryRun, _o.Backup, Log, Warnings);
            }

            // 의상 교환 목록이 NPC 매핑보다 먼저여야 한다.
            // 상자 목록(SyncBoxList)은 짝이 되는 $@hd_item_list_<i> 가 있을
            // 때만 상자를 넣는다. 순서가 반대면 목록이 없다고 판단해서
            // 상자를 건너뛰고, 그 다음 실행에서야 들어간다.
            if (_o.DoNpcSanta)
            {
                L("");
                NyangvineStage.Run(_o.RathenaRoot, GnjoyRewards.CacheDir,
                                   _o.GnjoyRefresh, _o.DryRun, _o.Backup, Log, Warnings);
            }

            // 상태이상은 아이템이 다 들어간 뒤에 넣는다. item_db_usable 의
            // 해당 아이템이 있어야 sc_start 를 붙일 수 있다.
            if (_o.DoBuffStatus)
            {
                L("");
                BuffStatusStage.Run(_o.RathenaRoot, _o.DryRun, _o.Backup, Log, Warnings);
            }

            RunNpcStage(fallback);

            // 마지막에 스스로를 검사한다. 체크박스가 없다 — 끄고 켤 성질이 아니다.
            //
            // 순정 rAthena 와 커스텀 저장소는 item_db 규모도 이름 언어도 스킬
            // 유무도 달라서, 한쪽에서 멀쩡하던 게 다른 쪽에서 터진다. 사람이
            // 매번 눈으로 훑는 대신 실행 끝에 기계가 훑게 한다.
            // 2단계가 종류를 못 정해 '#' 로 막은 아이템이 있으면, 그걸 가리키는
            // 상자·리폼 참조도 같이 막는다. 안 그러면 서버가 뜰 때
            // "Unknown Item" 을 낸다. 검증(12단계)보다 먼저 해야 검증이 깨끗해진다.
            // 예전부터 있던 장비의 Jobs 에서 빠진 직업을 채운다.
            L("");
            FillJobsStage.Run(_o.RathenaRoot, _o.LuaPath, _o.DryRun, _o.Backup, Log, Warnings);

            L("");
            SealDeadRefsStage.Run(_o.RathenaRoot, _o.DryRun, _o.Backup, Log, Warnings);

            L("");
            VerifyStage.Run(_o.RathenaRoot, _o.PackagePath, Log, Warnings);
        }

        /// <summary>
        /// 9단계 — 말랑도 NPC 매핑.
        ///
        /// 배열이 스톤·인챈트 카드의 아이템 ID 를 참조한다. 그래서 아이템이 전부
        /// 들어간 뒤 맨 마지막에 돌린다. 1단계에서 돌리면 2단계가 새로 만든
        /// 아이템은 아직 없어서 짝을 못 찾는다.
        ///
        /// 대사(mes)와 스크립트 로직은 건드리지 않는다. 배열 항목만 채운다.
        /// </summary>
        private void RunNpcStage(string fallback)
        {
            if (!_o.DoNpcRathena && !_o.DoNpcSanta) return;

            L("");
            L("╔══════════════════════════════════════════════════╗");
            L("║  9단계 — 말랑도 NPC 매핑                           ║");
            L("╚══════════════════════════════════════════════════╝");

            // 둘 다 골랐으면 파일을 보고 알아서 정한다.
            NpcFormat style = _o.DoNpcRathena && _o.DoNpcSanta ? NpcFormat.Auto
                            : _o.DoNpcSanta ? NpcFormat.Santa : NpcFormat.Rathena;

            var no = new GenOptions
            {
                RathenaRoot = _o.RathenaRoot,
                LuaPath = _o.LuaPath,
                PackagePath = _o.PackagePath,
                EquipPropPath = _o.EquipPropPath,
                MoveInfoPath = _o.MoveInfoPath,

                // 이미 풀어둔 파일이 있으면 GRF 를 다시 뒤지지 않는다.
                GrfPath = File.Exists(_o.LuaPath) ? "" : fallback,

                DoStones = false,
                DoBoxes = false,
                DoSrc = false,
                DoCostumeEquip = false,
                DoCombos = false,
                DoNpc = true,
                NpcStyle = style,

                PreserveScripts = _o.PreserveScripts,
                FixScripts = _o.FixScripts,
                Backup = _o.Backup,
                DryRun = _o.DryRun,
            };

            var nr = new Generator(no).Run();
            Log.AddRange(nr.Log);
            Warnings.AddRange(nr.Warnings);
            if (nr.Failed) Failed = true;
        }

        /// <summary>itemInfo 가 있는 곳에서 거슬러 올라가 클라이언트 루트를 찾는다.</summary>
        private string ClientDir()
        {
            if (_o.LuaPath.Length == 0) return "";
            try
            {
                var d = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(_o.LuaPath))!);
                for (int i = 0; i < 4 && d != null; i++, d = d.Parent)
                {
                    // data 폴더 자체를 돌려준다. 클라이언트 루트를 주면
                    // 백업본·추출툴 폴더까지 뒤져서 엉뚱한 lub 를 집는다.
                    if (string.Equals(d.Name, "data", StringComparison.OrdinalIgnoreCase))
                        return d.FullName;
                    string sub = Path.Combine(d.FullName, "data");
                    if (Directory.Exists(sub)) return sub;
                }
                return Path.GetDirectoryName(Path.GetFullPath(_o.LuaPath))!;
            }
            catch { return ""; }
        }
    }
}
