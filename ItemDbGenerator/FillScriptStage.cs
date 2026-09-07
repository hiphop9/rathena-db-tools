using System.Text;
using CostumeDbGenerator;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>
    /// 이미 서버에 있는데 Script 칸이 비어 있는 장비를 채운다.
    ///
    /// 툴이 Script 를 만드는 곳은 두 군데뿐이었다.
    ///   2단계 — 서버에 <b>없는</b> 아이템을 새로 만들 때
    ///   1단계 — 의상 스톤 / 인챈트 카드
    /// 그래서 예전부터 서버에 있었지만 Script 가 빈 일반 장비는 아무도 안
    /// 건드렸다. 401176 진노의 관(알리테아), 620064 슬래쉬 춉춉 부스터 액스
    /// 같은 것들이다. 클라이언트에는 효과가 다 적혀 있는데 서버는 빈 채였다.
    ///
    /// 기존 항목을 건드리는 일이라 조건을 좁게 잡는다.
    ///   - Script 칸이 <b>아예 없는</b> 것만 채운다. 이미 있으면 손대지 않는다.
    ///     (기존 Script 를 클라이언트와 맞추는 건 --fix-scripts 가 따로 한다)
    ///   - equipmentproperties 변환이 <b>완전히</b> 된 것만 넣는다.
    ///     반쪽만 옮기면 조건이 떨어져 나가서 아예 없느니만 못하다.
    ///     못 옮긴 게 있으면 넣지 않고 왜 안 됐는지만 남긴다.
    /// </summary>
    public static class FillScriptStage
    {
        private static Encoding Cp949 => Encoding.GetEncoding(949);

        private static readonly string[] Files =
            { "item_db_equip.yml", "item_db_etc.yml", "item_db_usable.yml" };

        public static void Run(string rathenaRoot, string equipPropPath,
                               bool dryRun, bool backup, List<string> log, List<string> warn)
        {
            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe) || !File.Exists(equipPropPath)) return;

            var skills = EquipProperties.LoadSkillNames(Path.Combine(dbRe, "skill_db.yml"));
            var prop = EquipProperties.Parse(equipPropPath, skills);
            prop.LoadJobNames(rathenaRoot);
            if (prop.Count == 0) return;

            var head = new List<string>
            {
                "╔══════════════════════════════════════════════════╗",
                "║  마무리 — 비어 있는 Script 채우기                   ║",
                "╚══════════════════════════════════════════════════╝",
            };
            bool printed = false;
            void Head() { if (!printed) { log.AddRange(head); printed = true; } }

            int filled = 0, skipped = 0, noEntry = 0, empty = 0, pet = 0;
            var shown = new List<string>();

            foreach (string f in Files)
            {
                string p = Path.Combine(dbRe, f);
                if (!File.Exists(p)) continue;

                string text = DbText.Read(p);
                string eol = text.Contains("\r\n") ? "\r\n" : "\n";

                // 뒤에서부터 넣어야 앞 블록의 위치가 안 밀린다
                var blocks = Regex.Matches(text, @"(?m)^  - Id: (\d+)\r?\n(?:(?!^  - Id: ).)*",
                                           RegexOptions.Singleline)
                                  .Cast<Match>().Reverse().ToList();
                var sb = new StringBuilder(text);
                int hit = 0;

                foreach (Match m in blocks)
                {
                    string body = m.Value;
                    if (body.Contains("    Script:") || body.Contains("    EquipScript:")) continue;

                    int id = int.Parse(m.Groups[1].Value);
                    var conv = prop.Convert(id);
                    // 효과표에 항목이 없거나, 있어도 OnStartEquip 이 없으면 만들 게 없다.
                    // (Type·Stat 만 있는 항목이 2,618개다. 이건 정상이다)
                    if (conv == null) { noEntry++; continue; }
                    if (!conv.Any) { empty++; continue; }

                    if (!conv.Complete)
                    {
                        // 펫 알은 친밀도(GetPetRelationship)로 갈리는데, 그건 아이템
                        // 스크립트가 아니라 pet_db.yml 이 다루는 영역이다. 126개나
                        // 되므로 경고로 쏟아내지 않고 숫자만 센다.
                        if (conv.Reason().Contains("GetPetRelationship")) { pet++; continue; }
                        skipped++;
                        if (skipped <= 20)
                            warn.Add($"Script 미생성 {id} \"{NameOf(body)}\" — {conv.Reason()}");
                        continue;
                    }

                    // 블록 끝에 붙이되, 뒤따르는 빈 줄·주석은 건너뛰고
                    // 실제 내용이 있는 마지막 줄 뒤로 간다.
                    //
                    // 위 정규식은 "다음 '  - Id:' 전까지" 를 한 블록으로 잡는다.
                    // 그래서 파일 끝에 붙는 "주석 처리한 아이템" 안내까지 딸려들어온다.
                    // 그 뒤에 Script 를 넣으면 1270245 의 Script 가 108048 주석
                    // 바깥으로 밀린다. 지금은 YAML 이 주석을 무시해 돌아가지만,
                    // 나중에 그 '#' 를 떼면 Script 가 엉뚝한 아이템에 붙어버린다.
                    int end = m.Index + m.Length;
                    while (end > m.Index)
                    {
                        while (end > m.Index && (sb[end - 1] == '\n' || sb[end - 1] == '\r')) end--;
                        int ls = end;
                        while (ls > m.Index && sb[ls - 1] != '\n') ls--;
                        string tail = sb.ToString(ls, end - ls);
                        if (tail.Trim().Length == 0 || tail.TrimStart().StartsWith("#")) { end = ls; continue; }
                        break;
                    }

                    var add = new StringBuilder();
                    add.Append(eol).Append("    Script: |");
                    foreach (string line in conv.Lines) add.Append(eol).Append("      ").Append(line);
                    sb.Insert(end, add.ToString());

                    hit++; filled++;
                    if (shown.Count < 20) shown.Add($"{id}  {NameOf(body)}");
                }

                if (hit == 0) continue;
                Head();
                log.Add($"      {f}: {hit}건");
                if (dryRun) continue;
                if (backup && !File.Exists(p + ".bak")) File.Copy(p, p + ".bak");
                DbText.Write(p, sb.ToString());
            }

            if (filled == 0 && skipped == 0 && pet == 0) return;
            Head();
            foreach (string s in shown) log.Add("        " + s);
            if (filled > shown.Count) log.Add($"        ... 외 {filled - shown.Count}개");
            if (noEntry + empty > 0)
                log.Add($"      만들 효과가 없는 아이템 {noEntry + empty:N0}개는 건너뜀");
            if (pet > 0) log.Add($"      펫 알 {pet}개는 pet_db.yml 소관이라 건너뜀");
            if (skipped > 0)
                log.Add($"      변환이 덜 돼 건너뛴 것 {skipped}개 (경고 목록 확인)");
            if (dryRun) log.Add("      (미리보기 - 저장 안 함)");
        }

        private static string NameOf(string block)
        {
            var m = Regex.Match(block, @"(?m)^    Name: (.*)$");
            return m.Success ? m.Groups[1].Value.Trim().Trim('"') : "";
        }
    }
}
