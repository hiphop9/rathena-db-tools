using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Forms;

namespace ItemDbGenerator
{
    internal static class Program
    {
        /// <summary>
        ///   참조 DLL 은 exe 안에 들어 있다. 꺼내 주는 핸들러부터 달고 본문으로 넘어간다.
        ///   여기서 GRF 같은 타입을 건드리면 핸들러가 달리기 전에 JIT 가 먼저 로드를 시도하므로,
        ///   실제 일은 전부 Run() 에서 한다. (인라인되면 같은 문제가 생겨서 NoInlining)
        /// </summary>
        [STAThread]
        private static int Main(string[] args)
        {
            EmbeddedAssemblies.Install();
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run(string[] args)
        {
            // --dump-lub <입력.lub> <출력.lua>  : 바이트코드를 풀어서 텍스트로 저장
            if (args.Length >= 3 && args[0] == "--dump-lub")
            {
                try
                {
                    string txt = LubText.Read(File.ReadAllBytes(args[1]));
                    File.WriteAllText(args[2], txt, new UTF8Encoding(false));
                    Console.WriteLine($"{args[2]}  ({txt.Length:N0} chars)");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("실패: " + ex.Message);
                    return 1;
                }
            }

            // --jobs <itemInfo.lub> <아이템번호>  : 장착 문구와 Jobs 판정을 보여준다
            // --jobs-scan <itemInfo.lub>  : "장착 :" 문구 중 표가 못 읽는 것을 센다.
            // 루아가 직업을 적어놓았는데 JobMap 에 그 이름이 없으면
            // Jobs 가 빈 채로 남아 전 직업이 된다. 빠진 이름을 찾는 데 쓴다.
            // --equiptext-dump <itemInfo.lub>  : "id<TAB>장착문구" 를 통째로 뽑는다.
            // --gnjoy-opts <raffinebox.html>  : 뚝딱상자별 랜덤옵션 풀을 확인한다.
            if (args.Length >= 2 && args[0] == "--gnjoy-opts")
            {
                var h = CostumeDbGenerator.DbText.Read(args[1]);
                foreach (var kv in GnjoyRewards.ParseOptions(h))
                {
                    Console.WriteLine(kv.Key + "  (" + kv.Value.Count + "줄)");
                    foreach (var g in kv.Value.GroupBy(x => x.Slot).OrderBy(x => x.Key))
                    {
                        Console.WriteLine("   " + g.Key + "옵션 : " + g.Count() + "종");
                        foreach (var r in g.Take(3))
                            Console.WriteLine("      " + r.Name + "  " + r.Min + "~" + r.Max + "  " + r.Rate);
                    }
                }
                return 0;
            }

            // --view-dump <itemInfo.lub>  : "id<TAB>ClassNum" 을 뽑는다.
            if (args.Length >= 2 && args[0] == "--view-dump")
            {
                foreach (var kv in CostumeDbGenerator.LuaItemInfo.Parse(args[1]))
                    if (kv.Value.ClassNum > 0) Console.WriteLine(kv.Key + "' + chr(92) + 't" + kv.Value.ClassNum);
                return 0;
            }

            if (args.Length >= 2 && args[0] == "--equiptext-dump")
            {
                try
                {
                    foreach (var kv in CostumeDbGenerator.LuaItemInfo.Parse(args[1]))
                    {
                        string v = EquipFields.EquipText(kv.Value.DescJoined);
                        if (v.Length > 0) Console.WriteLine(kv.Key + "	" + v);
                    }
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine("실패: " + ex); return 1; }
            }

            if (args.Length >= 2 && args[0] == "--jobs-scan")
            {
                try
                {
                    var items = CostumeDbGenerator.LuaItemInfo.Parse(args[1]);

                    // 장비만 본다. "장착 :" 은 펫 장비(장착 : 페코페코)와 상자
                    // 설명(안에 든 장비 설명을 그대로 옮겨 적은 것)에도 나오는데,
                    // 그건 직업 이름이 아니다. item_db_equip.yml 에 있는 것만 센다.
                    var only = new HashSet<int>();
                    if (args.Length >= 3)
                    {
                        string eq = Path.Combine(args[2], "db", "re", "item_db_equip.yml");
                        if (File.Exists(eq))
                            foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(CostumeDbGenerator.DbText.Read(eq),
                                         @"(?m)^  - Id: (\d+)"))
                                only.Add(int.Parse(mm.Groups[1].Value));
                    }

                    var miss = new Dictionary<string, int>(StringComparer.Ordinal);
                    var sample = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var kv in items)
                    {
                        if (only.Count > 0 && !only.Contains(kv.Key)) continue;
                        string v = EquipFields.EquipText(kv.Value.DescJoined);
                        if (v.Length == 0) continue;
                        if (EquipFields.Jobs(kv.Value.DescJoined).Length > 0) continue;
                        miss[v] = miss.TryGetValue(v, out int c) ? c + 1 : 1;
                        if (!sample.ContainsKey(v)) sample[v] = kv.Key;
                    }
                    Console.WriteLine($"표가 못 읽는 장착 문구 {miss.Count}종");
                    foreach (var kv in miss.OrderByDescending(x => x.Value))
                        Console.WriteLine($"  {kv.Value,5}  {kv.Key}   (예: {sample[kv.Key]})");
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine("실패: " + ex); return 1; }
            }

            if (args.Length >= 3 && args[0] == "--jobs")
            {
                try
                {
                    var items = CostumeDbGenerator.LuaItemInfo.Parse(args[1]);
                    int want = int.Parse(args[2]);
                    if (!items.TryGetValue(want, out var it))
                    { Console.WriteLine("itemInfo 에 없습니다: " + want); return 1; }
                    Console.WriteLine("DescJoined:");
                    Console.WriteLine("  " + it.DescJoined);
                    Console.WriteLine("ClassNum(View): " + it.ClassNum);
                    Console.WriteLine("Costume: " + it.Costume);
                    Console.WriteLine("SlotCount: " + it.SlotCount);
                    Console.WriteLine("EquipText:");
                    Console.WriteLine("  " + EquipFields.EquipText(it.DescJoined));
                    Console.WriteLine("Jobs:");
                    Console.WriteLine(EquipFields.Jobs(it.DescJoined));
                    if (args.Length >= 4) { JobTiers.Load(args[3]); EquipFields.LoadKnownJobs(args[3]); }
                    Console.WriteLine("Classes:");
                    Console.WriteLine(EquipFields.Classes(it.DescJoined));
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine("실패: " + ex); return 1; }
            }

            // --grf-get <grf;grf...> <파일이름> <출력>  : GRF 에서 파일 하나를 꺼낸다
            if (args.Length >= 4 && args[0] == "--grf-get")
            {
                try
                {
                    using (var src = CostumeDbGenerator.LubSource.Open(args[1]))
                    {
                        string? found;
                        byte[]? data = src.Read(args[2], out found);
                        if (data == null) { Console.Error.WriteLine("없음: " + args[2]); return 1; }
                        File.WriteAllBytes(args[3], data);
                        Console.WriteLine($"{found}  ({data.Length:N0} bytes) → {args[3]}");
                        return 0;
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("실패: " + ex.Message);
                    return 1;
                }
            }

            if (args.Length > 0 && args.Any(a => a == "--cli"))
                return RunCli(args);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>
        ///   ItemDbGenerator.exe --cli --root=C:\rathena --lua=...\itemInfo_true.lub
        ///                       [--grf=...\data.grf]
        ///                       [--pkg=...] [--prop=...] [--nametbl=...] [--move=...] [--slots=...]
        ///                       [--apikey=...] [--log=out.txt] [--apply] [--no-backup]
        ///
        ///   단계 끄기 : --no-stones --no-boxes --no-src --no-import --no-combos
        ///   단계 켜기 : --repair --npc --costume-equip --costume-combos --laphine --hateffect --gnjoy --reform --skill
        ///   한글화     : --kor (전체) 또는 --kor-item --kor-mob --kor-skill
        ///                --kor-keep-original 을 주면 원본 영문을 주석으로 남긴다
        ///
        /// --apply 가 없으면 미리보기(저장 안 함).
        /// </summary>
        private static int RunCli(string[] args)
        {
            string Arg(string key, string def = "")
            {
                string p = "--" + key + "=";
                string? hit = args.FirstOrDefault(a => a.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                return hit == null ? def : hit.Substring(p.Length).Trim('"');
            }
            bool Flag(string key) => args.Any(a => string.Equals(a, "--" + key, StringComparison.OrdinalIgnoreCase));

            var opt = new UnifiedOptions
            {
                RathenaRoot = Arg("root"),
                LuaPath = Arg("lua"),
                PackagePath = Arg("pkg"),
                EquipPropPath = Arg("prop"),
                NameTblPath = Arg("nametbl"),
                MoveInfoPath = Arg("move"),
                SlotCntPath = Arg("slots"),
                GrfPath = Arg("grf"),
                ApiKey = Arg("apikey"),
                // 키가 없어도 켠다. 캐시를 읽는 데는 키가 필요없고,
                // 끄면 이미 받아둔 자료까지 못 써서 아이템이 무더기로
                // "근거 없음" 이 되어 주석 처리된다. 정말 끄려면 --no-api.
                UseApi = !Flag("no-api"),

                DoStones = !Flag("no-stones"),
                DoBoxes = !Flag("no-boxes"),
                DoSrc = !Flag("no-src"),
                DoRandOpt = Flag("randopt"),
                DoBuffStatus = Flag("buff"),
                DoNpcRathena = Flag("npc") || Flag("npc-rathena"),
                DoNpcSanta = Flag("npc-santa"),
                DoCostumeEquip = Flag("costume-equip"),
                DoCostumeCombos = Flag("costume-combos"),

                DoImport = !Flag("no-import"),
                DoCombos = !Flag("no-combos"),

                DoRepair = Flag("repair"),
                DoLaphine = Flag("laphine"),
                DoHatEffect = Flag("hateffect"),
                DoReform = Flag("reform"),
                DoSkill = Flag("skill"),
                DoGnjoy = !Flag("no-gnjoy"),   // 기본으로 켜다. 끄면 뚝딱상자 9개가 죽은 채로 남는다.
                GnjoyRefresh = Flag("gnjoy-refresh"),
                HatEffectPath = Arg("hateffectids"),
                ReformPath = Arg("itemreform"),
                SkillIdPath = Arg("skillid"),
                SkillInfoPath = Arg("skillinfolist"),
                LaphineUpgradePath = Arg("lapine-upgrade"),
                LaphineSynthPath = Arg("lapine-synth"),
                MobNamePath = Arg("navimob"),
                SkillDescPath = Arg("skilldesc"),

                DoKorItem = Flag("kor") || Flag("kor-item"),
                DoKorMob = Flag("kor") || Flag("kor-mob"),
                DoKorSkill = Flag("kor") || Flag("kor-skill"),
                KorKeepOriginal = Flag("kor-keep-original"),

                PreserveScripts = !Flag("no-preserve"),
                FixScripts = Flag("fix-scripts"),
                Backup = !Flag("no-backup"),
                DryRun = !Flag("apply"),
            };

            string logPath = Arg("log", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "item_db_log.txt"));

            string? err = ImportGenerator.Validate(opt.RathenaRoot);
            if (err == null && opt.GrfPath.Length == 0 && !File.Exists(opt.LuaPath))
                err = "itemInfo 를 찾을 수 없습니다: " + opt.LuaPath;
            if (err != null)
            {
                File.WriteAllText(logPath, "오류: " + err + "\n", Encoding.UTF8);
                return 2;
            }

            var run = new UnifiedRunner(opt);
            try
            {
                run.Run();
            }
            catch (Exception ex)
            {
                // 여기서 터지면 로그 파일이 아예 안 생겨서 무슨 일인지 알 수가 없다.
                // 실제로 한 번 0xE0434352 만 남기고 조용히 죽은 적이 있다.
                var crash = new StringBuilder();
                foreach (string line in run.Log) crash.AppendLine(line);
                crash.AppendLine();
                crash.AppendLine("──────── 중단됨 ────────");
                crash.AppendLine(ex.ToString());
                File.WriteAllText(logPath, crash.ToString(), Encoding.UTF8);
                return 1;
            }

            var sb = new StringBuilder();
            foreach (string line in run.Log) sb.AppendLine(line);
            if (run.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("──────── 경고 요약 (" + run.Warnings.Count + "건) ────────");
                foreach (string w in run.Warnings) sb.AppendLine("  " + w);
            }
            File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8);
            return run.Failed ? 1 : 0;
        }
    }
}
