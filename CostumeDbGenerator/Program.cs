using System.Text;
using System.Windows.Forms;

namespace CostumeDbGenerator
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args.Any(a => a == "--cli"))
                return RunCli(args);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>
        /// GUI 없이 돌리는 모드. 로그는 --log 로 지정한 파일에 UTF-8 로 저장된다.
        ///
        ///   CostumeDbGenerator.exe --cli --root=C:\rathena --lua=...\itemInfo_true.lua
        ///                          [--grf=...] (GRF 지정 시 lua 3개를 자동 탐색)
        ///                          [--pkg=...\packageitem.lub] [--log=out.txt]
        ///                          [--apply] [--npc] [--equip] [--no-src]
        ///                          [--no-stones] [--no-boxes] [--no-backup]
        ///
        /// --npc / --equip 는 켜야 동작한다 (스크립트·장비 DB 를 직접 건드리므로).
        ///
        /// --apply 를 주지 않으면 미리보기(파일 저장 없음)로 동작한다.
        /// </summary>
        private static int RunCli(string[] args)
        {
            string Arg(string key, string def = "")
            {
                string p = "--" + key + "=";
                string? hit = args.FirstOrDefault(a => a.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                return hit == null ? def : hit.Substring(p.Length).Trim('"');
            }
            bool Flag(string key) => args.Any(a => string.Equals(a, "--" + key, StringComparison.OrdinalIgnoreCase));

            var opt = new GenOptions
            {
                RathenaRoot = Arg("root"),
                LuaPath = Arg("lua"),
                PackagePath = Arg("pkg"),
                GrfPath = Arg("grf"),
                MoveInfoPath = Arg("move"),
                EquipPropPath = Arg("prop"),
                DoStones = !Flag("no-stones"),
                DoBoxes = !Flag("no-boxes"),
                DoSrc = !Flag("no-src"),
                DoNpc = Flag("npc"),
                DoCostumeEquip = Flag("equip"),
                DoCombos = Flag("combos"),
                PreserveScripts = !Flag("no-preserve"),
                Backup = !Flag("no-backup"),
                DryRun = !Flag("apply"),
            };

            string logPath = Arg("log", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "costume_db_log.txt"));

            string? err = Generator.Validate(opt.RathenaRoot);
            if (err == null && opt.GrfPath.Length > 0
                && !File.Exists(opt.GrfPath) && !Directory.Exists(opt.GrfPath))
                err = "GRF 를 찾을 수 없습니다: " + opt.GrfPath;
            if (err == null && opt.GrfPath.Length == 0 && !File.Exists(opt.LuaPath))
                err = "itemInfo 파일을 찾을 수 없습니다: " + opt.LuaPath;
            if (err != null)
            {
                File.WriteAllText(logPath, "오류: " + err + "\n", Encoding.UTF8);
                return 2;
            }

            var result = new Generator(opt).Run();

            var sb = new StringBuilder();
            foreach (string line in result.Log) sb.AppendLine(line);
            if (result.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("──────── 경고 요약 (" + result.Warnings.Count + "건) ────────");
                foreach (string w in result.Warnings) sb.AppendLine("  " + w);
            }
            File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8);
            return result.Failed ? 1 : 0;
        }
    }
}
