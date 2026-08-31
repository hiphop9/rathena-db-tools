using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LaphineDbGenerator
{
    /// <summary>rathena item_db*.yml 에서 아이템ID → AegisName 맵을 만든다.</summary>
    public sealed class ItemDb
    {
        public Dictionary<int, string> IdToAegis { get; } = new();
        public List<string> ScannedFiles { get; } = new();

        // item_db yml 이 UTF-8 이든 CP949 든 AegisName 은 ASCII 라
        // Latin1 로 읽으면 절대 실패하지 않으면서 정규식 매칭이 안전하다.
        private static readonly Encoding SafeAscii = Encoding.GetEncoding(28591);

        private static readonly Regex EntryRx = new(
            @"^\s*-\s*Id:\s*(\d+)\s*\r?\n\s*AegisName:\s*(\S+)",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public void Load(string dbDir)
        {
            foreach (var dir in CandidateDirs(dbDir))
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir, "item_db*.yml"))
                    LoadFile(f);
            }
        }

        private static IEnumerable<string> CandidateDirs(string dbDir)
        {
            yield return Path.Combine(dbDir, "re");
            yield return Path.Combine(dbDir, "import");
            yield return dbDir;
        }

        private void LoadFile(string path)
        {
            string text = SafeAscii.GetString(File.ReadAllBytes(path));
            int before = IdToAegis.Count;

            foreach (Match m in EntryRx.Matches(text))
            {
                int id = int.Parse(m.Groups[1].Value);
                string aegis = m.Groups[2].Value.Trim().Trim('"', '\'');
                if (aegis.Length > 0 && !IdToAegis.ContainsKey(id))
                    IdToAegis[id] = aegis;
            }

            ScannedFiles.Add($"{Path.GetFileName(path)} (+{IdToAegis.Count - before})");
        }

        public bool TryGet(int id, out string aegis) => IdToAegis.TryGetValue(id, out aegis!);

        /// <summary>laphine yml 을 쓸 폴더. db/re 가 있으면 거기, 없으면 db 폴더.</summary>
        public static string ResolveOutputDir(string dbDir)
        {
            string re = Path.Combine(dbDir, "re");
            return Directory.Exists(re) ? re : dbDir;
        }
    }
}
