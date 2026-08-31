using System.Text;
using System.Windows.Forms;

namespace ItemReformGenerator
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
        ///   ItemReformGenerator.exe --cli --root=C:\rathena
        ///                           --grf=...\data.grf
        ///                           | --reform=...\itemreformsystem.lub --nametbl=...\itemdbnametbl.lub
        ///                           [--log=out.txt] [--apply] [--no-backup]
        ///
        /// --apply 가 없으면 미리보기(저장 안 함).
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

            var opt = new ReformOptions
            {
                RathenaRoot = Arg("root"),
                ReformLua = Arg("reform"),
                NameTblLua = Arg("nametbl"),
                GrfPath = Arg("grf"),
                Backup = !Flag("no-backup"),
                DryRun = !Flag("apply"),
            };

            string logPath = Arg("log", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "item_reform_log.txt"));

            string? err = ReformGenerator.Validate(opt.RathenaRoot);
            if (err != null)
            {
                File.WriteAllText(logPath, "오류: " + err + "\n", Encoding.UTF8);
                return 2;
            }

            var result = new ReformGenerator(opt).Run();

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
