using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LaphineDbGenerator
{
    /// <summary>기존 yml 의 Body 항목 한 개 (원문 보존용)</summary>
    public sealed class ExistingEntry
    {
        public string ItemName { get; set; } = "";
        public string Raw      { get; set; } = "";
        public Dictionary<string, string> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>기존 yml 을 헤더 + 항목들로 분해한다.</summary>
    public sealed class ExistingYaml
    {
        public string Header { get; private set; } = "";
        public Dictionary<string, ExistingEntry> ByItem { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<ExistingEntry> Order { get; } = new();
        public bool Loaded { get; private set; }

        public static ExistingYaml Load(string path)
        {
            var result = new ExistingYaml();
            if (!File.Exists(path)) return result;

            string text = ReadAnyEncoding(path).Replace("\r\n", "\n");

            var bodyMatch = Regex.Match(text, @"(?m)^Body:[ \t]*$");
            if (!bodyMatch.Success) return result;

            result.Header = text.Substring(0, bodyMatch.Index + bodyMatch.Length) + "\n";
            result.Loaded = true;

            string body = text.Substring(bodyMatch.Index + bodyMatch.Length);

            // "  - Item: Name" 으로 시작하는 블록 단위로 자른다.
            // (직접 생성한 파일은 뒤에 "    # 한글설명" 주석이 붙으므로 함께 허용)
            var starts = Regex.Matches(body, @"(?m)^  - Item:[ \t]*([^\s#]+)[ \t]*(?:#[^\n]*)?$");
            for (int i = 0; i < starts.Count; i++)
            {
                int from = starts[i].Index;
                int to   = (i + 1 < starts.Count) ? starts[i + 1].Index : body.Length;
                string raw = body.Substring(from, to - from).TrimEnd('\n') + "\n";

                var entry = new ExistingEntry
                {
                    ItemName = starts[i].Groups[1].Value.Trim().Trim('"', '\''),
                    Raw      = raw,
                };

                foreach (Match f in Regex.Matches(raw, @"(?m)^    ([A-Za-z]\w*):[ \t]*(\S.*?)[ \t]*$"))
                {
                    string value = f.Groups[2].Value;
                    int hash = value.IndexOf(" #", StringComparison.Ordinal);
                    if (hash >= 0) value = value.Substring(0, hash).TrimEnd();
                    if (value.Length > 0)
                        entry.Fields[f.Groups[1].Value] = value;
                }

                result.ByItem[entry.ItemName] = entry;
                result.Order.Add(entry);
            }
            return result;
        }

        private static string ReadAnyEncoding(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            try   { return new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(949).GetString(bytes); }
        }
    }

    public sealed class WriteStats
    {
        /// <summary>그대로 활성 상태로 출력된 항목</summary>
        public int Active;
        /// <summary>통째로 주석 처리된 항목 (item_db 미등록 / RewardGroup 미정)</summary>
        public int CommentedEntries;
        /// <summary>활성 항목 안에서 줄 단위로 주석 처리된 아이템</summary>
        public int CommentedLines;
        /// <summary>lub 에 없어 원문 그대로 보존된 기존 항목</summary>
        public int PreservedOnly;
        /// <summary>item_db 이름이 aegis_NNN 자리표시라 lub 이름을 주석으로 붙인 줄</summary>
        public int PlaceholderNames;
        public readonly List<string> Warnings = new();
    }

    /// <summary>생성되는 yml 안에 들어갈 주석 문구 (한/영)</summary>
    public sealed class Loc
    {
        public string NoItemDb    = "";
        public string NoReward    = "";
        public string AllTargets  = "";
        public string AllReqs     = "";
        public string HeaderNote  = "";
        public string LeftoverFmt = "";

        public static readonly Loc Ko = new()
        {
            NoItemDb   = "item_db 미등록",
            NoReward   = "RewardGroup 미정",
            AllTargets = "대상 아이템 전부 item_db 미등록",
            AllReqs    = "재료 전부 item_db 미등록",
            HeaderNote =
@"# 맨 앞에 '#' 이 붙은 항목/줄은 item_db 에 없는 아이템입니다.
# item_db 에 추가한 뒤 생성기를 다시 돌리면 자동으로 주석이 풀립니다.
# ('#' 한 글자만 지워도 됩니다 - 들여쓰기는 그대로 맞춰져 있습니다)
# '# lub:' 주석은 item_db 이름이 aegis_NNN 자리표시일 때 lub 의 원래 이름입니다.",
            LeftoverFmt = "# 클라이언트 lub 에는 없지만 기존 {0}.yml 에 있던 항목 (원문 유지)",
        };

        public static readonly Loc En = new()
        {
            NoItemDb   = "not in item_db",
            NoReward   = "RewardGroup unset",
            AllTargets = "all target items missing from item_db",
            AllReqs    = "all requirements missing from item_db",
            HeaderNote =
@"# Entries/lines starting with '#' reference items that are not in item_db.
# Add them to item_db and re-run the generator to uncomment automatically.
# (Or just delete the single leading '#' - indentation already lines up.)
# A '# lub:' note shows the original lub name when item_db uses an aegis_NNN placeholder.",
            LeftoverFmt = "# Not present in the client lub, kept verbatim from the existing {0}.yml",
        };

        public static Loc Get(bool korean) => korean ? Ko : En;
    }

    public static class YamlWriter
    {
        private const string TodoReward = "TODO_UNKNOWN_REWARD_GROUP";

        private const string License =
@"# This file is a part of rAthena.
#   Copyright(C) 2022 rAthena Development Team
#   https://rathena.org - https://github.com/rathena
#
# This program is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# This program is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with this program. If not, see <http://www.gnu.org/licenses/>.
#
";

        private static string BuildHeader(string title, string type, Loc loc) =>
            License +
            "###########################################################################\n" +
            "# " + title + "\n" +
            "###########################################################################\n" +
            "#\n" +
            loc.HeaderNote + "\n" +
            "###########################################################################\n" +
            "\n" +
            "Header:\n" +
            "  Type: " + type + "\n" +
            "  Version: 1\n" +
            "\n" +
            "Body:\n";

        private static readonly string[] UpgradePreserve =
            { "RandomOptionGroup", "ResultRefine", "ResultRefineMinimum", "ResultRefineMaximum" };

        // ── 한 줄 주석 처리: '#' 를 0열에 붙여 나머지는 그대로 둔다 ──────
        //    ('#' 한 글자만 지우면 원래 들여쓰기가 복원된다)
        private static string Comment(string line) => "#" + line;

        private sealed class ResolvedItem
        {
            public string Name    = "";
            public string LubName = "";
            public int    ItemId;
            public int    Amount  = 1;
            public bool   Known;
        }

        // item_db 에 이름이 아직 안 붙어 "aegis_480669" 같은 자리표시로 등록된 아이템
        private static readonly Regex PlaceholderName = new(@"^aegis_\d+$", RegexOptions.Compiled);

        /// <summary>item_db 이름이 자리표시면 lub 의 진짜 이름을 주석으로 알려준다.</summary>
        private static string LubNameHint(string dbName, string lubName)
        {
            if (!PlaceholderName.IsMatch(dbName)) return "";
            if (lubName.Length == 0 || lubName == dbName) return "";
            return "    # lub: " + lubName;
        }

        // ── laphine_upgrade.yml ──────────────────────────────────────────
        public static WriteStats WriteUpgrade(string path, List<UpgradeBox> boxes, ItemDb items,
                                              bool comments, bool korean)
        {
            var loc   = Loc.Get(korean);
            var stats = new WriteStats();
            var old   = ExistingYaml.Load(path);
            var sb    = new StringBuilder();

            sb.Append(old.Loaded
                ? old.Header
                : BuildHeader("Laphine Upgrade Database", "LAPHINE_UPGRADE_DB", loc));

            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var box in boxes.OrderBy(b => b.ItemId))
            {
                bool boxKnown = items.TryGet(box.ItemId, out string aegis);
                string itemName = boxKnown ? aegis : box.Key;

                var targets = ResolveList(box.TargetItems, items);
                int knownTargets = targets.Count(t => t.Known);

                bool commentEntry = !boxKnown || knownTargets == 0;

                ExistingEntry? prev = null;
                if (boxKnown) old.ByItem.TryGetValue(aegis, out prev);

                var lines = new List<string>();

                string head = "  - Item: " + itemName;
                var note = new List<string>();
                if (!boxKnown) note.Add($"ID {box.ItemId} - {loc.NoItemDb}");
                if (knownTargets == 0) note.Add(loc.AllTargets);
                if (boxKnown && LubNameHint(aegis, box.Key).Length > 0)
                { note.Add("lub: " + box.Key); stats.PlaceholderNames++; }
                if (comments && box.NeedSourceString.Length > 0) note.Add(box.NeedSourceString);
                if (note.Count > 0) head += "    # " + string.Join(" | ", note);
                lines.Add(head);

                foreach (var key in UpgradePreserve)
                    if (prev != null && prev.Fields.TryGetValue(key, out var v))
                        lines.Add($"    {key}: {v}");

                if ((box.NeedRefineMin ?? 0) > 0)
                    lines.Add("    MinimumRefine: " + box.NeedRefineMin);

                if (box.NeedRefineMax.HasValue && box.NeedRefineMax.Value != LaphineParser.MaxRefine)
                    lines.Add("    MaximumRefine: " + box.NeedRefineMax.Value);

                if ((box.NeedOptionNumMin ?? 0) > 0)
                    lines.Add("    RequiredRandomOptions: " + box.NeedOptionNumMin);

                if (box.NotSocketEnchantItem == false)
                    lines.Add("    CardsAllowed: true");

                lines.Add("    TargetItems:");
                foreach (var t in targets)
                {
                    string line = "      - Item: " + t.Name;
                    if (t.Known)
                    {
                        string hint = LubNameHint(t.Name, t.LubName);
                        if (hint.Length > 0) stats.PlaceholderNames++;
                        lines.Add(line + hint);
                    }
                    else
                    {
                        lines.Add(Comment(line + $"    # ID {t.ItemId} - {loc.NoItemDb}"));
                        if (!commentEntry) stats.CommentedLines++;
                    }
                }

                Flush(sb, lines, commentEntry);

                if (commentEntry)
                {
                    stats.CommentedEntries++;
                    stats.Warnings.Add($"{itemName} (ID {box.ItemId}) - {string.Join(", ", note)}");
                }
                else
                {
                    stats.Active++;
                    if (boxKnown) emitted.Add(aegis);
                }
            }

            AppendLeftovers(sb, old, emitted, stats, "laphine_upgrade", loc);
            Save(path, sb.ToString());
            return stats;
        }

        // ── laphine_synthesis.yml ────────────────────────────────────────
        public static WriteStats WriteSynthesis(string path, List<SynthesisBox> boxes, ItemDb items,
                                                bool comments, bool korean)
        {
            var loc   = Loc.Get(korean);
            var stats = new WriteStats();
            var old   = ExistingYaml.Load(path);
            var sb    = new StringBuilder();

            sb.Append(old.Loaded
                ? old.Header
                : BuildHeader("Laphine Synthesis Database", "LAPHINE_SYNTHESIS_DB", loc));

            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var box in boxes.OrderBy(b => b.ItemId))
            {
                bool boxKnown = items.TryGet(box.ItemId, out string aegis);
                string itemName = boxKnown ? aegis : box.Key;

                var reqs = ResolveList(box.SourceItems, items);
                int knownReqs = reqs.Count(r => r.Known);

                ExistingEntry? prev = null;
                if (boxKnown) old.ByItem.TryGetValue(aegis, out prev);

                string? rewardGroup = null;
                if (prev != null && prev.Fields.TryGetValue("RewardGroup", out var rg))
                    rewardGroup = rg;

                bool commentEntry = !boxKnown || knownReqs == 0 || rewardGroup == null;

                var lines = new List<string>();

                string head = "  - Item: " + itemName;
                var note = new List<string>();
                if (!boxKnown) note.Add($"ID {box.ItemId} - {loc.NoItemDb}");
                if (knownReqs == 0) note.Add(loc.AllReqs);
                if (rewardGroup == null) note.Add(loc.NoReward);
                if (boxKnown && LubNameHint(aegis, box.Key).Length > 0)
                { note.Add("lub: " + box.Key); stats.PlaceholderNames++; }
                if (comments && box.NeedSourceString.Length > 0) note.Add(box.NeedSourceString);
                if (note.Count > 0) head += "    # " + string.Join(" | ", note);
                lines.Add(head);

                lines.Add("    RewardGroup: " + (rewardGroup ?? TodoReward));

                if ((box.NeedCount ?? 1) != 1)
                    lines.Add("    RequiredRequirementsCount: " + box.NeedCount);

                if ((box.NeedRefineMin ?? 0) > 0)
                    lines.Add("    MinimumRefine: " + box.NeedRefineMin);

                if (box.NeedRefineMax.HasValue && box.NeedRefineMax.Value != LaphineParser.MaxRefine)
                    lines.Add("    MaximumRefine: " + box.NeedRefineMax.Value);

                lines.Add("    Requirements:");
                foreach (var r in reqs)
                {
                    string line = "      - Item: " + r.Name;
                    if (r.Known)
                    {
                        string hint = LubNameHint(r.Name, r.LubName);
                        if (hint.Length > 0) stats.PlaceholderNames++;
                        lines.Add(line + hint);
                        if (r.Amount != 1) lines.Add("        Amount: " + r.Amount);
                    }
                    else
                    {
                        lines.Add(Comment(line + $"    # ID {r.ItemId} - {loc.NoItemDb}"));
                        if (r.Amount != 1) lines.Add(Comment("        Amount: " + r.Amount));
                        if (!commentEntry) stats.CommentedLines++;
                    }
                }

                Flush(sb, lines, commentEntry);

                if (commentEntry)
                {
                    stats.CommentedEntries++;
                    stats.Warnings.Add($"{itemName} (ID {box.ItemId}) - {string.Join(", ", note)}");
                }
                else
                {
                    stats.Active++;
                    if (boxKnown) emitted.Add(aegis);
                }
            }

            AppendLeftovers(sb, old, emitted, stats, "laphine_synthesis", loc);
            Save(path, sb.ToString());
            return stats;
        }

        // ── 공통 ─────────────────────────────────────────────────────────
        private static List<ResolvedItem> ResolveList(List<TargetItem> source, ItemDb items)
        {
            var result = new List<ResolvedItem>();
            var seen   = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var t in source)
            {
                bool known = items.TryGet(t.ItemId, out string aegis);
                string name = known ? aegis : t.Name;

                // 같은 아이템이 두 번 나오면 rathena 가 뒤엣것을 덮어쓰므로 한 번만
                if (!seen.Add(known ? name : name + "#" + t.ItemId)) continue;

                result.Add(new ResolvedItem
                {
                    Name    = name,
                    LubName = t.Name,
                    ItemId  = t.ItemId,
                    Amount  = t.Amount,
                    Known   = known,
                });
            }
            return result;
        }

        /// <summary>항목 전체를 주석 처리할지 결정해서 붙인다.</summary>
        private static void Flush(StringBuilder sb, List<string> lines, bool commentEntry)
        {
            foreach (var line in lines)
            {
                // 이미 주석인 줄은 두 번 붙이지 않는다 (항목 전체가 어차피 비활성)
                bool already = line.StartsWith("#", StringComparison.Ordinal);
                sb.Append(commentEntry && !already ? Comment(line) : line).Append('\n');
            }
        }

        // ── lub 에 없는 기존 항목은 원문 그대로 보존 ─────────────────────
        private static void AppendLeftovers(StringBuilder sb, ExistingYaml old,
                                            HashSet<string> emitted, WriteStats stats, string tag, Loc loc)
        {
            var leftovers = old.Order.Where(e => !emitted.Contains(e.ItemName)).ToList();
            if (leftovers.Count == 0) return;

            sb.Append('\n');
            sb.Append("# --------------------------------------------------------------------------\n");
            sb.Append(string.Format(loc.LeftoverFmt, tag)).Append('\n');
            sb.Append("# --------------------------------------------------------------------------\n");
            foreach (var e in leftovers)
            {
                sb.Append(e.Raw);
                stats.PreservedOnly++;
            }
        }

        private static void Save(string path, string content)
        {
            // db/re 의 다른 yml 과 같은 형식으로 쓴다 — CP949 + LF.
            //
            // 예전에는 "어차피 ASCII 라 UTF-8 과 바이트가 같다" 며 UTF-8 + CRLF 로
            // 썼는데, 한글 주석이 들어가면서 그게 깨졌다.
            // 게다가 6단계(라피네 보상)가 같은 파일을 CP949 로 읽고 다시 쓰기 때문에
            // 3단계가 UTF-8 로 써두면 한글이 통째로 뭉개진다.
            // 실제로 laphine_synthesis.yml 이 두 인코딩이 섞인 상태가 됐다.
            content = content.Replace("\r\n", "\n");

            var enc = Encoding.GetEncoding(949);

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (File.Exists(path))
                File.Copy(path, path + ".bak", true);

            File.WriteAllText(path, content, enc);
        }
    }
}
