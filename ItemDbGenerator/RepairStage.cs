using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 0단계 — 기존 엔트리 교정.
    ///
    /// 이 툴이 예전에 넣어둔 잘못된 필드를 고친다. 다시 돌리는 것만으로는
    /// 안 고쳐진다. 이미 파일에 있는 항목은 "기존 항목"이라 보존하기 때문이다.
    ///
    /// 고치는 것 (전부 rAthena 가 실제로 거부하는 값):
    ///   1. SubType: W_1HSWORD  → 1hSword
    ///      rAthena 가 "W_" 를 직접 붙이므로 접두사가 붙어 있으면 W_FIST 로 떨어진다.
    ///   2. Type != Armor 인데 ArmorLevel 이 붙어 있으면 그 줄을 지운다.
    ///   3. Armor/ShadowGear 인데 Locations 가 없으면
    ///      itemInfo 에서 부위를 찾아 넣고, 못 찾으면 Type 을 Etc 로 내린다.
    ///      (rAthena 가 어차피 IT_ETC 로 강등시키면서 경고를 뱉는다)
    ///
    /// 다른 줄은 손대지 않는다.
    /// </summary>
    public static class RepairStage
    {
        /// <summary>rAthena 무기 상수 → item_db 표기.</summary>
        private static readonly Dictionary<string, string> WeaponFix =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "W_FIST", "Fist" },         { "W_DAGGER", "Dagger" },
            { "W_1HSWORD", "1hSword" },   { "W_2HSWORD", "2hSword" },
            { "W_1HSPEAR", "1hSpear" },   { "W_2HSPEAR", "2hSpear" },
            { "W_1HAXE", "1hAxe" },       { "W_2HAXE", "2hAxe" },
            { "W_MACE", "Mace" },         { "W_2HMACE", "2hMace" },
            { "W_STAFF", "Staff" },       { "W_2HSTAFF", "2hStaff" },
            // W_1HROD / W_2HROD 는 rAthena 에 없는 이름이다. 지팡이로 보낸다.
            { "W_1HROD", "Staff" },       { "W_2HROD", "2hStaff" },
            { "W_BOW", "Bow" },           { "W_KNUCKLE", "Knuckle" },
            { "W_MUSICAL", "Musical" },   { "W_WHIP", "Whip" },
            { "W_BOOK", "Book" },         { "W_KATAR", "Katar" },
            { "W_REVOLVER", "Revolver" }, { "W_RIFLE", "Rifle" },
            { "W_GATLING", "Gatling" },   { "W_SHOTGUN", "Shotgun" },
            { "W_GRENADE", "Grenade" },   { "W_HUUMA", "Huuma" },
        };

        private static readonly Dictionary<string, string> AmmoFix =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "AMMO_ARROW", "Arrow" },         { "AMMO_DAGGER", "Dagger" },
            { "AMMO_BULLET", "Bullet" },       { "AMMO_SHELL", "Shell" },
            { "AMMO_GRENADE", "Grenade" },     { "AMMO_SHURIKEN", "Shuriken" },
            { "AMMO_KUNAI", "Kunai" },         { "AMMO_CANNONBALL", "Cannonball" },
            { "AMMO_THROWWEAPON", "Throwweapon" },
        };

        private const char NL = (char)10;
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        public static void Run(string rathenaRoot, string luaPath,
                               bool dryRun, bool backup,
                               List<string> log, List<string> warn,
                               string nameTblPath = "", string container = "")
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  0단계 — 기존 엔트리 교정                           ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe))
            {
                warn.Add("교정: db/re 를 찾지 못해 건너뜁니다.");
                return;
            }

            // 부위를 되살리려면 itemInfo 가 필요하다. 없으면 Etc 강등만 한다.
            Dictionary<int, LuaItem> items = new Dictionary<int, LuaItem>();
            if (File.Exists(luaPath))
            {
                try { items = LuaItemInfo.Parse(luaPath); }
                catch (Exception ex) { warn.Add("교정: itemInfo 파싱 실패 - " + ex.Message); }
            }

            int total = 0;
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                total += Fix(p, items, dryRun, backup, log, warn);
            }

            total += FixAegisSpacing(dbRe, dryRun, backup, log, warn);
            total += FixMangledText(rathenaRoot, dryRun, backup, log, warn);
            total += FixGroupConstants(rathenaRoot, dryRun, backup, log, warn);
            total += FixDeadScripts(dbRe, dryRun, backup, log, warn);
            total += FixPlaceholderNames(dbRe, nameTblPath, container, dryRun, backup, log, warn);
            total += FixBadSkillNames(dbRe, dryRun, backup, log, warn);
            total += FixGradable(dbRe, dryRun, backup, log, warn);

            if (total == 0) log.Add("      고칠 것 없음");
        }

        /// <summary>
        /// "AegisName:" 뒤 공백을 한 칸으로 맞춘다.
        ///
        /// rAthena 업스트림 커밋 49b3ca49d "Corrected AegisName for some item"
        /// 에서 들어온 오타다. 네 개가 공백 두 칸이다.
        ///   26207 Local01_Book / 28625 Local02_Book
        ///   410046 C_18y_Hat_JP / 490049 Sin_Necklace_T
        ///
        /// YAML 은 공백을 다듬으므로 서버는 멀줦하다. 그러나 줄 모양으로
        /// 읽는 도구들은 이걸 놓친다. 실제로 이 툴이 490049 를 "없는 아이템" 으로
        /// 보고 그걸 가리키던 item_group_db 참조를 주석 처리해 버렸다.
        /// 도구를 느슨하게 고치는 것과 별개로, 자료 쪽도 바로잡는다.
        /// </summary>
        private static int FixAegisSpacing(string dbRe, bool dryRun, bool backup,
                                           List<string> log, List<string> warn)
        {
            int n = 0;
            var shown = new List<string>();
            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                string t = DbText.Read(p);
                var ms = Regex.Matches(t, @"(?m)^(#?)(    AegisName:)  +(\S+)");
                if (ms.Count == 0) continue;
                foreach (Match m in ms)
                    if (shown.Count < 6) shown.Add(m.Groups[3].Value);
                n += ms.Count;
                if (dryRun) continue;
                t = Regex.Replace(t, @"(?m)^(#?)(    AegisName:)  +(\S+)", "$1$2 $3");
                if (backup && !File.Exists(p + ".bak")) File.Copy(p, p + ".bak");
                DbText.Write(p, t);
            }
            if (n == 0) return 0;
            log.Add($"      AegisName 공백 {n}곳 정리 ({string.Join(", ", shown)})"
                    + (dryRun ? "  (미리보기)" : ""));
            return n;
        }

        private static int Fix(string path, Dictionary<int, LuaItem> items,
                               bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string[] lines = DbText.Read(path).Split(NL);

            var idRx = new Regex(@"^  - Id:\s*(\d+)\s*$");
            var typeRx = new Regex(@"^    Type:\s*(\S+)\s*$");
            var subRx = new Regex(@"^    SubType:\s*(\S+)\s*$");
            var armRx = new Regex(@"^    ArmorLevel:\s*\S+\s*$");
            var locRx = new Regex(@"^    Locations:\s*$");
            // Etc 로 내릴 때 같이 떼야 하는 줄. rAthena 가 로딩 후 검사에서
            // "is not a weapon/armor, defaulting to 0" 으로 경고한다 (itemdb.cpp 1176~1208).
            var gearRx = new Regex(@"^    (Defense|Attack|MagicAttack|Range|WeaponLevel|Refineable|Gradable):");
            var genderRx = new Regex(@"^    Gender:\s*(\S+)\s*$");

            // 엔트리 경계 잡기
            var starts = new List<int>();
            for (int i = 0; i < lines.Length; i++)
                if (idRx.IsMatch(lines[i].TrimEnd((char)13))) starts.Add(i);

            var drop = new HashSet<int>();                        // 지울 줄
            var edit = new Dictionary<int, string>();             // 갈아끼울 줄
            var insertAfter = new Dictionary<int, List<string>>(); // 뒤에 끼울 줄
            int nSub = 0, nArm = 0, nLoc = 0, nEtc = 0, nGender = 0;
            var samples = new List<string>();

            for (int s = 0; s < starts.Count; s++)
            {
                int from = starts[s];
                int to = (s + 1 < starts.Count) ? starts[s + 1] : lines.Length;
                int id = int.Parse(idRx.Match(lines[from].TrimEnd((char)13)).Groups[1].Value);

                int typeLine = -1, subLine = -1, armLine = -1, genderLine = -1;
                bool hasLoc = false;
                string type = "", gender = "";
                var gearLines = new List<int>();

                for (int i = from; i < to; i++)
                {
                    string ln = lines[i].TrimEnd((char)13);
                    if (ln.TrimStart().StartsWith("#")) continue;
                    var tm = typeRx.Match(ln);
                    if (tm.Success && typeLine < 0) { typeLine = i; type = tm.Groups[1].Value; }
                    if (subRx.IsMatch(ln) && subLine < 0) subLine = i;
                    if (armRx.IsMatch(ln) && armLine < 0) armLine = i;
                    if (locRx.IsMatch(ln)) hasLoc = true;
                    if (gearRx.IsMatch(ln)) gearLines.Add(i);
                    var gm = genderRx.Match(ln);
                    if (gm.Success && genderLine < 0) { genderLine = i; gender = gm.Groups[1].Value; }
                }

                // 1) SubType 접두사
                if (subLine >= 0)
                {
                    string v = subRx.Match(lines[subLine].TrimEnd((char)13)).Groups[1].Value;
                    string fix;
                    if (type == "Weapon" && v.StartsWith("W_", StringComparison.OrdinalIgnoreCase)
                        && WeaponFix.TryGetValue(v, out fix))
                    {
                        edit[subLine] = "    SubType: " + fix;
                        nSub++;
                        if (samples.Count < 6) samples.Add($"{id}: SubType {v} → {fix}");
                    }
                    else if (type == "Ammo" && v.StartsWith("AMMO_", StringComparison.OrdinalIgnoreCase)
                             && AmmoFix.TryGetValue(v, out fix))
                    {
                        edit[subLine] = "    SubType: " + fix;
                        nSub++;
                    }
                }

                // 2) Armor 가 아닌데 ArmorLevel
                if (armLine >= 0 && type != "Armor")
                {
                    drop.Add(armLine);
                    nArm++;
                }

                // 3) 장비인데 Locations 없음
                if (!hasLoc && (type == "Armor" || type == "ShadowGear"))
                {
                    LuaItem it;
                    var loc = new List<string>();
                    if (items.TryGetValue(id, out it))
                        loc = ItemClassifier.Locations(it.DescJoined, it.Costume);

                    if (loc.Count > 0 && typeLine >= 0)
                    {
                        var add = new List<string> { "    Locations:" };
                        foreach (string l in loc) add.Add("      " + l + ": true");
                        insertAfter[typeLine] = add;
                        nLoc++;
                        if (samples.Count < 6)
                            samples.Add($"{id}: Locations 복원 {string.Join(",", loc)}");
                    }
                    else if (typeLine >= 0)
                    {
                        edit[typeLine] = "    Type: Etc";
                        if (armLine >= 0) drop.Add(armLine);
                        foreach (int g in gearLines) drop.Add(g);
                        nEtc++;
                        if (samples.Count < 6) samples.Add($"{id}: 부위 불명 → Type: Etc");
                    }
                }

                // 5) 악기는 남성, 채찍은 여성 전용이다 (itemdb.cpp:1259).
                //    안 맞으면 rAthena 가 "always male-only / female-only" 로 경고한다.
                if (type == "Weapon" && subLine >= 0)
                {
                    string sub = subRx.Match(lines[subLine].TrimEnd((char)13)).Groups[1].Value;
                    string want = string.Equals(sub, "Musical", StringComparison.OrdinalIgnoreCase) ? "Male"
                                : string.Equals(sub, "Whip", StringComparison.OrdinalIgnoreCase) ? "Female"
                                : "";
                    if (want.Length > 0 && !string.Equals(gender, want, StringComparison.OrdinalIgnoreCase))
                    {
                        if (genderLine >= 0) edit[genderLine] = "    Gender: " + want;
                        else
                        {
                            List<string> cur;
                            if (!insertAfter.TryGetValue(subLine, out cur))
                                insertAfter[subLine] = cur = new List<string>();
                            cur.Add("    Gender: " + want);
                        }
                        nGender++;
                        if (samples.Count < 6) samples.Add($"{id}: {sub} → Gender: {want}");
                    }
                }

                // 3b) ArmorLevel 값이 클라이언트 설명문과 다르면 맞춘다.
                //     설명문에 "방어구 레벨 : ^7777772" 처럼 그대로 적혀 있다.
                //     예전 생성기가 무조건 1 을 박아서 2레벨 방어구가 틀려 있었다.
                if (type == "Armor" && armLine >= 0 && !drop.Contains(armLine))
                {
                    LuaItem? li;
                    if (items.TryGetValue(id, out li))
                    {
                        int want = DescArmorLevel(li.DescJoined);
                        var cm = Regex.Match(lines[armLine].TrimEnd((char)13), @"^    ArmorLevel:\s*(\d+)");
                        if (want > 0 && cm.Success && cm.Groups[1].Value != want.ToString())
                        {
                            edit[armLine] = "    ArmorLevel: " + want;
                            nArm++;
                            if (samples.Count < 8)
                                samples.Add($"{id} ArmorLevel {cm.Groups[1].Value} → {want}");
                        }
                    }
                }

                // 4) Armor 인데 ArmorLevel 이 없으면 rAthena 가 경고하며 1 을 넣는다.
                //    미리 적어두면 경고가 안 뜬다.
                if (type == "Armor" && armLine < 0 && typeLine >= 0 && !edit.ContainsKey(typeLine))
                {
                    List<string> cur;
                    if (!insertAfter.TryGetValue(typeLine, out cur))
                        insertAfter[typeLine] = cur = new List<string>();
                    cur.Add("    ArmorLevel: 1");
                    nArm++;
                }
            }

            int changed = nSub + nArm + nLoc + nEtc + nGender;
            string name = Path.GetFileName(path);
            if (changed == 0) return 0;

            log.Add($"      {name,-22} SubType {nSub} / ArmorLevel {nArm} / Locations {nLoc} / Etc강등 {nEtc} / Gender {nGender}");
            foreach (string x in samples) log.Add("          " + x);

            if (dryRun) { log.Add("          (미리보기 - 저장 안 함)"); return changed; }

            var outp = new List<string>(lines.Length + 32);
            for (int i = 0; i < lines.Length; i++)
            {
                if (drop.Contains(i)) continue;
                string v;
                outp.Add(edit.TryGetValue(i, out v) ? v : lines[i]);
                List<string> add;
                if (insertAfter.TryGetValue(i, out add)) outp.AddRange(add);
            }

            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            DbText.Write(path, string.Join(NL.ToString(), outp));
            log.Add("          저장 완료");
            return changed;
        }

        /// <summary>
        /// item_group_db 에 있는데 IG_ 상수가 없는 그룹을 채운다.
        ///
        /// itemdb.cpp 의 ItemGroupDatabase 는 "IG_" + 그룹이름 을 script_get_constant 로
        /// 찾는다. 상수가 없으면 그 그룹은 로딩 단계에서 통째로 무시된다.
        /// 에러도 안 나고, 상자를 열어도 아무것도 안 나온다.
        /// </summary>
        /// <summary>설명문의 "방어구 레벨 : N". 없으면 0.</summary>
        private static int DescArmorLevel(string desc)
        {
            var m = Regex.Match(Regex.Replace(desc, @"\^[0-9a-fA-F]{6}", ""),
                                @"방어구\s*레벨\s*:\s*(\d+)");
            int v;
            return m.Success && int.TryParse(m.Groups[1].Value, out v) ? v : 0;
        }

        private static void WriteBak(string path, string text, bool backup)
        {
            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            DbText.Write(path, text);
        }

        /// <summary>
        /// 유니코드 문장부호가 뭉개진 자리를 되살린다.
        ///
        /// rAthena 가 upstream 에서 받은 파일에 이런 게 섞여 있다.
        ///   Name: Old King?셲 Crown          ← 원래 Old King’s Crown
        ///   Name: Movement Speed ?뗢?딬ncrease ← 원래 Movement Speed Increase
        ///
        /// 정체는 UTF-8 의 e2 80 xx (일반 문장부호 영역)다. 그 파일을 CP949 로
        /// 읽는 과정에서 앞 두 바이트 e2 80 이 '?' 하나로 치환되고 셋째 바이트만
        /// 남았다. 남은 셋째 바이트가 원래 글자를 알려준다.
        ///   99 → ’   9c → “   8b → 제로폭 공백 …
        ///
        /// 바이트가 우연히 CP949 로 성립해버려서 (99 73 = "셲") 인코딩 검사로는
        /// 안 잡힌다. 그래서 이 잔해 형태를 직접 찾는다.
        ///
        /// 잔해 목록에 있는 조합만 건드린다. "선물상자?" 처럼 멀쩡한 물음표나
        /// "게페니아의 고서(水)" 같은 한자는 손대지 않는다.
        /// </summary>
        private static readonly Dictionary<byte, byte[]> Mangled = new Dictionary<byte, byte[]>
        {
            { 0x8b, new byte[0] }, { 0x8c, new byte[0] }, { 0x8d, new byte[0] },   // 제로폭
            { 0x98, new[] { (byte)'\'' } }, { 0x99, new[] { (byte)'\'' } },        // ‘ ’
            { 0x9c, new[] { (byte)'"'  } }, { 0x9d, new[] { (byte)'"'  } },        // “ ”
            { 0x93, new[] { (byte)'-'  } }, { 0x94, new[] { (byte)'-'  } },        // – —
            { 0xa6, new[] { (byte)'.', (byte)'.', (byte)'.' } },                   // …
        };

        private static int FixMangledText(string root, bool dryRun, bool backup,
                                          List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(root, "db", "re");
            string[] files =
            {
                "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml",
                "item_combos.yml", "item_group_db.yml", "item_reform.yml",
            };

            int fixedCount = 0;
            var shown = new List<string>();

            foreach (string f in files)
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;

                byte[] data = File.ReadAllBytes(p);
                int hits = 0;

                // 잔해가 겹쳐 있는 경우가 있다.
                //   3f 8b e2 3f 8b  ← "e2 80 8b" 두 개가 뭉개져 서로 물린 형태
                // 한 번 훑으면 앞쪽만 걷히고 뒤가 다시 3f 8b 로 남는다.
                // 그래서 더 이상 안 바뀔 때까지 돌린다.
                for (int pass = 0; pass < 8; pass++)
                {
                    var outp = new List<byte>(data.Length);
                    int round = 0;

                    for (int i = 0; i < data.Length; i++)
                    {
                        byte b = data[i];

                        byte[] rep;
                        if (b == 0x3F && i + 1 < data.Length && Mangled.TryGetValue(data[i + 1], out rep))
                        {
                            outp.AddRange(rep);
                            i++;              // 잔해 바이트도 같이 소비
                            round++;
                            continue;
                        }
                        // 짝을 잃고 홀로 남은 e2 (뒤가 '?' 라 CP949 로도 성립하지 않는다)
                        if (b == 0xE2 && i + 1 < data.Length && data[i + 1] == 0x3F)
                        {
                            round++;
                            continue;
                        }
                        outp.Add(b);
                    }

                    if (round == 0) break;
                    hits += round;
                    data = outp.ToArray();
                }

                if (hits == 0) continue;
                fixedCount += hits;
                shown.Add($"{f}: {hits}곳");
                if (!dryRun)
                {
                    if (backup)
                    {
                        string bak = p + ".bak";
                        for (int i = 1; File.Exists(bak); i++) bak = p + ".bak" + i;
                        File.Copy(p, bak);
                    }
                    File.WriteAllBytes(p, data);
                }
            }

            if (fixedCount == 0) return 0;
            log.Add($"      깨진 문장부호 {fixedCount}곳 ({string.Join(" / ", shown)})");
            if (dryRun) log.Add("        (미리보기 - 저장 안 함)");
            return fixedCount;
        }

        /// <summary>
        /// 그룹 상수 보충만 따로 돌린다.
        ///
        /// 0단계는 2단계보다 먼저 돈다. 그래서 2단계가 이번 실행에서 만든
        /// 상자 그룹의 IG_ 상수는 그때 잡히지 않고 다음 실행까지 밀린다.
        /// 두 번 돌려야 하는 꼴이라, 모든 단계가 끝난 뒤 한 번 더 훑는다.
        /// </summary>
        public static void GroupConstantsOnly(string rathenaRoot, bool dryRun, bool backup,
                                              List<string> log, List<string> warn)
        {
            FixGroupConstants(rathenaRoot, dryRun, backup, log, warn);
        }


        /// <summary>
        /// 원본이 CRLF 였으면 CRLF 로 되돌린다.
        ///
        /// 저장소가 core.autocrlf=true 라 src 의 소스 파일은 작업본에서 CRLF 다.
        /// 읽을 때 LF 로 정규화해 놓고 그대로 저장하면 파일 전체 줄바꿈이 바뀌어
        /// 손대지 않은 줄까지 전부 diff 에 뜬다.
        /// </summary>
        private static string KeepEol(string original, string text)
        {
            return original.Contains("\r\n") ? text.Replace("\n", "\r\n") : text;
        }

        private static int FixGroupConstants(string root, bool dryRun, bool backup,
                                             List<string> log, List<string> warn)
        {
            string groupF = Path.Combine(root, "db", "re", "item_group_db.yml");
            string hpp = Path.Combine(root, "src", "map", "itemdb.hpp");
            string cst = Path.Combine(root, "src", "map", "script_constants.hpp");
            if (!File.Exists(groupF) || !File.Exists(hpp) || !File.Exists(cst)) return 0;

            string g = DbText.Read(groupF);
            var groups = Regex.Matches(g, @"(?m)^  - Group: (\S+)")
                              .Cast<Match>().Select(m => m.Groups[1].Value)
                              .Distinct(StringComparer.Ordinal).ToList();

            string hRaw = DbText.Read(hpp);
            string h = hRaw.Replace("\r\n", NL.ToString());
            string cRaw = DbText.Read(cst);
            string c = cRaw.Replace("\r\n", NL.ToString());

            var needEnum = new List<string>();
            var needExport = new List<string>();
            foreach (string n in groups)
            {
                string sym = "IG_" + n;

                // 대소문자를 구분하면 안 된다.
                //
                // item_group_db.yml 의 그룹명은 2,996개 중 2,992개가 전부 대문자인데
                // 딱 4개만 혼합이다 (Splendid_Box2, LI_Nyangvine_Box1_26 ...).
                // 그런데 itemdb.hpp 에는 IG_SPLENDID_BOX2 로 이미 들어 있다.
                // 대소문자를 따지면 "없다" 고 보고 IG_Splendid_Box2 를 또 넣게 되어
                // 같은 뜻의 상수가 둘이 된다.
                //
                // rAthena 의 script_get_constant 는 대소문자를 안 가리므로
                // getgroupitem(IG_Splendid_Box2) 는 대문자 상수로 잘 풀린다.
                //
                // "IG_BLUEBOX = 1," 처럼 값이 붙은 형태도 놓치면 안 된다.
                if (!Regex.IsMatch(h, @"(?m)^\s*" + Regex.Escape(sym) + @"\s*(=[^,]*)?,\s*$",
                                   RegexOptions.IgnoreCase))
                    needEnum.Add(sym);
                if (c.IndexOf("export_constant(" + sym + ")",
                              StringComparison.OrdinalIgnoreCase) < 0)
                    needExport.Add(sym);
            }
            if (needEnum.Count == 0 && needExport.Count == 0) return 0;

            int n2 = Math.Max(needEnum.Count, needExport.Count);
            log.Add($"      IG_ 상수 없는 아이템그룹 {n2}개");
            foreach (string x in needEnum.Concat(needExport).Distinct().Take(10))
                log.Add("        " + x);
            if (dryRun) { log.Add("        (미리보기 - 저장 안 함)"); return n2; }

            if (needEnum.Count > 0)
            {
                var mMax = Regex.Match(h, @"(?m)^([ \t]*)IG_MAX[ \t]*$");
                if (!mMax.Success) warn.Add("교정: itemdb.hpp 에서 IG_MAX 를 찾지 못했습니다.");
                else
                {
                    string ind = mMax.Groups[1].Value;
                    h = h.Substring(0, mMax.Index)
                      + string.Concat(needEnum.Select(x => ind + x + "," + NL))
                      + h.Substring(mMax.Index);
                    WriteBak(hpp, KeepEol(hRaw, h), backup);
                    log.Add($"        src/map/itemdb.hpp: 상수 {needEnum.Count}개 추가");
                }
            }

            if (needExport.Count > 0)
            {
                var all = Regex.Matches(c, @"(?m)^([ \t]*)export_constant\(IG_\w+\);[ \t]*$");
                if (all.Count == 0) warn.Add("교정: script_constants.hpp 에서 IG_ export 를 찾지 못했습니다.");
                else
                {
                    var last = all[all.Count - 1];
                    string ind = last.Groups[1].Value;
                    int at = last.Index + last.Length;
                    if (at < c.Length && c[at] == NL) at++;
                    c = c.Substring(0, at)
                      + string.Concat(needExport.Select(x => ind + "export_constant(" + x + ");" + NL))
                      + c.Substring(at);
                    WriteBak(cst, KeepEol(cRaw, c), backup);
                    log.Add($"        src/map/script_constants.hpp: export {needExport.Count}개 추가");
                }
            }
            log.Add("        ※ 서버 재컴파일이 필요합니다.");
            return n2;
        }


        /// <summary>
        /// 실행될 수 없는 Script 를 떼어낸다.
        ///
        /// Type: Etc 이고 SubType 이 없으면 장착도, 슬롯 삽입도 안 된다.
        /// 그래서 Script 가 있어도 절대 돌지 않는다. rAthena 원본에는 이런 항목이
        /// 0건이다.
        ///
        /// 그런데 설명문에는 효과가 적혀 있어서 자동변환이 여기에 Script 를 넣는다.
        ///   "오토매틱 모듈(거스트 헤일) … 오토매틱 오브(거스트 헤일)의 효능을 부여할 수 있다"
        /// 이건 이 아이템의 효과가 아니라, 이걸 재료로 만들어지는 인챈트 카드의
        /// 효과다. 실제로 314272 오토매틱 오브(Type: Card / SubType: Enchant)에
        /// 같은 내용이 이미 들어 있다.
        ///
        /// "구현하세요" TODO 도 같이 지운다. 여기에 구현할 게 아니기 때문이다.
        /// </summary>
        private static int FixDeadScripts(string dbRe, bool dryRun, bool backup,
                                          List<string> log, List<string> warn)
        {
            int n = 0;
            foreach (string f in new[] { "item_db_etc.yml", "item_db_usable.yml", "item_db_equip.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;

                string orig = DbText.Read(p);
                string text = orig.Replace("\r\n", "\n");
                var blocks = Regex.Split(text, @"(?m)^(?=  - Id: )");
                int hit = 0;

                for (int i = 0; i < blocks.Length; i++)
                {
                    string b = blocks[i];
                    if (!Regex.IsMatch(b, @"^  - Id: \d+")) continue;
                    if (!Regex.IsMatch(b, @"(?m)^    Type: Etc\s*$")) continue;
                    if (Regex.IsMatch(b, @"(?m)^    SubType:")) continue;
                    if (!Regex.IsMatch(b, @"(?m)^    Script:")) continue;

                    string fixedBlock = Regex.Replace(b, @"(?m)^    Script: \|\n(?:      .*\n?)*", "");
                    fixedBlock = Regex.Replace(fixedBlock, @"(?m)^    # TODO.*(?:\n|$)(?:^    #   .*(?:\n|$))*", "");
                    if (fixedBlock == b) continue;

                    var idm = Regex.Match(b, @"^  - Id: (\d+)");
                    var nm = Regex.Match(b, @"(?m)^    Name: (.*)$");
                    log.Add("        죽은 Script 제거  " + idm.Groups[1].Value
                            + "  " + (nm.Success ? nm.Groups[1].Value.Trim() : ""));
                    blocks[i] = fixedBlock;
                    hit++;
                }

                if (hit == 0) continue;
                n += hit;
                if (!dryRun) WriteBak(p, KeepEol(orig, string.Concat(blocks)), backup);
            }

            if (n > 0) log.Add($"      실행될 수 없는 Script {n}건 제거 (Type: Etc 는 Script 가 안 돈다)");
            return n;
        }

        private static readonly string[] NameTblFiles =
            { "itemdbnametbl.lub", "itemdbnametbl.lua" };

        /// <summary>
        /// 이름표에 없는 아이템의 이름을 더 얻을 수 있는 곳.
        ///
        /// 라피네 상자 lua 는 대상 아이템을 { "AegisName", 번호 } 짝으로 적는다.
        ///     TargetItems = { { "S_Circlet_Of_Time_KR", 400998 }, ... }
        /// itemdbnametbl 에 없는 아이템도 여기에는 있다. 실제로 11개가
        /// 이름표에 없어서 aegis_400998 같은 임시 이름으로 남아 있었다.
        /// </summary>
        private static readonly string[] LapineFiles =
            { "lapineupgradebox.lub", "lapineupgradebox.lua",
              "lapineddukddakbox.lub", "lapineddukddakbox.lua" };

        /// <summary>
        /// aegis_&lt;번호&gt; 로 들어간 임시 이름을 클라이언트 이름표의 진짜 이름으로 되돌린다.
        ///
        /// itemdbnametbl 은 키 형식이 둘이다.
        ///   Thanos_TSword_AD = 600016        보통은 맨 이름
        ///   ["26_5_Circlet_AT"] = 401340     숫자로 시작하면 Lua 식별자가 못 되어
        ///                                    대괄호+따옴표로 감싼다 (22건)
        /// 예전 파서가 대괄호 형식을 못 읽어서 그 항목들이 aegis_401340 처럼
        /// 떨어졌다. 파서는 고쳤지만 이미 쓰인 파일은 그대로라 여기서 되돌린다.
        ///
        /// 이름은 item_combos.yml·item_reform.yml 등에서도 참조하므로
        /// db/re 의 모든 yml 을 같이 바꾼다. 진짜 이름이 이미 다른 아이템에
        /// 쓰이고 있으면 건드리지 않는다.
        /// </summary>
        private static int FixPlaceholderNames(string dbRe, string nameTblPath, string container,
                                               bool dryRun, bool backup,
                                               List<string> log, List<string> warn)
        {
            byte[]? data = SourceFile.Read(nameTblPath, container, NameTblFiles, out _);
            if (data == null) return 0;

            var id2name = new Dictionary<int, string>();
            foreach (Match m in Regex.Matches(LubText.Read(data),
                         @"(?m)^\s*(?:\[""([^""]+)""\]|([^\s=\[\]]+))\s*=\s*(\d+)\s*,?\s*$"))
            {
                int id = int.Parse(m.Groups[3].Value);
                if (!id2name.ContainsKey(id))
                    id2name[id] = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            }
            // 이름표에 없는 것만 라피네 lua 로 메운다. 이름표가 우선이다.
            foreach (string one in LapineFiles)
            {
                byte[]? lap = SourceFile.Read("", container, new[] { one }, out _);
                if (lap == null) continue;
                foreach (Match m in Regex.Matches(LubText.Read(lap),
                             @"\{\s*""(\w+)""\s*,\s*(\d+)\s*\}"))
                {
                    int id = int.Parse(m.Groups[2].Value);
                    if (!id2name.ContainsKey(id)) id2name[id] = m.Groups[1].Value;
                }
            }

            if (id2name.Count == 0) return 0;

            var files = Directory.GetFiles(dbRe, "*.yml", SearchOption.AllDirectories);
            var text = new Dictionary<string, string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in files)
            {
                string s = DbText.Read(p);
                text[p] = s;
                foreach (Match m in Regex.Matches(s, @"(?m)^    AegisName:\s+(\S+)"))
                    taken.Add(m.Groups[1].Value);
            }

            // 고칠 대상 : AegisName 이 aegis_<번호> 이고 이름표에 진짜 이름이 있는 것
            var rename = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string p in files)
            {
                foreach (Match m in Regex.Matches(text[p], @"(?m)^  - Id: (\d+)\r?\n    AegisName:\s+(aegis_\d+)"))
                {
                    int id = int.Parse(m.Groups[1].Value);
                    string real;
                    if (!id2name.TryGetValue(id, out real)) continue;
                    if (taken.Contains(real)) continue;      // 이미 다른 아이템이 쓰는 이름
                    rename[m.Groups[2].Value] = real;
                }
            }
            if (rename.Count == 0) return 0;

            int changed = 0;
            foreach (string p in files)
            {
                string s = text[p], before = s;
                foreach (var kv in rename)
                    s = Regex.Replace(s, @"(?<![A-Za-z0-9_])" + Regex.Escape(kv.Key) + @"(?![A-Za-z0-9_])",
                                      kv.Value);
                if (s == before) continue;
                changed++;
                if (!dryRun) WriteBak(p, KeepEol(before, s), backup);
            }

            log.Add($"      대체 이름 {rename.Count}개 복구 (파일 {changed}개)");
            foreach (var kv in rename.Take(12)) log.Add($"        {kv.Key} → {kv.Value}");
            if (rename.Count > 12) log.Add($"        ... 외 {rename.Count - 12}개");
            return rename.Count;
        }

        /// <summary>
        /// rAthena 가 실제로 갖고 있지 않은 스킬 이름을 바로잡는다.
        ///
        /// bonus2 bSkillAtk,"이름",n 의 이름이 skill_db.yml 에 없으면 서버는
        /// 그 보너스를 그냥 못 건다. 에러도 안 나고 조용히 아무 일도 안 일어난다.
        /// 그래서 눈으로는 절대 안 보인다.
        ///
        /// 실제로 rAthena 원본 item_combos.yml 에 WZ_METEORSTORM 이 2곳 있었다.
        /// 클라이언트 skillid.lub 에도 그런 이름은 없고, 진짜 이름은 WZ_METEOR(83)다.
        ///
        /// 고치는 건 아래 표에 적어둔 것만 한다. 이름이 비슷하다고 마음대로
        /// 바꾸면 엉뚱한 스킬에 보너스가 붙는다. 표에 없는 건 경고만 남긴다.
        /// </summary>
        private static readonly (string Wrong, string Right)[] SkillNameFix =
        {
            // 클라 skillid.lub : WZ_METEOR = 83.  WZ_METEORSTORM 은 존재하지 않는다.
            ("WZ_METEORSTORM", "WZ_METEOR"),

            // 클라 skillid.lub : MG_FIREBOLT = 19.  BOLT 가 한 번 더 붙은 오타다.
            ("MG_FIREBOLTBOLT", "MG_FIREBOLT"),
        };

        private static int FixBadSkillNames(string dbRe, bool dryRun, bool backup,
                                            List<string> log, List<string> warn)
        {
            string skillDb = Path.Combine(dbRe, "skill_db.yml");
            if (!File.Exists(skillDb)) return 0;

            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(DbText.Read(skillDb),
                                              @"(?m)^    Name: (\S+)"))   // 뒤에 # 주석이 붙기도 한다
                known.Add(m.Groups[1].Value);
            if (known.Count == 0) return 0;

            var files = Directory.GetFiles(dbRe, "*.yml", SearchOption.AllDirectories)
                                 .Where(p => !Path.GetFileName(p).StartsWith("skill_", StringComparison.Ordinal))
                                 .ToArray();

            int fixedCount = 0;
            var unknown = new SortedDictionary<string, int>(StringComparer.Ordinal);

            foreach (string p in files)
            {
                string orig = DbText.Read(p);
                string s = orig;

                foreach (var (wrong, right) in SkillNameFix)
                {
                    if (!known.Contains(right)) continue;   // 고칠 이름조차 없으면 손대지 않는다
                    string pat = "(?<=\\\\?\")" + Regex.Escape(wrong) + "(?=\\\\?\")";
                    int n = Regex.Matches(s, pat).Count;
                    if (n == 0) continue;
                    s = Regex.Replace(s, pat, right);
                    fixedCount += n;
                    log.Add($"        {Path.GetFileName(p)}  {wrong} → {right}  {n}곳");
                }

                // 남은 것 중 skill_db 에 없는 이름을 모은다
                foreach (Match m in Regex.Matches(s,
                             @"(?:bonus\d?\s+bSkill\w+\s*,\s*\\?""|getskilllv\(\\?"")(\w+)"))
                {
                    string n = m.Groups[1].Value;
                    if (!known.Contains(n))
                    {
                        int c; unknown.TryGetValue(n, out c); unknown[n] = c + 1;
                    }
                }

                if (s != orig && !dryRun) WriteBak(p, KeepEol(orig, s), backup);
            }

            foreach (var kv in unknown)
                warn.Add($"스킬 이름 '{kv.Key}' 가 skill_db.yml 에 없습니다 ({kv.Value}곳). "
                         + "서버가 이 보너스를 조용히 무시합니다.");

            if (fixedCount > 0) log.Add($"      없는 스킬 이름 {fixedCount}곳 교정");
            return fixedCount;
        }

        /// <summary>
        /// 형제 아이템이 전부 똑같은 "UI 여는 한 줄" 을 갖고 있는데 새 형제만
        /// 비어 있으면 같은 줄을 넣어준다.
        ///
        ///   Amp_Blueprint1 ~ 19  →  item_reform();        20 만 비어 있었다
        ///   Mocadas_Slabs1 ~ 23  →  laphine_synthesis();  24 만 비어 있었다
        ///
        /// 이런 아이템은 스크립트가 없으면 눌러도 아무 일도 안 난다. 클라이언트
        /// 설명문에는 "리폼할 수 있다" 정도만 적혀 있어서 자동변환으로는 안 나온다.
        ///
        /// 함부로 베끼면 안 되므로 조건을 좁게 잡았다.
        ///   - AegisName 에서 끝 숫자를 뗀 어근이 같을 것 (어근 6자 이상)
        ///   - 스크립트를 가진 형제가 3개 이상이고 전부 완전히 같을 것
        ///   - 그 스크립트가 인자 없는 함수 호출 한 줄일 것
        ///     (item_reform(); 처럼. 수치가 든 bonus 는 형제마다 달라야 정상이라 제외)
        /// </summary>
        /// <summary>
        /// 자리표시 이름만 다시 훑는다.
        ///
        /// 0단계는 맨 앞에서 돌기 때문에 2단계가 그때 만든 아이템은 못 본다.
        /// 실제로 400998·420799~420802 다섯 개가 aegis_400998 인 채로 남아
        /// laphine_upgrade.yml 이 임시 이름을 참조하고 있었다.
        /// 그래서 아이템이 전부 들어간 뒤 한 번 더 부른다.
        /// </summary>
        public static void PlaceholderNamesOnly(string rathenaRoot, string nameTblPath, string container,
                                                bool dryRun, bool backup,
                                                List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe)) return;
            FixPlaceholderNames(dbRe, nameTblPath, container, dryRun, backup, log, warn);
        }

        public static void FamilyScriptsOnly(string rathenaRoot, bool dryRun, bool backup,
                                             List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe)) return;

            var files = new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" };
            var text = new Dictionary<string, string>();
            var blocks = new Dictionary<string, List<(int Start, int Len, int Id, string Aegis, string? Script)>>();

            foreach (string f in files)
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;
                string s = DbText.Read(p).Replace("\r\n", "\n");
                text[p] = s;
                var list = new List<(int, int, int, string, string?)>();
                foreach (Match m in Regex.Matches(s, @"(?m)^  - Id: (\d+)\n    AegisName:\s+(\S+)\n(?:(?!  - Id: ).*\n?)*"))
                {
                    var sm = Regex.Match(m.Value, @"(?m)^    Script: \|\n((?:      .*\n)+)");
                    list.Add((m.Index, m.Length, int.Parse(m.Groups[1].Value), m.Groups[2].Value,
                              sm.Success ? sm.Groups[1].Value : null));
                }
                blocks[p] = list;
            }

            // 어근별로 모은다
            var fam = new Dictionary<string, List<(string File, int Idx, int Id, string Aegis, string? Script)>>(
                          StringComparer.Ordinal);
            foreach (var kv in blocks)
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var b = kv.Value[i];
                    string root = Regex.Replace(b.Aegis, @"\d+$", "");
                    if (root.Length < 6) continue;
                    if (!fam.TryGetValue(root, out var l)) fam[root] = l = new List<(string, int, int, string, string?)>();
                    l.Add((kv.Key, i, b.Id, b.Aegis, b.Script));
                }

            var todo = new List<(string File, int Idx, int Id, string Aegis, string Script)>();
            foreach (var kv in fam)
            {
                var withS = kv.Value.Where(x => x.Script != null).ToList();
                var without = kv.Value.Where(x => x.Script == null).ToList();
                if (without.Count == 0 || withS.Count < 3) continue;

                var uniq = withS.Select(x => x.Script!.Trim()).Distinct(StringComparer.Ordinal).ToList();
                if (uniq.Count != 1) continue;

                // 인자 없는 함수 호출 한 줄만 허용한다
                string only = uniq[0].Trim();
                if (!Regex.IsMatch(only, @"^\s*[a-z_][a-z0-9_]*\(\s*\)\s*;\s*$", RegexOptions.IgnoreCase)) continue;

                foreach (var x in without) todo.Add((x.File, x.Idx, x.Id, x.Aegis, only));
            }
            if (todo.Count == 0) { log.Add("      형제 스크립트: 채울 것 없음"); return; }

            log.Add($"      형제 스크립트 {todo.Count}건 보충");
            foreach (var x in todo) log.Add($"        {x.Id}  {x.Aegis} → {x.Script}");
            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            // 뒤에서부터 넣어야 앞쪽 오프셋이 안 밀린다
            foreach (var grp in todo.GroupBy(x => x.File))
            {
                string s = text[grp.Key];
                foreach (var x in grp.OrderByDescending(x => blocks[grp.Key][x.Idx].Start))
                {
                    var b = blocks[grp.Key][x.Idx];
                    string body = s.Substring(b.Start, b.Len).TrimEnd('\n');
                    string add = "\n    Script: |\n      " + x.Script + "\n";
                    s = s.Substring(0, b.Start) + body + add + s.Substring(b.Start + b.Len);
                }
                string orig = DbText.Read(grp.Key);
                WriteBak(grp.Key, KeepEol(orig, s), backup);
                log.Add("      저장: " + Path.GetFileName(grp.Key));
            }
        }

        /// <summary>
        /// getenchantgrade() 를 쓰는데 Gradable: true 가 없는 장비를 고친다.
        ///
        /// 그 상태면 등급이 안 붙어서 "[D등급] …" 이하 옵션이 전부 죽는다.
        /// 서버는 아무 말도 안 하므로 눈으로는 안 보인다.
        /// </summary>
        private static int FixGradable(string dbRe, bool dryRun, bool backup,
                                       List<string> log, List<string> warn)
        {
            string p = Path.Combine(dbRe, "item_db_equip.yml");
            if (!File.Exists(p)) return 0;

            string orig = DbText.Read(p);
            string text = orig.Replace("\r\n", "\n");
            var blocks = Regex.Split(text, @"(?m)^(?=  - Id: )");
            int n = 0;
            var sample = new List<string>();

            for (int i = 0; i < blocks.Length; i++)
            {
                string b = blocks[i];
                if (!Regex.IsMatch(b, @"^  - Id: \d+")) continue;
                if (!b.Contains("getenchantgrade")) continue;
                if (Regex.IsMatch(b, @"(?m)^    Gradable:")) continue;

                const string line = "    Gradable: true\n";
                var m = Regex.Match(b, @"(?m)^    Refineable: .*\n");
                string fixedBlock;
                if (m.Success) fixedBlock = b.Insert(m.Index + m.Length, line);
                else
                {
                    var v = Regex.Match(b, @"(?m)^    (View|Trade|Script):");
                    fixedBlock = v.Success ? b.Insert(v.Index, line) : b.TrimEnd('\n') + "\n" + line;
                }
                blocks[i] = fixedBlock;
                n++;
                if (sample.Count < 8)
                {
                    var id = Regex.Match(b, @"^  - Id: (\d+)");
                    var nm = Regex.Match(b, @"(?m)^    Name: (.*)$");
                    sample.Add(id.Groups[1].Value + "  " + (nm.Success ? nm.Groups[1].Value.Trim() : ""));
                }
            }
            if (n == 0) return 0;

            log.Add($"      Gradable 누락 {n}건 보충 (등급 옵션이 죽어 있었다)");
            foreach (string x in sample) log.Add("        " + x);
            if (n > sample.Count) log.Add($"        ... 외 {n - sample.Count}개");

            if (!dryRun) WriteBak(p, KeepEol(orig, string.Concat(blocks)), backup);
            return n;
        }

        /// <summary>
        /// 라피네 상자 아이템에 창을 여는 스크립트를 넣는다.
        ///
        ///   laphine_upgrade.yml 에 상자로 올라간 아이템   → laphine_upgrade();
        ///   laphine_synthesis.yml 에 상자로 올라간 아이템 → laphine_synthesis();
        ///
        /// 없으면 아이템을 눌러도 창이 안 열린다. 로딩 에러도 안 난다.
        ///
        /// 근거는 이미 들어가 있는 것들이다.
        ///   업그레이드 상자 157개 중 154개가 스크립트를 갖고 있다 (150+4)
        ///   합성 상자 222개 중 221개가 갖고 있다
        /// 사실상 규칙이다.
        ///
        /// 이미 뭔가 적혀 있으면 건드리지 않는다. 업그레이드 상자인데
        /// laphine_synthesis() 를 쓰는 것이 4개 있는데 그건 그대로 둔다.
        /// 실행되지 않는 "구현하세요" TODO 주석은 같이 지운다.
        /// </summary>
        public static void LaphineScriptsOnly(string rathenaRoot, bool dryRun, bool backup,
                                              List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe)) return;

            var want = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (file, call) in new[] { ("laphine_upgrade.yml", "laphine_upgrade();"),
                                                 ("laphine_synthesis.yml", "laphine_synthesis();") })
            {
                string p = Path.Combine(dbRe, file);
                if (!File.Exists(p)) continue;
                foreach (Match m in Regex.Matches(DbText.Read(p), @"(?m)^  - Item: (\S+)"))
                    if (!want.ContainsKey(m.Groups[1].Value)) want[m.Groups[1].Value] = call;
            }
            if (want.Count == 0) return;

            int n = 0;
            var sample = new List<string>();
            foreach (string f in new[] { "item_db_usable.yml", "item_db_etc.yml", "item_db_equip.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;

                string orig = DbText.Read(p);
                var blocks = Regex.Split(orig.Replace("\r\n", "\n"), @"(?m)^(?=  - Id: )");
                bool touched = false;

                for (int i = 0; i < blocks.Length; i++)
                {
                    string b = blocks[i];
                    var hm = Regex.Match(b, @"^  - Id: (\d+)\n    AegisName:\s+(\S+)");
                    if (!hm.Success) continue;

                    string call;
                    if (!want.TryGetValue(hm.Groups[2].Value, out call)) continue;
                    if (Regex.IsMatch(b, @"(?m)^    (Script|EquipScript):")) continue;

                    int nl = 0;
                    while (nl < b.Length && b[b.Length - 1 - nl] == '\n') nl++;
                    string body = b.Substring(0, b.Length - nl);
                    string tail = b.Substring(b.Length - nl);

                    // 실행되지 않는 TODO 주석은 지운다
                    body = Regex.Replace(body, @"(?m)^    # TODO.*(?:\n|$)(?:^    #   .*(?:\n|$))*", "");

                    blocks[i] = body.TrimEnd('\n') + "\n    Script: |\n      " + call + "\n" + tail;
                    touched = true;
                    n++;
                    if (sample.Count < 8)
                        sample.Add(hm.Groups[1].Value + "  " + hm.Groups[2].Value + " → " + call);
                }
                if (touched && !dryRun) WriteBak(p, KeepEol(orig, string.Concat(blocks)), backup);
            }

            if (n == 0) { log.Add("      라피네 창 스크립트: 채울 것 없음"); return; }
            log.Add($"      라피네 창 스크립트 {n}건 보충 (없으면 창이 안 열린다)");
            foreach (string x in sample) log.Add("        " + x);
            if (n > sample.Count) log.Add($"        ... 외 {n - sample.Count}개");
        }
    }
}
