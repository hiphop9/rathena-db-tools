using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 5단계 — 모자 효과 상수.
    ///
    /// hateffectids.lub 의 HatEFID 표를 rAthena 소스에 맞춘다.
    ///   src/map/script.hpp            enum 의 HAT_EF_MAX 앞에 추가
    ///   src/map/script_constants.hpp  export_constant 추가
    ///
    /// enum 에 값을 안 적고 순서로만 번호가 매겨지므로, 순서가 곧 ID 다.
    /// 그래서 **끝에 덧붙이기만** 한다. 중간에 끼워 넣으면 뒤쪽 상수의 번호가
    /// 전부 밀려서 이미 쓰고 있는 아이템들이 다른 효과를 내게 된다.
    /// 기존 부분이 클라이언트와 어긋나 있으면 손대지 않고 경고만 남긴다.
    ///
    /// 클라이언트는 대소문자만 다른 이름을 둘 다 가질 수 있다
    /// (HAT_EF_BLACK_THUNDER=159, HAT_EF_black_thunder=219).
    /// C++ 는 그럴 수 없어서 rAthena 는 뒤엣것에 밑줄을 붙인다. 같은 규칙을 쓴다.
    /// </summary>
    public static class HatEffectStage
    {
        private static readonly string[] Names =
            { "hateffectids.lub", "hateffectids.lua" };

        private const char NL = (char)10;

        /// <summary>
        /// BOM 없는 UTF-8.
        ///
        /// Encoding.UTF8 은 저장할 때 BOM(EF BB BF)을 붙인다. 원본에 없던 BOM 이
        /// 파일 첫 줄에 끼면 손대지 않은 첫 줄까지 diff 에 뜬다.
        /// 실제로 script.hpp 의 저작권 줄이 바뀐 것처럼 보였다.
        /// </summary>
        private static readonly Encoding NoBom = new UTF8Encoding(false);

        /// <summary>db/re 의 yml 은 CP949 다.</summary>
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        public static void Run(string rathenaRoot, string container, string explicitPath,
                               bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  5단계 — 모자 효과 (HAT_EF_)                       ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            SyncConstants(rathenaRoot, container, explicitPath, dryRun, backup, log, warn);
            PatchItemDb(rathenaRoot, dryRun, backup, log, warn);
        }

        /// <summary>클라이언트 hateffectids.lub 를 src/map 상수와 맞춘다.</summary>
        private static void SyncConstants(string rathenaRoot, string container, string explicitPath,
                                          bool dryRun, bool backup,
                                          List<string> log, List<string> warn)
        {

            string map = Path.Combine(rathenaRoot, "src", "map");
            string hpp = Path.Combine(map, "script.hpp");
            string cst = Path.Combine(map, "script_constants.hpp");
            if (!File.Exists(hpp) || !File.Exists(cst))
            {
                warn.Add("모자효과: src/map 을 찾지 못해 건너뜁니다.");
                return;
            }

            string? found;
            byte[]? data = SourceFile.Read(explicitPath, container, Names, out found);
            if (data == null)
            {
                warn.Add("모자효과: hateffectids.lub 를 찾지 못했습니다. " + SourceFile.LastError);
                return;
            }
            log.Add($"      {Path.GetFileName(found)}  ({data.Length:N0} bytes)");

            // ── 클라이언트 표 ──
            string lua = LubText.Read(data);
            var client = new SortedDictionary<int, string>();
            foreach (Match m in Regex.Matches(lua, @"([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(\d+)"))
            {
                string n = m.Groups[1].Value;
                if (!n.StartsWith("HAT_EF_") && !n.StartsWith("FOOTPRINT_EF_")) continue;
                client[int.Parse(m.Groups[2].Value)] = n;
            }
            if (client.Count == 0)
            {
                warn.Add("모자효과: hateffectids 에서 항목을 못 읽었습니다.");
                return;
            }
            log.Add($"      클라이언트 효과 {client.Count}개 (최대 {client.Keys.Last()})");

            // ── 서버 enum ──
            string hppText = File.ReadAllText(hpp, Encoding.UTF8);
            var em = Regex.Match(hppText, @"(HAT_EF_MIN[^,]*,)(.*?)(\r?\n[ \t]*HAT_EF_MAX)",
                                 RegexOptions.Singleline);
            if (!em.Success)
            {
                warn.Add("모자효과: script.hpp 에서 HAT_EF_MIN~HAT_EF_MAX 구간을 못 찾았습니다.");
                return;
            }

            var server = new List<string>();
            foreach (string raw in em.Groups[2].Value.Split(NL))
            {
                string line = Regex.Replace(raw, @"//.*$", "").Trim().TrimEnd(',').Trim();
                if (Regex.IsMatch(line, @"^[A-Za-z_][A-Za-z0-9_]*$")) server.Add(line);
            }
            log.Add($"      서버 상수 {server.Count}개");

            // ── 기존 구간이 어긋나면 손대지 않는다 ──
            var mismatch = new List<string>();
            for (int i = 0; i < server.Count; i++)
            {
                int id = i + 1;
                string c;
                if (!client.TryGetValue(id, out c)) continue;
                if (!SameName(c, server[i]))
                    mismatch.Add($"{id}: 서버 {server[i]} / 클라 {c}");
            }
            if (mismatch.Count > 0)
            {
                warn.Add($"모자효과: 기존 상수 {mismatch.Count}건이 클라이언트와 어긋나 추가를 중단했습니다. " +
                         "순서가 곧 ID 라서 함부로 고치면 기존 아이템 효과가 전부 밀립니다.");
                foreach (string x in mismatch.Take(10)) log.Add("        " + x);
                return;
            }

            // ── 뒤에 붙일 것 고르기 ──
            var taken = new HashSet<string>(server, StringComparer.OrdinalIgnoreCase);
            var add = new List<string>();
            for (int id = server.Count + 1; id <= client.Keys.Last(); id++)
            {
                string c;
                if (!client.TryGetValue(id, out c))
                {
                    // 번호가 비면 자리를 채워야 뒤가 안 밀린다
                    add.Add(Unique("HAT_EF_RESERVED_" + id, taken));
                    continue;
                }
                add.Add(Unique(c.ToUpperInvariant(), taken));
            }

            if (add.Count == 0)
            {
                log.Add("      추가할 상수 없음 (이미 최신)");
                return;
            }

            log.Add($"      상수 {add.Count}개 추가 (ID {server.Count + 1} ~ {client.Keys.Last()})");
            foreach (string x in add.Take(15)) log.Add("        " + x);
            if (add.Count > 15) log.Add($"        ... 외 {add.Count - 15}개");

            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            // ── script.hpp ──
            //
            // 원본 줄바꿈을 그대로 쓴다. 저장소가 core.autocrlf=true 라 작업본
            // 소스는 CRLF 인데 LF 로 끼워 넣으면 한 파일에 둘이 섞인다.
            // 실제로 script.hpp 가 CRLF 2,379 + LF 24 인 상태가 됐었다.
            string eol = hppText.Contains("\r\n") ? "\r\n" : "\n";
            string indent = Indent(em.Groups[3].Value);
            var sb = new StringBuilder();
            foreach (string n in add) sb.Append(indent).Append(n).Append(',').Append(eol);
            string body = sb.ToString();
            if (body.EndsWith(eol)) body = body.Substring(0, body.Length - eol.Length);
            string newHpp = hppText.Substring(0, em.Groups[3].Index) + eol
                          + body
                          + hppText.Substring(em.Groups[3].Index);
            Save(hpp, newHpp, backup, NoBom);
            log.Add("      저장: src/map/script.hpp");

            // ── script_constants.hpp ──
            string cstText = File.ReadAllText(cst, Encoding.UTF8);
            string anchor = "export_constant(" + server[server.Count - 1] + ");";
            int at = cstText.LastIndexOf(anchor, StringComparison.Ordinal);
            if (at < 0)
            {
                warn.Add("모자효과: script_constants.hpp 에서 마지막 export 를 못 찾아 enum 만 고쳤습니다.");
                return;
            }
            at += anchor.Length;

            string eol2 = cstText.Contains("\r\n") ? "\r\n" : "\n";
            var sb2 = new StringBuilder();
            foreach (string n in add)
                sb2.Append(eol2).Append("\texport_constant(").Append(n).Append(");");
            Save(cst, cstText.Substring(0, at) + sb2 + cstText.Substring(at), backup, NoBom);
            log.Add("      저장: src/map/script_constants.hpp");
            log.Add("      ※ 서버 재컴파일이 필요합니다.");
        }

        /// <summary>대소문자 무시 비교. rAthena 의 밑줄 접미사도 같은 것으로 본다.</summary>
        private static bool SameName(string client, string server)
        {
            string a = client.ToUpperInvariant();
            string b = server.ToUpperInvariant().TrimEnd('_');
            return a == b || a.TrimEnd('_') == b;
        }

        /// <summary>이미 쓰인 이름이면 밑줄을 붙여 피한다 (rAthena 관례).</summary>
        private static string Unique(string name, HashSet<string> taken)
        {
            string n = name;
            while (!taken.Add(n)) n += "_";
            return n;
        }

        private static string Indent(string s)
        {
            var m = Regex.Match(s, @"\n([ \t]*)");
            return m.Success ? m.Groups[1].Value : "\t";
        }

        private static void Save(string path, string text, bool backup, Encoding enc)
        {
            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            File.WriteAllText(path, text, enc);
        }

        // ── 아이템에 hateffect 붙이기 ────────────────────────────────────────

        /// <summary>hateffect 가 붙을 수 있는 부위. 이미 적용된 121건이 전부 이 안에 있다.</summary>
        private static readonly HashSet<string> HatSlots = new HashSet<string>
        {
            "Head_Top", "Head_Mid", "Head_Low",
            "Costume_Head_Top", "Costume_Head_Mid", "Costume_Head_Low",
            "Costume_Garment",
        };

        /// <summary>
        /// AegisName 이 HAT_EF_ 상수와 같은 아이템에 hateffect 를 채운다.
        ///
        /// 클라이언트에는 "어느 아이템이 어느 모자효과를 쓰는가" 표가 없다.
        /// (effecthatitemtable.lub 은 10개짜리 별개 목록이고, divine-pride 는
        ///  hateffect 를 아예 안 싣는다 — 확실히 있는 6개도 script 가 빈 값이었다.)
        ///
        /// 그래서 이름으로 잇는다. rAthena 가 이미 붙여둔 168건과 대조해 보면
        /// 이 규칙이 발동한 121건이 전부 맞았고 틀린 건 하나도 없었다.
        ///   AegisName == 상수이름         (Camellia_Hair_Pin   → HAT_EF_CAMELLIA_HAIR_PIN)
        ///   AegisName == "C_" + 상수이름  (C_Flutter_Butterfly → HAT_EF_FLUTTER_BUTTERFLY)
        ///
        /// 규칙이 못 잡는 47건은 이미 DB 에 들어 있어서 손해가 없다. 놓치는 건
        /// 괜찮고 엉뚱한 걸 붙이는 게 문제라, 확실한 것만 붙인다.
        ///
        /// 건너뛰는 것
        ///   - 이미 hateffect 가 있는 것
        ///   - sc_start SC_* 로 같은 이펙트를 내는 것 (SC_MOONSTAR·SC_LJOSALFAR 등
        ///     옛 방식. 겹쳐 붙이면 이펙트가 두 번 걸린다)
        ///   - 머리·의상걸칠것이 아닌 부위 (액세서리·신발·일반 걸칠것은 선례 0건)
        ///   - EquipScript/UnEquipScript 가 이미 있는 것 (필드 순서를 못 지킨다)
        /// </summary>
        private static void PatchItemDb(string rathenaRoot, bool dryRun, bool backup,
                                        List<string> log, List<string> warn)
        {
            string hpp = Path.Combine(rathenaRoot, "src", "map", "script.hpp");
            string db = Path.Combine(rathenaRoot, "db", "re", "item_db_equip.yml");
            if (!File.Exists(hpp) || !File.Exists(db)) return;

            var em = Regex.Match(File.ReadAllText(hpp, NoBom),
                                 @"enum e_hat_effects\s*:\s*\w+\s*\{(.*?)\};", RegexOptions.Singleline);
            if (!em.Success) return;

            // 접두사를 뗀 이름 → 원래 상수 이름
            var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match c in Regex.Matches(em.Groups[1].Value, @"\b((?:HAT_EF|FOOTPRINT_EF)_\w+)"))
            {
                string full = c.Groups[1].Value;
                string bare = Regex.Replace(full, @"^(HAT_EF_|FOOTPRINT_EF_)", "");
                if (!byName.ContainsKey(bare)) byName[bare] = full;
            }
            if (byName.Count == 0) return;

            string text = DbText.Read(db).Replace("\r\n", "\n");
            var blocks = Regex.Split(text, @"(?m)^(?=  - Id: )");
            int added = 0;
            var names = new List<string>();

            for (int i = 0; i < blocks.Length; i++)
            {
                string b = blocks[i];
                var hm = Regex.Match(b, @"^  - Id: (\d+)\n    AegisName:\s+(\S+)");
                if (!hm.Success) continue;
                if (b.Contains("hateffect")) continue;
                if (Regex.IsMatch(b, @"sc_start\s+SC_\w+")) continue;
                if (Regex.IsMatch(b, @"(?m)^    (Equip|UnEquip)Script:")) continue;

                string aegis = hm.Groups[2].Value;
                string? cons;
                if (!byName.TryGetValue(aegis, out cons)
                    && !(aegis.StartsWith("C_", StringComparison.OrdinalIgnoreCase)
                         && byName.TryGetValue(aegis.Substring(2), out cons)))
                    continue;

                var lm = Regex.Match(b, @"\n    Locations:\n((?:      \S+: \S+\n)+)");
                if (!lm.Success) continue;
                var slots = Regex.Matches(lm.Groups[1].Value, @"      (\S+): true")
                                 .Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                if (slots.Count == 0 || slots.Any(x => !HatSlots.Contains(x))) continue;

                string? patched = AddHatEffect(b, cons!);
                if (patched == null) continue;      // Script 가 마지막 필드가 아니면 포기

                blocks[i] = patched;
                added++;
                if (names.Count < 15) names.Add(hm.Groups[1].Value + "  " + aegis + " → " + cons);
            }

            if (added == 0) { log.Add("      아이템 hateffect : 추가할 것 없음"); return; }

            log.Add($"      아이템 hateffect {added}건 추가");
            foreach (string n in names) log.Add("        " + n);
            if (added > names.Count) log.Add($"        ... 외 {added - names.Count}개");

            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }
            Save(db, string.Concat(blocks), backup, DbText.Cp949);
            log.Add("      저장: db/re/item_db_equip.yml");
        }

        /// <summary>
        /// Script / UnEquipScript 를 넣는다. 못 넣으면 null.
        ///
        /// rAthena 스키마에서 Script·UnEquipScript 는 맨 뒤 필드다. 그래서 블록
        /// 끝에 붙이면 순서가 맞는다. Script 가 이미 있으면 그 블록이 마지막일
        /// 때만 한 줄을 더한다. 중간에 있으면 끼워 넣을 자리를 확신할 수 없어
        /// 건드리지 않는다.
        /// </summary>
        private static string? AddHatEffect(string block, string cons)
        {
            // 블록 끝 줄바꿈은 그대로 살린다
            int n = 0;
            while (n < block.Length && block[block.Length - 1 - n] == '\n') n++;
            string body = block.Substring(0, block.Length - n);
            string tail = block.Substring(block.Length - n);

            string on = "      hateffect(" + cons + ",true);";
            string off = "    UnEquipScript: |\n      hateffect(" + cons + ",false);";

            const string head = "\n    Script: |\n";
            int at = body.IndexOf(head, StringComparison.Ordinal);
            if (at >= 0)
            {
                // Script 줄 뒤에 또 다른 필드가 오면 마지막이 아니다
                int after = at + head.Length;
                foreach (Match f in Regex.Matches(body, @"(?m)^    (\w+):"))
                    if (f.Index >= after) return null;
                body += "\n" + on;
            }
            else
            {
                body += "\n    Script: |\n" + on;
            }

            return body + "\n" + off + tail;
        }
    }
}
