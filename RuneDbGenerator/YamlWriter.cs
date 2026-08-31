using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RuneDbGenerator
{
    public static class YamlWriter
    {
        // ── 기존 rune_db.yml 에서 Scripts 블록 추출 ─────────────────────
        public static Dictionary<int, string> ExtractScripts(string runeDbPath)
        {
            var scripts = new Dictionary<int, string>();
            if (!File.Exists(runeDbPath)) return scripts;

            var content = File.ReadAllText(runeDbPath, Encoding.UTF8).Replace("\r\n", "\n");

            // 세트 시작 위치 (6칸 들여쓰기)
            var setStarts = Regex.Matches(content, @"^      - Id: (\d+)", RegexOptions.Multiline);

            for (int idx = 0; idx < setStarts.Count; idx++)
            {
                int setId = int.Parse(setStarts[idx].Groups[1].Value);
                int start = setStarts[idx].Index;
                int end   = idx + 1 < setStarts.Count ? setStarts[idx + 1].Index : content.Length;
                string block = content.Substring(start, end - start);

                // Scripts 섹션 추출
                var sm = Regex.Match(block,
                    @"(^        Scripts:\n(?:(?!^        \S)[\s\S])*)",
                    RegexOptions.Multiline);
                if (sm.Success)
                    scripts[setId] = sm.Groups[1].Value;
            }
            return scripts;
        }

        // ── rune_db.yml 생성 ─────────────────────────────────────────────
        public static void WriteRuneDb(
            string outputPath,
            LuaParser p,
            Dictionary<int, string> existingScripts)
        {
            var sb = new StringBuilder();
            sb.AppendLine(RuneDbHeader);
            sb.AppendLine("Body:");

            foreach (int tagId in p.TagTable.Values.OrderBy(x => x))
            {
                if (!p.SetInfo.TryGetValue(tagId, out var sets) || sets.Count == 0) continue;
                string tagName = p.RTag.GetValueOrDefault(tagId, $"TAG{tagId}");
                sb.AppendLine($"  - Id: {tagId}");
                sb.AppendLine($"    Name: {tagName}");
                sb.AppendLine($"    Set:");

                foreach (int setId in sets.Keys.OrderBy(x => x))
                {
                    var s = sets[setId];
                    string name = !string.IsNullOrEmpty(s.Res) ? s.Res
                                  : p.RSetId.GetValueOrDefault(setId, $"Set{setId}");
                    sb.AppendLine($"      - Id: {setId}");
                    sb.AppendLine($"        Name: {name}");

                    // Books
                    var books = s.SlotList
                        .Select((v, i) => (slot: i, id: v))
                        .Where(x => x.id != 0).ToList();
                    if (books.Count > 0)
                    {
                        sb.AppendLine($"        Books:");
                        foreach (var b in books)
                        {
                            string rname = p.RRuneId.GetValueOrDefault(b.id, $"Rune{b.id}");
                            sb.AppendLine($"          - Slot: {b.slot}");
                            sb.AppendLine($"            Name: {rname}");
                        }
                    }

                    // Activation
                    if (s.Active.HasValue && p.ItemList.TryGetValue(s.Active.Value, out var actItems))
                    {
                        sb.AppendLine($"        Activation:");
                        foreach (var e in actItems)
                        {
                            string n = p.IName(e.ItemId);
                            if (!string.IsNullOrEmpty(n))
                            {
                                sb.AppendLine($"          - Material: {n}");
                                sb.AppendLine($"            Amount: {e.Amount}");
                            }
                        }
                    }

                    // Reward
                    if (p.Rewards.TryGetValue(tagId, out var tagRew) &&
                        tagRew.TryGetValue(setId, out var setRew))
                    {
                        var rewEntries = setRew
                            .Select((id, i) => (slot: i + 1, id))
                            .Where(x => x.id != 0).ToList();
                        if (rewEntries.Count > 0)
                        {
                            sb.AppendLine($"        Reward:");
                            foreach (var r in rewEntries)
                            {
                                string n = p.IName(r.id);
                                if (!string.IsNullOrEmpty(n))
                                {
                                    sb.AppendLine($"          - Slot: {r.slot}");
                                    sb.AppendLine($"            Name: {n}");
                                }
                            }
                        }
                    }

                    // Scripts — 기존 파일 우선, 없으면 내장 데이터 사용
                    string? scriptBlock = null;
                    if (!existingScripts.TryGetValue(setId, out scriptBlock))
                        ScriptData.BuiltinScripts.TryGetValue(setId, out scriptBlock);
                    if (scriptBlock != null)
                        sb.Append(scriptBlock.TrimEnd() + "\n");

                    // Upgrades
                    if (s.UpgradeList.Count > 0)
                    {
                        int pct  = s.Pct ?? 1;
                        int pfail = s.PctFail ?? 1;
                        p.GradeTable.TryGetValue(pct,   out var chances);
                        p.GradeTableFail.TryGetValue(pfail, out var failChances);

                        sb.AppendLine($"        Upgrades:");
                        for (int grade = 0; grade < s.UpgradeList.Count; grade++)
                        {
                            int matIdx = s.UpgradeList[grade];
                            int chance  = (chances     != null && grade < chances.Count)     ? chances[grade]     : 0;
                            int fchance = (failChances != null && grade < failChances.Count) ? failChances[grade] : 0;
                            sb.AppendLine($"          - Grade: {grade}");
                            sb.AppendLine($"            Chance: {chance}");
                            sb.AppendLine($"            ChancePerFail: {fchance}");
                            if (p.ItemList.TryGetValue(matIdx, out var mats))
                            {
                                sb.AppendLine($"            Materials:");
                                foreach (var e in mats)
                                {
                                    string n = p.IName(e.ItemId);
                                    if (!string.IsNullOrEmpty(n))
                                    {
                                        sb.AppendLine($"              - Material: {n}");
                                        sb.AppendLine($"                Amount: {e.Amount}");
                                    }
                                }
                            }
                        }
                    }
                }
            }

            File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
        }

        // ── runebook_db.yml 생성 ─────────────────────────────────────────
        public static void WriteRunebookDb(string outputPath, LuaParser p)
        {
            var sb = new StringBuilder();
            sb.AppendLine(RunebookDbHeader);
            sb.AppendLine("Body:");

            // 모든 룬을 ID 순으로
            var allRunes = p.RuneInfo.Values
                .SelectMany(d => d)
                .OrderBy(kv => kv.Key)
                .ToList();

            foreach (var kv in allRunes)
            {
                int runeId = kv.Key;
                var info   = kv.Value;
                string name = !string.IsNullOrEmpty(info.Res) ? info.Res
                              : p.RRuneId.GetValueOrDefault(runeId, $"Rune{runeId}");
                sb.AppendLine($"  - Id: {runeId}");
                sb.AppendLine($"    Name: {name}");
                if (info.Active.HasValue && p.ItemList.TryGetValue(info.Active.Value, out var mats))
                {
                    sb.AppendLine($"    Materials:");
                    foreach (var e in mats)
                    {
                        string n = p.IName(e.ItemId);
                        if (!string.IsNullOrEmpty(n))
                        {
                            sb.AppendLine($"      - Material: {n}");
                            sb.AppendLine($"        Amount: {e.Amount}");
                        }
                    }
                }
            }

            File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
        }

        // ── runedecomposition_db.yml (파일 없을 때만 생성) ───────────────
        public static void WriteDecompositionDb(string outputPath)
        {
            if (File.Exists(outputPath)) return;
            File.WriteAllText(outputPath, DecompositionDbContent, new UTF8Encoding(false));
        }

        // ── YAML 헤더 상수 ───────────────────────────────────────────────
        private const string RuneDbHeader = @"# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Database
###########################################################################
# - Id                         Client side LUB index. (RUNETAGIDTBL in runesystemid.lub)
#   Name:                      Name of rune tag.
#   Set:                       Liste of set per tag
#     - Id                     Id of set (RUNESETIDTBL in runesystemid.lub)
#       Name                   Name of set on client side
#       Books                  Liste of book related to this set for the effect
#          - Slot              Slot number of the book on client side
#            Name              Name of the book declared in runebook_db
#       Activation             Activation materials to activate the set
#          - Material          Materials name
#            Amount            Amount
#       Reward                 Feward from  runeset_reward.lub
#          - Slot              Slot number of the reward on client side
#            Name              Name of item as reward
#       Scripts                Script effect when a number of book is activated
#          - Amount            Amount of book activted needed to have following effect script
#            Script            Script effect
#       Upgrades               Upgrades infos to upgrade a set
#          - Grade             Upgrade number to reach
#            Chance            Chance to upgrade
#            ChancePerFail     Up the fail chance to upgrade per fail
#              - Material      Materials name
#                Amount        Amount
###########################################################################

Header:
  Type: RUNE_DB
  Version: 1
";

        private const string RunebookDbHeader = @"# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Book Database
###########################################################################
# - Id                         Client side LUB index. (RUNEIDTBL in runesystemid.lub)
#   Name:                      Name of rune book.
#   Materials:                 Materials needed to activate a rune book
#     - Material               Name of the item
#       Amount                 Quantity
###########################################################################

Header:
  Type: RUNEBOOK_DB
  Version: 1
";

        private const string DecompositionDbContent = @"# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Decomposition Database
###########################################################################
# - Id                         Client side LUB index. (itemDecomType_tbl in itemDecom.lub)
#   Materials:                 Rune provided when an item is decomposed
#     - Material               Name of the item
#       Amountmin              Min amount provided
#       Amountmax              Max amount provided
#       Chance                 Chance of having the item
###########################################################################

Header:
  Type: RUNE_DECOMPO_DB
  Version: 1

Body:
  - Id: 1
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 1
        Amountmax: 3
        Chance: 100000
  - Id: 2
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 33
        Amountmax: 99
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 25000
  - Id: 3
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 8
        Amountmax: 12
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 1000
  - Id: 4
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 250
        Amountmax: 375
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 3
        Amountmax: 5
        Chance: 100000
  - Id: 5
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 1
        Amountmax: 2
  - Id: 6
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 33
        Amountmax: 66
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 5000
  - Id: 11
    Materials:
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 100000
  - Id: 12
    Materials:
      - Material: Perfect_Rune
        Amountmin: 30
        Amountmax: 30
        Chance: 100000
  - Id: 13
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 6
        Amountmax: 10
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 25000
  - Id: 14
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 200
        Amountmax: 330
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 7
        Amountmax: 30
        Chance: 100000
";
    }
}
