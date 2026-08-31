using System.Text;
using System.Drawing;
using System.Windows.Forms;

namespace ItemReformGenerator
{
    public sealed class MainForm : Form
    {
        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ItemReformGenerator.cfg");

        private readonly TextBox _txtRoot = new TextBox();
        private readonly TextBox _txtGrf = new TextBox();
        private readonly TextBox _txtReform = new TextBox();
        private readonly TextBox _txtName = new TextBox();
        private readonly RadioButton _rbGrf = new RadioButton();
        private readonly RadioButton _rbFiles = new RadioButton();
        private readonly Label _lbReform = new Label();
        private readonly Label _lbName = new Label();
        private Button _bReform = null!, _bName = null!;
        private readonly CheckBox _cbBackup = new CheckBox();
        private readonly Label _lblDetect = new Label();
        private readonly Button _btnPreview = new Button();
        private readonly Button _btnApply = new Button();
        private readonly TextBox _log = new TextBox();
        private readonly Label _status = new Label();

        public MainForm()
        {
            Text = "Item Reform Generator  —  리폼 DB 생성기";
            Font = new Font("맑은 고딕", 9f);
            ClientSize = new Size(880, 620);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(700, 520);

            int y = 12;

            var g1 = new GroupBox
            {
                Text = "① rAthena 폴더  (db/re/item_reform.yml 을 갱신합니다)",
                Location = new Point(12, y),
                Size = new Size(856, 82),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtRoot.SetBounds(14, 26, 700, 25);
            _txtRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtRoot.TextChanged += (s, e) => Detect();
            var b1 = MakeBrowse(722, 25);
            b1.Click += (s, e) => PickFolder(_txtRoot);
            _lblDetect.SetBounds(16, 55, 820, 18);
            _lblDetect.ForeColor = Color.DimGray;
            _lblDetect.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            g1.Controls.AddRange(new Control[] { _txtRoot, b1, _lblDetect });
            Controls.Add(g1);
            y += 92;

            var g2 = new GroupBox
            {
                Text = "② 클라이언트 lua",
                Location = new Point(12, y),
                Size = new Size(856, 178),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _rbGrf.Text = "GRF / GPF 에서 자동으로 읽기";
            _rbGrf.SetBounds(16, 24, 300, 22);
            _rbGrf.Checked = true;
            _rbGrf.CheckedChanged += (s, e) => Sync();
            _txtGrf.SetBounds(86, 48, 628, 25);
            _txtGrf.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var bg = MakeBrowse(722, 47);
            bg.Click += (s, e) => PickFile(_txtGrf, "GRF / GPF 선택", "GRF/GPF|*.grf;*.gpf;*.thor;*.rgz|모든 파일|*.*");

            _rbFiles.Text = "파일 직접 선택";
            _rbFiles.SetBounds(16, 80, 200, 22);
            _rbFiles.CheckedChanged += (s, e) => Sync();

            _lbReform.SetBounds(16, 112, 66, 20); _lbReform.Text = "reform";
            _txtReform.SetBounds(86, 108, 628, 25);
            _txtReform.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bReform = MakeBrowse(722, 107);
            _bReform.Click += (s, e) => PickFile(_txtReform, "itemreformsystem.lub", "lua/lub|*.lua;*.lub|모든 파일|*.*");

            _lbName.SetBounds(16, 145, 66, 20); _lbName.Text = "nameTbl";
            _txtName.SetBounds(86, 141, 628, 25);
            _txtName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bName = MakeBrowse(722, 140);
            _bName.Click += (s, e) => PickFile(_txtName, "itemdbnametbl.lub", "lua/lub|*.lua;*.lub|모든 파일|*.*");

            g2.Controls.AddRange(new Control[] {
                _rbGrf, _txtGrf, bg, _rbFiles,
                _lbReform, _txtReform, _bReform, _lbName, _txtName, _bName });
            Controls.Add(g2);
            y += 188;

            _cbBackup.Text = "저장 전 .bak 백업";
            _cbBackup.Checked = true;
            _cbBackup.SetBounds(16, y, 190, 22);
            Controls.Add(_cbBackup);
            y += 28;

            _btnPreview.Text = "미리보기 (저장 안 함)";
            _btnPreview.SetBounds(12, y, 260, 36);
            _btnPreview.Click += (s, e) => Run(true);
            _btnApply.Text = "적용 — item_reform.yml 에 덧붙이기";
            _btnApply.SetBounds(280, y, 588, 36);
            _btnApply.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _btnApply.Click += (s, e) => Run(false);
            Controls.AddRange(new Control[] { _btnPreview, _btnApply });
            y += 46;

            var g3 = new GroupBox
            {
                Text = "진행 로그",
                Location = new Point(12, y),
                Size = new Size(856, ClientSize.Height - y - 44),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            _log.Multiline = true;
            _log.ScrollBars = ScrollBars.Both;
            _log.WordWrap = false;
            _log.ReadOnly = true;
            _log.BackColor = Color.White;
            _log.Font = new Font("Consolas", 9f);
            _log.SetBounds(10, 22, 836, g3.Height - 34);
            _log.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            g3.Controls.Add(_log);
            Controls.Add(g3);

            _status.SetBounds(14, ClientSize.Height - 26, 856, 20);
            _status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _status.ForeColor = Color.DimGray;
            _status.Text = "경로를 지정한 뒤 [미리보기] 로 먼저 확인하세요.";
            Controls.Add(_status);

            LoadConfig();
            Sync();
            Detect();
        }

        private static Button MakeBrowse(int x, int y)
        {
            var b = new Button { Text = "찾기...", Size = new Size(110, 27), Location = new Point(x, y) };
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            return b;
        }

        private void Sync()
        {
            bool grf = _rbGrf.Checked;
            _txtGrf.Enabled = grf;
            foreach (Control c in new Control[] { _lbReform, _txtReform, _bReform, _lbName, _txtName, _bName })
                c.Enabled = !grf;
        }

        private void PickFolder(TextBox t)
        {
            using var d = new FolderBrowserDialog { Description = "rAthena 최상위 폴더", ShowNewFolderButton = false };
            if (Directory.Exists(t.Text)) d.SelectedPath = t.Text;
            if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.SelectedPath;
        }

        private void PickFile(TextBox t, string title, string filter)
        {
            using var d = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
            if (File.Exists(t.Text)) d.InitialDirectory = Path.GetDirectoryName(t.Text);
            if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName;
        }

        private void Detect()
        {
            string root = _txtRoot.Text.Trim();
            if (root.Length == 0) { _lblDetect.Text = "rAthena 폴더를 선택하세요."; _lblDetect.ForeColor = Color.DimGray; return; }
            string? err = ReformGenerator.Validate(root);
            if (err != null) { _lblDetect.Text = "✕ " + err; _lblDetect.ForeColor = Color.Firebrick; return; }
            _lblDetect.Text = "✓ db/re/item_reform.yml 확인";
            _lblDetect.ForeColor = Color.SeaGreen;
        }

        private async void Run(bool dryRun)
        {
            _log.Clear();
            string? err = ReformGenerator.Validate(_txtRoot.Text.Trim());
            if (err != null) { MessageBox.Show(this, err, "경로 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            if (_rbGrf.Checked && !File.Exists(_txtGrf.Text.Trim()) && !Directory.Exists(_txtGrf.Text.Trim()))
            { MessageBox.Show(this, "GRF / GPF 를 찾을 수 없습니다.", "경로 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            if (!dryRun && MessageBox.Show(this,
                    "db/re/item_reform.yml 끝에 새 리폼권을 덧붙입니다.\n계속할까요?",
                    "적용 확인", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            var opt = new ReformOptions
            {
                RathenaRoot = _txtRoot.Text.Trim(),
                GrfPath = _rbGrf.Checked ? _txtGrf.Text.Trim() : "",
                ReformLua = _rbGrf.Checked ? "" : _txtReform.Text.Trim(),
                NameTblLua = _rbGrf.Checked ? "" : _txtName.Text.Trim(),
                Backup = _cbBackup.Checked,
                DryRun = dryRun,
            };
            SaveConfig();

            _btnApply.Enabled = _btnPreview.Enabled = false;
            _status.Text = dryRun ? "미리보기 실행 중..." : "적용 중...";

            var result = await Task.Run(() => new ReformGenerator(opt).Run());

            var sb = new StringBuilder();
            foreach (string l in result.Log) sb.AppendLine(l);
            if (result.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("──────── 경고 요약 (" + result.Warnings.Count + "건) ────────");
                foreach (string w in result.Warnings) sb.AppendLine("  " + w);
            }
            _log.Text = sb.ToString();
            _log.SelectionStart = 0;
            _log.ScrollToCaret();

            _btnApply.Enabled = _btnPreview.Enabled = true;
            _status.Text = result.Failed ? "실패 — 로그를 확인하세요."
                : dryRun ? "미리보기 완료. 문제 없으면 [적용]." : "적용 완료.";
        }

        private void LoadConfig()
        {
            if (!File.Exists(ConfigPath)) return;
            foreach (string line in File.ReadAllLines(ConfigPath, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "root": _txtRoot.Text = v; break;
                    case "grf": _txtGrf.Text = v; break;
                    case "reform": _txtReform.Text = v; break;
                    case "nametbl": _txtName.Text = v; break;
                    case "grfmode": _rbGrf.Checked = v == "1"; _rbFiles.Checked = v != "1"; break;
                    case "backup": _cbBackup.Checked = v == "1"; break;
                }
            }
        }

        private void SaveConfig()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("root=" + _txtRoot.Text.Trim());
                sb.AppendLine("grf=" + _txtGrf.Text.Trim());
                sb.AppendLine("reform=" + _txtReform.Text.Trim());
                sb.AppendLine("nametbl=" + _txtName.Text.Trim());
                sb.AppendLine("grfmode=" + (_rbGrf.Checked ? 1 : 0));
                sb.AppendLine("backup=" + (_cbBackup.Checked ? 1 : 0));
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
