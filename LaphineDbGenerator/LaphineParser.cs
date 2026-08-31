using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using GRF.FileFormats.LubFormat;

namespace LaphineDbGenerator
{
    public sealed class TargetItem
    {
        public string Name  { get; set; } = "";
        public int    ItemId{ get; set; }
        public int    Amount{ get; set; } = 1;
    }

    /// <summary>lapineupgradebox.lub 의 tblLapineUpgradeBox.targets 한 항목</summary>
    public sealed class UpgradeBox
    {
        public string Key                  { get; set; } = "";
        public int    ItemId               { get; set; }
        public int?   NeedRefineMin        { get; set; }
        public int?   NeedRefineMax        { get; set; }
        public int?   NeedOptionNumMin     { get; set; }
        public bool?  NotSocketEnchantItem { get; set; }
        public string NeedSourceString     { get; set; } = "";
        public List<TargetItem> TargetItems { get; } = new();
    }

    /// <summary>lapineddukddakbox.lub 의 tblLapineDdukddakBox.sources 한 항목</summary>
    public sealed class SynthesisBox
    {
        public string Key              { get; set; } = "";
        public int    ItemId           { get; set; }
        public int?   NeedCount        { get; set; }
        public int?   NeedRefineMin    { get; set; }
        public int?   NeedRefineMax    { get; set; }
        public string NeedSourceString { get; set; } = "";
        public List<TargetItem> SourceItems { get; } = new();
    }

    public static class LaphineParser
    {
        public const int MaxRefine = 20;   // rathena RE 기준 MAX_REFINE

        // ── .lub 바이트 → 루아 소스 ──────────────────────────────────────
        public static string ToLuaSource(byte[] data)
        {
            bool compiled = data.Length >= 4 && data[0] == 0x1B &&
                            data[1] == (byte)'L' && data[2] == (byte)'u' && data[3] == (byte)'a';

            if (!compiled)
                return DecodeText(data);

            var lub = new Lub(data);
            string src = lub.Decompile();
            if (string.IsNullOrEmpty(src))
                throw new Exception("디컴파일 결과가 비어 있습니다.");
            return src;
        }

        private static string DecodeText(byte[] data)
        {
            // UTF-8 로 먼저 시도, 깨지면 CP949
            try
            {
                var utf8 = new UTF8Encoding(false, true);
                return utf8.GetString(data);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(949).GetString(data);
            }
        }

        // ── 문자열/주석을 인식하는 루아 스캐너 ───────────────────────────
        /// <summary>start 위치의 '{' 부터 짝이 맞는 '}' 까지(포함)를 잘라낸다.</summary>
        public static string ExtractBraces(string text, int start)
        {
            int depth = 0;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '-' && i + 1 < text.Length && text[i + 1] == '-')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    char q = c;
                    i++;
                    while (i < text.Length && text[i] != q)
                    {
                        if (text[i] == '\\') i++;
                        i++;
                    }
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return text.Substring(start, i - start + 1);
                }
            }
            throw new Exception($"중괄호 짝이 맞지 않습니다 (위치 {start}).");
        }

        /// <summary>`name = {` 형태를 찾아 '{' 의 인덱스를 돌려준다. 없으면 -1.</summary>
        public static int FindTable(string text, string name, int from = 0)
        {
            var m = Regex.Match(text.Substring(from), $@"(?:^|[^\w.]){Regex.Escape(name)}\s*=\s*\{{");
            if (!m.Success) return -1;
            return from + m.Index + m.Length - 1;
        }

        /// <summary>테이블 본문에서 depth 1 의 `["key"] = { ... }` 항목들을 순회한다.</summary>
        public static IEnumerable<(string Key, string Body)> IterateKeyedTables(string tableBody)
        {
            // tableBody 는 '{' 로 시작해서 '}' 로 끝남
            var rx = new Regex(@"\[\s*""((?:[^""\\]|\\.)*)""\s*\]\s*=\s*\{");
            int pos = 1;
            while (pos < tableBody.Length)
            {
                var m = rx.Match(tableBody, pos);
                if (!m.Success) yield break;

                int braceIdx = m.Index + m.Length - 1;
                string body  = ExtractBraces(tableBody, braceIdx);
                yield return (Unescape(m.Groups[1].Value), body);
                pos = braceIdx + body.Length;
            }
        }

        private static string Unescape(string s) =>
            s.Replace("\\\"", "\"").Replace("\\\\", "\\").Replace("\\n", "\n");

        // ── 필드 헬퍼 ────────────────────────────────────────────────────
        public static int? FieldInt(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : (int?)null;
        }

        public static bool? FieldBool(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*(true|false)");
            return m.Success ? m.Groups[1].Value == "true" : (bool?)null;
        }

        public static string FieldStr(string body, string field)
        {
            var m = Regex.Match(body, $@"\b{Regex.Escape(field)}\s*=\s*""((?:[^""\\]|\\.)*)""");
            return m.Success ? Unescape(m.Groups[1].Value) : "";
        }

        private static string? FieldTableBody(string body, string field)
        {
            int i = FindTable(body, field);
            return i < 0 ? null : ExtractBraces(body, i);
        }

        // ── lapineupgradebox.lub ─────────────────────────────────────────
        public static List<UpgradeBox> ParseUpgrade(string src)
        {
            var result = new List<UpgradeBox>();

            int root = FindTable(src, "tblLapineUpgradeBox");
            if (root < 0) throw new Exception("tblLapineUpgradeBox 테이블을 찾지 못했습니다.");
            string rootBody = ExtractBraces(src, root);

            string? targets = FieldTableBody(rootBody, "targets");
            if (targets == null) throw new Exception("tblLapineUpgradeBox.targets 를 찾지 못했습니다.");

            foreach (var (key, body) in IterateKeyedTables(targets))
            {
                var box = new UpgradeBox
                {
                    Key                  = key,
                    ItemId               = FieldInt(body, "ItemID") ?? 0,
                    NeedRefineMin        = FieldInt(body, "NeedRefineMin"),
                    NeedRefineMax        = FieldInt(body, "NeedRefineMax"),
                    NeedOptionNumMin     = FieldInt(body, "NeedOptionNumMin"),
                    NotSocketEnchantItem = FieldBool(body, "NotSocketEnchantItem"),
                    NeedSourceString     = FieldStr(body, "NeedSource_String"),
                };

                string? items = FieldTableBody(body, "TargetItems");
                if (items != null)
                {
                    foreach (Match m in Regex.Matches(items,
                        @"\{\s*""((?:[^""\\]|\\.)*)""\s*,\s*(\d+)\s*\}"))
                    {
                        box.TargetItems.Add(new TargetItem
                        {
                            Name   = Unescape(m.Groups[1].Value),
                            ItemId = int.Parse(m.Groups[2].Value),
                            Amount = 1,
                        });
                    }
                }

                if (box.ItemId > 0)
                    result.Add(box);
            }
            return result;
        }

        // ── lapineddukddakbox.lub ────────────────────────────────────────
        public static List<SynthesisBox> ParseSynthesis(string src)
        {
            var result = new List<SynthesisBox>();

            int root = FindTable(src, "tblLapineDdukddakBox");
            if (root < 0) throw new Exception("tblLapineDdukddakBox 테이블을 찾지 못했습니다.");
            string rootBody = ExtractBraces(src, root);

            string? sources = FieldTableBody(rootBody, "sources");
            if (sources == null) throw new Exception("tblLapineDdukddakBox.sources 를 찾지 못했습니다.");

            foreach (var (key, body) in IterateKeyedTables(sources))
            {
                var box = new SynthesisBox
                {
                    Key              = key,
                    ItemId           = FieldInt(body, "ItemID") ?? 0,
                    NeedCount        = FieldInt(body, "NeedCount"),
                    NeedRefineMin    = FieldInt(body, "NeedRefineMin"),
                    NeedRefineMax    = FieldInt(body, "NeedRefineMax"),
                    NeedSourceString = FieldStr(body, "NeedSource_String"),
                };

                string? items = FieldTableBody(body, "SourceItems");
                if (items != null)
                {
                    foreach (Match m in Regex.Matches(items,
                        @"\{\s*""((?:[^""\\]|\\.)*)""\s*,\s*(\d+)\s*,\s*(\d+)\s*\}"))
                    {
                        box.SourceItems.Add(new TargetItem
                        {
                            Name   = Unescape(m.Groups[1].Value),
                            Amount = int.Parse(m.Groups[2].Value),
                            ItemId = int.Parse(m.Groups[3].Value),
                        });
                    }
                }

                if (box.ItemId > 0)
                    result.Add(box);
            }
            return result;
        }
    }
}
