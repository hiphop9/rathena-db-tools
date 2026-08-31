using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 아이템이 참조하는데 서버에 없는 스킬을 db/re/skill_db.yml 에 만든다.
    ///
    /// equipmentproperties 의 AddDamage_SKID(1, 6609, 10) 처럼 스킬 ID 를 쓰는
    /// 효과는 그 스킬이 skill_db 에 없으면 통째로 버려진다. 카드 하나가
    /// 스킬 데미지 증가만 갖고 있으면 결과적으로 스크립트가 빈 채로 나간다.
    /// 실제로 그렇게 막힌 아이템이 18건 있었다.
    ///
    /// 이름은 지어내지 않는다. 클라이언트 skillinfoz 가 rAthena 와 같은 명명을
    /// 쓴다 (6609 = IG_SHIELD_SLAM). 한글 이름·최대레벨·SP·사거리도 거기 있다.
    ///
    ///   skillid.lub       SKID = { IG_SHIELD_SLAM = 6609, ... }
    ///   skillinfolist.lub SKILL_INFO_LIST = { [SKID.IG_SHIELD_SLAM] = {
    ///                       "IG_SHIELD_SLAM", SkillName = "쉴드 슬램",
    ///                       MaxLv = 5, SpAmount = {...}, AttackRange = {...} } }
    ///
    /// 넣는 것은 Id / Name / Description / MaxLevel / Range / SpCost 다.
    /// rAthena 가 요구하는 필수 항목은 앞의 넷뿐이다 (skill.cpp parseBodyNode).
    ///
    /// 주의: 이건 자료만 채우는 것이다. 스킬의 실제 동작은 src/map 에
    /// 구현돼 있어야 쓸 수 있다. 여기서 만든 항목은 아이템 스크립트의
    /// bonus2 bSkillAtk,"이름",n 이 이름을 찾을 수 있게 해주는 데까지다.
    /// 그래서 아이템 쪽 참조가 있는 스킬만 만든다. 클라이언트에 있는 스킬을
    /// 전부 밀어 넣으면 쓰지도 않을 항목 수백 개가 들어간다.
    /// </summary>
    public static class SkillStage
    {
        private static readonly string[] IdNames = { "skillid.lub", "skillid.lua" };
        private static readonly string[] InfoNames = { "skillinfolist.lub", "skillinfolist.lua" };
        private static readonly string[] PropNames =
            { "equipmentproperties.lub", "equipmentproperties.lua" };

        private const char NL = (char)10;

        private sealed class Info
        {
            public string Name = "";
            public string Korean = "";
            public int MaxLv;
            public List<int> Sp = new List<int>();
            public List<int> Range = new List<int>();
        }

        /// <param name="auto">
        /// 사람이 체크한 게 아니라 툴이 알아서 부른 경우. 채울 게 없으면
        /// 머리글도 찍지 않고 조용히 끝낸다.
        /// </param>
        public static void Run(string rathenaRoot, string container,
                               string skillIdPath, string skillInfoPath, string equipPropPath,
                               bool dryRun, bool backup,
                               List<string> log, List<string> warn, bool auto = false)
        {
            var head = new List<string>
            {
                "╔══════════════════════════════════════════════════╗",
                "║  8단계 — 스킬 보충 (skill_db.yml)                   ║",
                "╚══════════════════════════════════════════════════╝",
            };
            if (auto) head.Add("      아이템이 쓰는 스킬이 서버에 없어서 자동으로 켰습니다.");

            // auto 일 때는 채울 게 있다고 확인된 뒤에 찍는다
            if (!auto) log.AddRange(head);
            var lazyHead = auto ? head : null;
            void Head() { if (lazyHead != null) { log.AddRange(lazyHead); lazyHead = null; } }

            // auto 일 때는 중간 집계도 모아만 둔다. 채울 스킬이 하나도 없으면
            // 한 줄도 안 찍고 끝내야 한다. 예전에는 머리글을 먼저 찍어서
            // "스킬이 서버에 없어서 자동으로 켰습니다 ... 없는 것 0개" 라는
            // 앞뒤가 안 맞는 로그가 나왔다.
            void P(string line) { if (lazyHead != null) lazyHead.Add(line); else log.Add(line); }

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            string target = Path.Combine(dbRe, "skill_db.yml");
            if (!File.Exists(target)) { if (!auto) warn.Add("스킬: skill_db.yml 이 없어 건너뜁니다."); return; }

            string? found;
            byte[]? idData = SourceFile.Read(skillIdPath, container, IdNames, out found);
            if (idData == null)
            {
                if (!auto) warn.Add("스킬: skillid.lub 를 찾지 못했습니다. " + SourceFile.LastError);
                return;
            }
            byte[]? infoData = SourceFile.Read(skillInfoPath, container, InfoNames, out _);
            if (infoData == null)
            {
                if (!auto) warn.Add("스킬: skillinfolist.lub 를 찾지 못했습니다. " + SourceFile.LastError);
                return;
            }
            P($"      {Path.GetFileName(found)} 외 1개");

            // ── SKID : 이름 → ID ──
            var name2id = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(LubText.Read(idData),
                         @"(?m)^\s*(\w+)\s*=\s*(\d+)\s*,?\s*$"))
                name2id[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            P($"      클라이언트 스킬 {name2id.Count:N0}개");

            // ── SKILL_INFO_LIST ──
            string info = LubText.Read(infoData);
            var byId = new Dictionary<int, Info>();
            foreach (Match m in Regex.Matches(info, @"\[SKID\.(\w+)\]\s*=\s*\{"))
            {
                int sid;
                if (!name2id.TryGetValue(m.Groups[1].Value, out sid)) continue;
                int open = info.IndexOf('{', m.Index);
                int close = MatchBrace(info, open);
                if (close < 0) continue;
                string body = info.Substring(open, close - open + 1);

                var it = new Info { Name = m.Groups[1].Value };
                var k = Regex.Match(body, @"SkillName\s*=\s*""([^""]*)""");
                if (k.Success) it.Korean = k.Groups[1].Value.Trim();
                var lv = Regex.Match(body, @"MaxLv\s*=\s*(\d+)");
                if (lv.Success) it.MaxLv = int.Parse(lv.Groups[1].Value);
                it.Sp = Nums(body, "SpAmount");
                it.Range = Nums(body, "AttackRange");
                byId[sid] = it;
            }
            P($"      스킬 정보 {byId.Count:N0}개");

            // ── 서버에 이미 있는 것 ──
            string text = DbText.Read(target).Replace("\r\n", "\n");
            var haveId = new HashSet<int>();
            var haveName = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(text, @"(?m)^  - Id: (\d+)\s*\n    Name: (\S+)"))
            {
                haveId.Add(int.Parse(m.Groups[1].Value));
                haveName.Add(m.Groups[2].Value);
            }

            // ── 아이템이 실제로 쓰는 스킬 ID ──
            //
            // 이 단계는 1·2단계보다 먼저 돈다. 그때는 아직 equipmentproperties
            // 경로가 정해지지 않았을 수 있으니 여기서 직접 찾는다.
            var wanted = new HashSet<int>();
            byte[]? propData = SourceFile.Read(equipPropPath, container, PropNames, out _);
            if (propData != null)
            {
                string ep = LubText.Read(propData);
                foreach (Match m in Regex.Matches(ep,
                             @"(?:AddDamage_SKID|AddMDamage_SKID)\(\s*\d+\s*,\s*(\d+)"))
                    wanted.Add(int.Parse(m.Groups[1].Value));
                foreach (Match m in Regex.Matches(ep,
                             @"(?:EnableSkill|AddSkillDelay|SubSkillDelay|GetSkillLevel)\(\s*(\d+)"))
                    wanted.Add(int.Parse(m.Groups[1].Value));
            }
            else
            {
                if (!auto) warn.Add("스킬: equipmentproperties 가 없어 어떤 스킬이 필요한지 알 수 없습니다.");
                return;
            }


            var add = new SortedDictionary<int, Info>();
            int noInfo = 0;
            foreach (int sid in wanted)
            {
                if (haveId.Contains(sid)) continue;
                Info? it;
                if (!byId.TryGetValue(sid, out it) || it.Name.Length == 0 || it.MaxLv <= 0)
                {
                    noInfo++;
                    continue;
                }
                // 이름이 이미 다른 ID 로 들어가 있으면 건드리지 않는다.
                if (haveName.Contains(it.Name))
                {
                    warn.Add($"스킬 {sid} {it.Name}: 같은 이름이 다른 ID 로 이미 있어 건너뜁니다.");
                    continue;
                }
                add[sid] = it;
            }

            P($"      아이템이 참조하는 스킬 {wanted.Count:N0}개 중 " +
              $"서버에 없는 것 {add.Count + noInfo}개");
            if (noInfo > 0) P($"      그 중 클라이언트에도 정보가 없어 못 만든 것 {noInfo}개");
            if (add.Count == 0)
            {
                if (!auto) log.Add("      추가할 스킬 없음.");
                return;
            }
            Head();

            var sb = new StringBuilder();
            foreach (var kv in add)
            {
                Info it = kv.Value;
                sb.Append("  - Id: ").Append(kv.Key).Append(NL);
                sb.Append("    Name: ").Append(it.Name).Append(NL);
                // Description 은 40바이트 제한이다. CP949 한글은 두 바이트다.
                sb.Append("    Description: ")
                  .Append(YamlBlockDb.Scalar(Clip(it.Korean.Length > 0 ? it.Korean : it.Name, 39)))
                  .Append(NL);
                sb.Append("    MaxLevel: ").Append(Math.Min(it.MaxLv, 10)).Append(NL);
                if (it.Range.Count > 0 && it.Range[0] > 0)
                    sb.Append("    Range: ").Append(it.Range[0]).Append(NL);
                if (it.Sp.Count > 0 && it.Sp.Exists(x => x > 0))
                {
                    sb.Append("    Requires:").Append(NL);
                    sb.Append("      SpCost:").Append(NL);
                    for (int i = 0; i < it.Sp.Count && i < it.MaxLv; i++)
                    {
                        sb.Append("        - Level: ").Append(i + 1).Append(NL);
                        sb.Append("          Amount: ").Append(it.Sp[i]).Append(NL);
                    }
                }
                log.Add($"        + {kv.Key,-6} {it.Name,-30} {it.Korean}");
            }

            log.Add($"      추가 {add.Count}개");
            log.Add("      (자료만 넣습니다. 스킬의 실제 동작은 src/map 구현이 있어야 합니다)");
            if (dryRun) { log.Add("      (미리보기 - 저장 안 함)"); return; }

            if (backup)
            {
                string bak = target + ".bak";
                for (int i = 1; File.Exists(bak); i++) bak = target + ".bak" + i;
                File.Copy(target, bak);
            }
            if (!text.EndsWith("\n")) text += "\n";
            DbText.Write(target, text + sb.ToString());
            log.Add("      저장: skill_db.yml");
        }

        /// <summary>CP949 기준 바이트 수로 자른다.</summary>
        private static string Clip(string s, int maxBytes)
        {
            var enc = LuaItemInfo.Cp949;
            if (enc.GetByteCount(s) <= maxBytes) return s;
            while (s.Length > 0 && enc.GetByteCount(s) > maxBytes) s = s.Substring(0, s.Length - 1);
            return s;
        }

        private static List<int> Nums(string body, string key)
        {
            var outp = new List<int>();
            var m = Regex.Match(body, key + @"\s*=\s*\{([^{}]*)\}");
            if (!m.Success) return outp;
            foreach (Match n in Regex.Matches(m.Groups[1].Value, @"-?\d+"))
                outp.Add(int.Parse(n.Value));
            return outp;
        }

        private static int MatchBrace(string s, int open)
        {
            int d = 0;
            for (int i = open; i < s.Length; i++)
            {
                if (s[i] == '{') d++;
                else if (s[i] == '}') { d--; if (d == 0) return i; }
            }
            return -1;
        }
    }
}
