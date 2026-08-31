using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;
using GRF.FileFormats.LubFormat;

namespace ItemDbGenerator
{
    /// <summary>
    /// 4단계 — DB 한글화.
    ///
    ///   item_db_equip/etc/usable.yml  Name:        ← itemInfo    identifiedDisplayName
    ///   mob_db.yml                    Name:        ← navi_mob_krpri.lub
    ///   skill_db.yml                  Description: ← skilldescript.lub
    ///
    /// 몹은 navi_mob 의 두 번째 숫자가 몹 ID 가 아니라 내비게이션 레코드 번호다.
    /// (포링은 몹 1002 인데 레코드는 10190) 그래서 AegisName 으로만 매칭한다.
    ///
    /// 값 교체는 해당 줄만 갈아끼우고 나머지 바이트는 그대로 둔다.
    /// 원래 값이 한글이 아니었으면 바로 위에 주석으로 남긴다 (mob_db 의 기존 관습).
    /// </summary>
    public static class KoreanStage
    {
        private static readonly string[] MobNames =
            { "navi_mob_krpri.lub", "navi_mob_krpri.lua", "navi_mob_true.lub", "navi_mob.lub" };
        private static readonly string[] SkillNames =
            { "skilldescript.lub", "skilldescript.lua" };

        /// <summary>
        /// 구형 이름표. itemInfo 에 없는 옛 아이템의 한글 이름이 여기 남아 있다.
        /// 형식은 "번호#이름#" 한 줄에 하나, CP949 다.
        /// </summary>
        private static readonly string[] OldNameTables =
            { "idnum2itemdisplaynametable.txt", "num2itemdisplaynametable.txt" };

        private static readonly Regex ReColor = new Regex(@"\^[0-9a-fA-F]{6}");
        private static readonly Regex ReHangul = new Regex(@"[가-힣]");
        private const string STR = "\"((?:[^\"\\\\]|\\\\.)*)\"";
        private const char NL = (char)10;

        private static Encoding Cp949 => Encoding.GetEncoding(949);

        // ─────────────────────────────────────────────────────────────

        public static void Run(string rathenaRoot, string luaPath, string clientSource,
                               string mobFile, string skillFile,
                               bool doItem, bool doMob, bool doSkill,
                               bool keepOriginal, bool dryRun, bool backup,
                               List<string> log, List<string> warn)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  4단계 — DB 한글화                                 ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe))
            {
                warn.Add("한글화: db/re 를 찾지 못해 건너뜁니다.");
                return;
            }

            if (doItem) ItemNames(dbRe, luaPath, clientSource, keepOriginal, dryRun, backup, log, warn);

            if (doMob) MobNames_(dbRe, mobFile, clientSource, keepOriginal, dryRun, backup, log, warn);
            if (doSkill) SkillNames_(dbRe, skillFile, clientSource, keepOriginal, dryRun, backup, log, warn);
        }

        // ───────────────────────── 아이템 ─────────────────────────

        private static void ItemNames(string dbRe, string luaPath, string container, bool keepOriginal,
                                      bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            if (!File.Exists(luaPath))
            {
                warn.Add("한글화: itemInfo 가 없어 아이템 이름은 건너뜁니다.");
                return;
            }

            Dictionary<int, LuaItem> items;
            try { items = LuaItemInfo.Parse(luaPath); }
            catch (Exception ex) { warn.Add("한글화: itemInfo 파싱 실패 - " + ex.Message); return; }

            var byId = new Dictionary<string, string>();
            foreach (var kv in items)
            {
                string n = Clean(kv.Value.DisplayName);
                if (n.Length > 0) byId[kv.Key.ToString()] = n;
            }
            log.Add($"      itemInfo 이름 {byId.Count:N0}건");
            OldNames(byId, container, log);

            foreach (string f in new[] { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" })
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) { warn.Add("한글화: 없는 파일 " + f); continue; }
                Patch(p, "Id", "Name", byId, keepOriginal, dryRun, backup, log, warn);
            }
        }

        /// <summary>
        /// itemInfo 가 못 채운 자리를 구형 이름표로 메운다.
        ///
        /// kRO 는 itemInfo_true.lub 에서 옛 아이템을 상당수 빼 버렸다. 그래서
        /// 서버에는 있는데 itemInfo 에는 없는 아이템이 7천 개가 넘는다. 그 대부분은
        /// 한글 이름 자체가 어디에도 없지만, data/idnum2itemdisplaynametable.txt 와
        /// num2itemdisplaynametable.txt 에는 아직 남아 있는 것이 있다.
        /// 실측으로 33개가 이 경로로만 한글이 된다 (2361 파란 아오자이, 5292 용의
        /// 해골, 5762 두네이르 투구 …).
        ///
        /// itemInfo 를 덮어쓰지는 않는다. itemInfo 가 최신이고, 구형 표는 옛 이름이
        /// 남아 있을 수 있어서다. 빈 자리만 채운다.
        /// </summary>
        private static void OldNames(Dictionary<string, string> byId, string container, List<string> log)
        {
            int add = 0;
            foreach (string table in OldNameTables)
            {
                string? found;
                byte[]? data = SourceFile.Read("", container, new[] { table }, out found);
                if (data == null) continue;

                foreach (string line in Cp949.GetString(data).Split(NL))
                {
                    // 번호#이름#   — 주석은 //
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("//")) continue;
                    int h = t.IndexOf('#');
                    if (h <= 0) continue;

                    string idPart = t.Substring(0, h);
                    if (!int.TryParse(idPart, out int _)) continue;

                    int h2 = t.IndexOf('#', h + 1);
                    string nm = h2 > h ? t.Substring(h + 1, h2 - h - 1) : t.Substring(h + 1);

                    // 구형 표는 띄어쓰기를 밑줄로 적는다. 클라이언트가 화면에
                    // 뿌릴 때 공백으로 바꿔 보여주므로 여기서도 되돌린다.
                    nm = Clean(nm).Replace('_', ' ').Trim();
                    if (nm.Length == 0 || !ReHangul.IsMatch(nm)) continue;
                    if (byId.ContainsKey(idPart)) continue;

                    byId[idPart] = nm;
                    add++;
                }
            }
            if (add > 0) log.Add($"      구형 이름표에서 보충 {add:N0}건");
        }

        // ────────────────────────── 몹 ──────────────────────────

        private static void MobNames_(string dbRe, string mobFile, string container, bool keepOriginal,
                                      bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string? found;
            byte[]? data = SourceFile.Read(mobFile, container, MobNames, out found);
            if (data == null)
            {
                warn.Add("한글화: navi_mob_krpri.lub 를 찾지 못했습니다. " +
                         "②에서 파일을 직접 지정하거나 GRF 를 고르세요. " + SourceFile.LastError);
                return;
            }
            log.Add($"      {Path.GetFileName(found)}  ({data.Length:N0} bytes)");

            string lua = Decompile(data);
            var byAegis = new Dictionary<string, string>(StringComparer.Ordinal);
            var conflict = new HashSet<string>(StringComparer.Ordinal);

            // { "맵", 레코드번호, ?, ?, "한글이름", "AEGIS_NAME", ?, ? }
            var rx = new Regex(@"\{\s*""[^""]*""\s*,\s*\d+\s*,[^,]*,[^,]*,\s*" + STR + @"\s*,\s*" + STR);
            foreach (Match m in rx.Matches(lua))
            {
                string name = Clean(m.Groups[1].Value);
                string aegis = m.Groups[2].Value.Trim();
                if (name.Length == 0 || aegis.Length == 0) continue;

                string prev;
                if (byAegis.TryGetValue(aegis, out prev))
                {
                    if (prev != name) conflict.Add(aegis);   // 이름이 갈리면 안 건드린다
                }
                else byAegis[aegis] = name;
            }
            foreach (string a in conflict) byAegis.Remove(a);

            log.Add($"      몹 이름 {byAegis.Count:N0}건" +
                    (conflict.Count > 0 ? $" (이름충돌 {conflict.Count}건 제외)" : ""));

            string p = Path.Combine(dbRe, "mob_db.yml");
            if (!File.Exists(p)) { warn.Add("한글화: mob_db.yml 이 없습니다."); return; }
            Patch(p, "AegisName", "Name", byAegis, keepOriginal, dryRun, backup, log, warn);
        }

        // ───────────────────────── 스킬 ─────────────────────────

        private static void SkillNames_(string dbRe, string skillFile, string container, bool keepOriginal,
                                        bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string? found;
            byte[]? data = SourceFile.Read(skillFile, container, SkillNames, out found);
            if (data == null)
            {
                warn.Add("한글화: skilldescript.lub 를 찾지 못했습니다. " +
                         "②에서 파일을 직접 지정하거나 GRF 를 고르세요. " + SourceFile.LastError);
                return;
            }
            log.Add($"      {Path.GetFileName(found)}  ({data.Length:N0} bytes)");

            string lua = Decompile(data);
            var byName = new Dictionary<string, string>(StringComparer.Ordinal);

            // [SKID.NV_BASIC] = { "기본기능(Basic Skill)", ... }
            var rx = new Regex(@"\[SKID\.(\w+)\]\s*=\s*\{\s*\n\s*" + STR);
            foreach (Match m in rx.Matches(lua))
            {
                // 첫 줄이 "한글명(English Name)" — 괄호 앞까지가 스킬 이름
                string n = Clean(m.Groups[2].Value);
                int par = n.IndexOf('(');
                if (par > 0) n = n.Substring(0, par).Trim();
                if (n.Length > 0) byName[m.Groups[1].Value] = n;
            }
            log.Add($"      스킬 이름 {byName.Count:N0}건");

            string p = Path.Combine(dbRe, "skill_db.yml");
            if (!File.Exists(p)) { warn.Add("한글화: skill_db.yml 이 없습니다."); return; }
            Patch(p, "Name", "Description", byName, keepOriginal, dryRun, backup, log, warn);
        }

        // ────────────────────── 공통 줄 교체기 ──────────────────────

        /// <summary>
        /// 엔트리(`  - Id:` 로 시작) 안에서 keyField 값으로 사전을 찾아
        /// valueField 줄만 교체한다. 나머지 줄은 손대지 않는다.
        /// </summary>
        private static void Patch(string path, string keyField, string valueField,
                                  Dictionary<string, string> map, bool keepOriginal,
                                  bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string text = DbText.Read(path);
            string[] lines = text.Split(NL);

            var keyRx = new Regex(@"^(\s+)" + keyField + @":\s*(.+?)\s*$");
            var valRx = new Regex(@"^(\s+)" + valueField + @":\s*(.*?)\s*$");
            var idRx = new Regex(@"^  - Id:\s*(\d+)\s*$");

            var outp = new List<string>(lines.Length + 64);
            int changed = 0, added = 0, matched = 0;
            string? key = null;
            int valueIdx = -1;                 // 이번 엔트리에서 valueField 를 이미 봤나
            var samples = new List<string>();

            Action flushEntry = () => { key = null; valueIdx = -1; };

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                string line = raw.TrimEnd((char)13);

                if (idRx.IsMatch(line))
                {
                    flushEntry();
                    if (keyField == "Id")
                    {
                        key = idRx.Match(line).Groups[1].Value;
                        if (map.ContainsKey(key)) matched++;
                    }
                    outp.Add(raw);
                    continue;
                }

                // 키 필드 (주석 아닌 것만)
                if (key == null && !line.TrimStart().StartsWith("#"))
                {
                    Match km = keyRx.Match(line);
                    if (km.Success && km.Groups[1].Value.Length >= 4)
                    {
                        key = Unquote(km.Groups[2].Value);
                        if (map.ContainsKey(key)) matched++;
                    }
                }

                // 값 필드
                if (key != null && valueIdx < 0 && !line.TrimStart().StartsWith("#"))
                {
                    Match vm = valRx.Match(line);
                    if (vm.Success && vm.Groups[1].Value.Length >= 4)
                    {
                        valueIdx = i;
                        string want;
                        if (map.TryGetValue(key, out want) && want.Length > 0)
                        {
                            string cur = Unquote(vm.Groups[2].Value);
                            if (cur != want)
                            {
                                if (keepOriginal && cur.Length > 0 && !ReHangul.IsMatch(cur) &&
                                    !PrevIsComment(outp, valueField))
                                {
                                    outp.Add(vm.Groups[1].Value + "# " + valueField + ": " + cur);
                                    added++;
                                }
                                outp.Add(vm.Groups[1].Value + valueField + ": " + Quote(want));
                                changed++;
                                if (samples.Count < 6)
                                    samples.Add($"{key}: {Trunc(cur)} → {Trunc(want)}");
                                continue;
                            }
                        }
                    }
                }

                outp.Add(raw);
            }

            string name = Path.GetFileName(path);
            log.Add($"      {name,-22} 매칭 {matched,6:N0} / 교체 {changed,5:N0}" +
                    (added > 0 ? $" / 원본주석 {added:N0}" : "") +
                    $"  [읽기 {DbText.NameOf(path)} → 쓰기 CP949]");
            foreach (string s in samples) log.Add("          " + s);

            if (changed == 0) return;

            if (dryRun) { log.Add($"          (미리보기 - 저장 안 함)"); return; }

            if (backup)
            {
                string bak = path + ".bak";
                if (!File.Exists(bak)) File.Copy(path, bak);
            }
            DbText.Write(path, string.Join(NL.ToString(), outp));
            log.Add($"          저장 완료");
        }

        /// <summary>직전 줄이 이미 같은 필드의 원본 주석이면 두 번 달지 않는다.</summary>
        private static bool PrevIsComment(List<string> outp, string field)
        {
            for (int i = outp.Count - 1; i >= 0 && i >= outp.Count - 2; i--)
            {
                string s = outp[i].Trim();
                if (s.StartsWith("#") && s.Contains(field + ":")) return true;
            }
            return false;
        }

        // ───────────────────────── 도우미 ─────────────────────────

        private static string Decompile(byte[] data)
        {
            if (data.Length > 4 && data[0] == 0x1B && data[1] == (byte)'L' &&
                data[2] == (byte)'u' && data[3] == (byte)'a')
                return new Lub(data).Decompile();
            return Cp949.GetString(data);
        }

        /// <summary>색상코드 제거 + lua 이스케이프 해제.</summary>
        private static string Clean(string s)
        {
            s = ReColor.Replace(s, "");
            s = s.Replace("\\\"", "\"").Replace("\\'", "'").Replace("\\\\", "\\");
            s = s.Replace("\\n", " ").Replace("\\t", " ");
            return s.Trim();
        }

        private static string Unquote(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                s = s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return s.Trim();
        }

        /// <summary>YAML 이 값으로 오해할 수 있는 문자가 있으면 따옴표로 감싼다.</summary>
        private static string Quote(string s)
        {
            // 첫 글자가 YAML 지시자면 무조건 감싼다. 예전에 '?' 가 빠져 있어서
            //   Name: ? 상자
            // 가 그대로 나갔고, YAML 이 '?' 를 복합 키 표시로 읽어
            // item_db_usable.yml 이 통째로 로딩에 실패했다. 아이템 6천 개가
            // 한꺼번에 사라져서 서버 로그에 에러가 2만 5천 줄 찍혔다.
            // 목록은 YamlBlockDb.Scalar 와 같게 맞춘다.
            bool need = s.Length == 0 ||
                        s != s.Trim() ||
                        s.Contains(": ") || s.EndsWith(":") || s.Contains(" #") ||
                        s.Contains("\"") || s.Contains("'") || s.Contains("\\") ||
                        "-?:,[]{}#&*!|>'\"%@`~".IndexOf(s[0]) >= 0;
            if (!need) return s;
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static string Trunc(string s)
        {
            if (s.Length == 0) return "(빈값)";
            return s.Length <= 24 ? s : s.Substring(0, 24) + "…";
        }
    }
}
