using CostumeDbGenerator;
using LaphineDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 3단계 — 라피네 상자.
    ///
    /// lapineupgradebox.lub  → laphine_upgrade.yml
    /// lapineddukddakbox.lub → laphine_synthesis.yml
    ///
    /// 로직은 LaphineDbGenerator 의 파서·작성기를 그대로 링크해서 쓴다.
    /// 1·2단계가 먼저 아이템을 넣어야 여기서 AegisName 을 찾을 수 있으므로
    /// 반드시 마지막에 돌린다.
    /// </summary>
    public static class LaphineStage
    {
        private static readonly string[] UpgradeNames =
            { "lapineupgradebox.lub", "lapineupgradebox.lua" };
        private static readonly string[] SynthesisNames =
            { "lapineddukddakbox.lub", "lapineddukddakbox.lua" };

        public static void Run(string rathenaRoot, string source,
                               string upgradeFile, string synthFile, string luaPath,
                               bool korean, bool comments, bool dryRun,
                               List<string> log, List<string> warnings)
        {
            log.Add("╔══════════════════════════════════════════════════╗");
            log.Add("║  3단계 — 라피네 상자                               ║");
            log.Add("╚══════════════════════════════════════════════════╝");

            string dbRe = Path.Combine(rathenaRoot, "db", "re");
            if (!Directory.Exists(dbRe))
            {
                warnings.Add("db/re 를 찾지 못해 라피네 단계를 건너뜁니다.");
                return;
            }

            List<UpgradeBox> upgrades = new List<UpgradeBox>();
            List<SynthesisBox> synthesis = new List<SynthesisBox>();

            string? upPath, syPath;
            byte[]? up = SourceFile.Read(upgradeFile, source, UpgradeNames, out upPath);
            byte[]? sy = SourceFile.Read(synthFile, source, SynthesisNames, out syPath);

            if (up == null && sy == null)
            {
                warnings.Add("라피네: lapineupgradebox / lapineddukddakbox 를 찾지 못했습니다. " +
                             "②에서 파일을 직접 지정하거나 GRF 를 고르세요. " + SourceFile.LastError);
                return;
            }

            if (up != null)
            {
                log.Add($"      {Path.GetFileName(upPath)}  ({up.Length:N0} bytes)");
                upgrades = LaphineParser.ParseUpgrade(LaphineParser.ToLuaSource(up));
                log.Add($"      업그레이드 상자 {upgrades.Count}종");
            }
            if (sy != null)
            {
                log.Add($"      {Path.GetFileName(syPath)}  ({sy.Length:N0} bytes)");
                synthesis = LaphineParser.ParseSynthesis(LaphineParser.ToLuaSource(sy));
                log.Add($"      뚝딱(합성) 상자 {synthesis.Count}종");
            }

            if (dryRun)
            {
                log.Add("      (미리보기 - 저장 안 함)");
                return;
            }

            // 1·2단계가 넣은 신규 아이템까지 포함해서 읽는다
            var items = new LaphineDbGenerator.ItemDb();
            items.Load(Path.Combine(rathenaRoot, "db"));
            log.Add($"      item_db 아이템 {items.IdToAegis.Count:N0}건");
            if (items.IdToAegis.Count == 0)
            {
                warnings.Add("라피네: item_db 를 읽지 못했습니다.");
                return;
            }

            var w = new List<string>();
            if (upgrades.Count > 0)
            {
                var st = YamlWriter.WriteUpgrade(Path.Combine(dbRe, "laphine_upgrade.yml"),
                                                 upgrades, items, comments, korean);
                Report(log, w, "laphine_upgrade.yml", st);
            }
            if (synthesis.Count > 0)
            {
                string sp = Path.Combine(dbRe, "laphine_synthesis.yml");
                var st = YamlWriter.WriteSynthesis(sp, synthesis, items, comments, korean);
                Report(log, w, "laphine_synthesis.yml", st);

                // 보상은 서버 데이터라 만들 수 없다. 설명문에서 후보만 뽑아 주석으로 남긴다.
                if (File.Exists(luaPath))
                {
                    try
                    {
                        RewardHint.Annotate(sp, CostumeDbGenerator.LuaItemInfo.Parse(luaPath),
                                            items.IdToAegis, log);
                    }
                    catch (Exception ex) { warnings.Add("라피네: 보상 후보 주석 실패 - " + ex.Message); }
                }
            }
            foreach (string x in w) warnings.Add("라피네: " + x);
        }

        private static void Report(List<string> log, List<string> warn, string file, WriteStats st)
        {
            log.Add($"      저장: {file}");
            foreach (var f in st.GetType().GetFields())
            {
                object? v = f.GetValue(st);
                if (v is int n && n > 0) log.Add($"        {f.Name} = {n}");
                if (v is List<string> ls) foreach (string x in ls) warn.Add(x);
            }
            foreach (var pr in st.GetType().GetProperties())
            {
                object? v = pr.GetValue(st);
                if (v is int n && n > 0) log.Add($"        {pr.Name} = {n}");
                if (v is List<string> ls) foreach (string x in ls) warn.Add(x);
            }
        }
    }
}
