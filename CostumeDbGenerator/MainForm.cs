using System.Text;
using System.Windows.Forms;
using System.Drawing;

namespace CostumeDbGenerator
{
    public sealed class MainForm : Form
    {
        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CostumeDbGenerator.cfg");

        private readonly TextBox _txtRoot = new TextBox();
        private readonly TextBox _txtLua = new TextBox();
        private readonly TextBox _txtPkg = new TextBox();
        private readonly TextBox _txtProp = new TextBox();
        private readonly TextBox _txtMove = new TextBox();
        private readonly Label _lbMove = new Label();
        private Button _bMove = null!;
        private readonly TextBox _txtGrf = new TextBox();
        private readonly RadioButton _rbGrf = new RadioButton();
        private readonly RadioButton _rbFiles = new RadioButton();
        private readonly Label _lbLua = new Label();
        private readonly Label _lbPkg = new Label();
        private readonly Label _lbProp = new Label();
        private Button _bLua = null!;
        private Button _bPkg = null!;
        private Button _bProp = null!;
        private readonly Label _lblDetect = new Label();

        private readonly CheckBox _cbStones = new CheckBox();
        private readonly CheckBox _cbBoxes = new CheckBox();
        private readonly CheckBox _cbSrc = new CheckBox();
        private readonly CheckBox _cbNpc = new CheckBox();
        private readonly CheckBox _cbEquip = new CheckBox();
        private readonly CheckBox _cbCombos = new CheckBox();
        private readonly CheckBox _cbPreserve = new CheckBox();
        private readonly CheckBox _cbBackup = new CheckBox();

        private readonly Button _btnPreview = new Button();
        private readonly Button _btnApply = new Button();
        private readonly TextBox _log = new TextBox();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly Label _status = new Label();

        public MainForm()
        {
            Text = "Costume DB Generator  —  의상 / 의상 인챈트 스톤 DB 생성기";
            Font = new Font("맑은 고딕", 9f);
            ClientSize = new Size(880, 720);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(700, 560);

            int y = 12;

            // ── rAthena 폴더 ────────────────────────────────────────────────
            var g1 = new GroupBox
            {
                Text = "① rAthena 폴더  (db/re · src/map · npc 를 여기서 읽습니다)",
                Location = new Point(12, y),
                Size = new Size(856, 82),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtRoot.SetBounds(14, 26, 700, 25);
            _txtRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtRoot.TextChanged += (s, e) => Detect();
            var b1 = MakeBrowse(722, 25);
            b1.Click += (s, e) => PickFolder(_txtRoot, "rAthena 최상위 폴더를 선택하세요");
            _lblDetect.SetBounds(16, 55, 820, 18);
            _lblDetect.ForeColor = Color.DimGray;
            _lblDetect.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            g1.Controls.AddRange(new Control[] { _txtRoot, b1, _lblDetect });
            Controls.Add(g1);
            y += 92;

            // ── 클라이언트 lua ──────────────────────────────────────────────
            var g2 = new GroupBox
            {
                Text = "② 클라이언트 lua",
                Location = new Point(12, y),
                Size = new Size(856, 245),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            // itemInfo 는 GRF 가 아니라 클라이언트 System 폴더에 있으므로 항상 파일로 고른다.
            _lbLua.SetBounds(16, 30, 66, 20); _lbLua.Text = "itemInfo";
            _txtLua.SetBounds(86, 26, 628, 25);
            _txtLua.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bLua = MakeBrowse(722, 25);
            _bLua.Click += (s, e) => PickFile(_txtLua, "itemInfo 파일 (System 폴더)", "lua/lub|*.lua;*.lub|모든 파일|*.*");

            // 나머지 둘은 GRF 에서 자동으로 찾거나, 직접 고르거나.
            _rbGrf.Text = "packageitem · equipProp 를 GRF / GPF 에서 자동으로 읽기";
            _rbGrf.SetBounds(16, 60, 420, 22);
            _rbGrf.Checked = true;
            _rbGrf.CheckedChanged += (s, e) => SyncLuaMode();

            _txtGrf.SetBounds(86, 84, 628, 25);
            _txtGrf.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var bg = MakeBrowse(722, 83);
            bg.Click += (s, e) => PickFile(_txtGrf, "GRF / GPF 선택",
                "GRF/GPF|*.grf;*.gpf;*.thor;*.rgz|모든 파일|*.*");

            _rbFiles.Text = "파일 직접 선택";
            _rbFiles.SetBounds(16, 116, 200, 22);
            _rbFiles.CheckedChanged += (s, e) => SyncLuaMode();

            _lbPkg.SetBounds(16, 148, 70, 20); _lbPkg.Text = "packageitem";
            _txtPkg.SetBounds(86, 144, 628, 25);
            _txtPkg.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bPkg = MakeBrowse(722, 143);
            _bPkg.Click += (s, e) => PickFile(_txtPkg, "packageitem.lub (probabilityinfo 폴더)", "lua/lub|*.lua;*.lub|모든 파일|*.*");

            _lbProp.SetBounds(16, 181, 70, 20); _lbProp.Text = "equipProp";
            _txtProp.SetBounds(86, 177, 628, 25);
            _txtProp.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bProp = MakeBrowse(722, 176);
            _bProp.Click += (s, e) => PickFile(_txtProp, "equipmentproperties.lub", "lua/lub|*.lua;*.lub|모든 파일|*.*");

            _lbMove.SetBounds(16, 214, 70, 20); _lbMove.Text = "itemMove";
            _txtMove.SetBounds(86, 210, 628, 25);
            _txtMove.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _bMove = MakeBrowse(722, 209);
            _bMove.Click += (s, e) => PickFile(_txtMove, "itemmoveinfov5.txt (data 폴더)", "txt|*.txt|모든 파일|*.*");

            g2.Controls.AddRange(new Control[] {
                _lbLua, _txtLua, _bLua,
                _rbGrf, _txtGrf, bg, _rbFiles,
                _lbPkg, _txtPkg, _bPkg, _lbProp, _txtProp, _bProp,
                _lbMove, _txtMove, _bMove });
            Controls.Add(g2);
            y += 255;

            // ── 생성 대상 ───────────────────────────────────────────────────
            var g3 = new GroupBox
            {
                Text = "③ 생성 대상",
                Location = new Point(12, y),
                Size = new Size(856, 130),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Init(_cbStones, "의상 스톤 + 인챈트 카드  →  item_db_etc.yml", 16, 26, 400, true);
            Init(_cbBoxes, "스톤 상자  →  item_db_usable.yml + item_group_db.yml", 16, 50, 400, true);
            // NPC 는 스크립트 본문을 직접 건드리므로 기본 꺼짐(선택했을 때만 동작).
            Init(_cbNpc, "말랑도 NPC 매핑  →  malangdo_costume.txt  (스크립트 수정)", 16, 74, 400, false);
            Init(_cbSrc, "IG_ 상수  →  src/map/itemdb.hpp · script_constants.hpp", 430, 26, 410, true);
            Init(_cbEquip, "의상 장비  →  item_db_equip.yml", 430, 50, 410, false);
            Init(_cbCombos, "인챈트 세트효과  →  item_combos.yml", 16, 98, 400, false);
            Init(_cbPreserve, "기존 Script 블록 보존", 430, 74, 200, true);
            _cbBackup.Text = "저장 전 .bak 백업";
            _cbBackup.Checked = true;
            _cbBackup.SetBounds(650, 74, 190, 22);
            g3.Controls.AddRange(new Control[] { _cbStones, _cbBoxes, _cbNpc, _cbSrc, _cbEquip, _cbCombos, _cbPreserve, _cbBackup });
            Controls.Add(g3);
            y += 140;

            // ── 버튼 ────────────────────────────────────────────────────────
            _btnPreview.Text = "미리보기 (파일 저장 안 함)";
            _btnPreview.SetBounds(12, y, 260, 36);
            _btnPreview.Click += (s, e) => Run(true);

            _btnApply.Text = "적용 — rAthena DB / src / npc 에 반영";
            _btnApply.SetBounds(280, y, 588, 36);
            _btnApply.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _btnApply.Click += (s, e) => Run(false);
            Controls.AddRange(new Control[] { _btnPreview, _btnApply });
            y += 46;

            _bar.SetBounds(12, y, 856, 8);
            _bar.Style = ProgressBarStyle.Marquee;
            _bar.MarqueeAnimationSpeed = 0;
            _bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_bar);
            y += 16;

            var g4 = new GroupBox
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
            _log.SetBounds(10, 22, 836, g4.Height - 34);
            _log.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            g4.Controls.Add(_log);
            Controls.Add(g4);

            _status.SetBounds(14, ClientSize.Height - 26, 856, 20);
            _status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _status.ForeColor = Color.DimGray;
            _status.Text = "경로를 지정한 뒤 [미리보기] 로 먼저 확인하세요.";
            Controls.Add(_status);

            LoadConfig();
            SyncLuaMode();
            Detect();
        }

        private static void Init(CheckBox cb, string text, int x, int y, int w, bool on)
        {
            cb.Text = text; cb.Checked = on; cb.SetBounds(x, y, w, 22);
        }

        /// <summary>GRF 모드면 개별 파일 칸을 잠근다. 어느 쪽을 쓰는지 한눈에 보이게.</summary>
        private void SyncLuaMode()
        {
            bool grf = _rbGrf.Checked;
            _txtGrf.Enabled = grf;
            // itemInfo 는 어느 모드에서든 직접 골라야 한다 (GRF 에 없다)
            foreach (Control c in new Control[] { _lbPkg, _txtPkg, _bPkg, _lbProp, _txtProp, _bProp, _lbMove, _txtMove, _bMove })
                c.Enabled = !grf;
        }

        private static Button MakeBrowse(int x, int y)
        {
            var b = new Button { Text = "찾기...", Size = new Size(110, 27), Location = new Point(x, y) };
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            return b;
        }

        private void PickFolder(TextBox target, string desc)
        {
            using var d = new FolderBrowserDialog { Description = desc, ShowNewFolderButton = false };
            if (Directory.Exists(target.Text)) d.SelectedPath = target.Text;
            if (d.ShowDialog(this) == DialogResult.OK) target.Text = d.SelectedPath;
        }

        private void PickFile(TextBox target, string title, string filter)
        {
            using var d = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
            if (File.Exists(target.Text)) d.InitialDirectory = Path.GetDirectoryName(target.Text);
            if (d.ShowDialog(this) == DialogResult.OK) target.Text = d.FileName;
        }

        /// <summary>rAthena 폴더를 고르면 하위 경로가 제대로 있는지 즉시 확인해서 보여준다.</summary>
        private void Detect()
        {
            string root = _txtRoot.Text.Trim();
            if (root.Length == 0) { _lblDetect.Text = "rAthena 폴더를 선택하세요."; _lblDetect.ForeColor = Color.DimGray; return; }

            string? err = Generator.Validate(root);
            if (err != null) { _lblDetect.Text = "✕ " + err; _lblDetect.ForeColor = Color.Firebrick; return; }

            bool npc = File.Exists(Path.Combine(root, "npc", "re", "merchants", "malangdo_costume.txt"));
            bool src = File.Exists(Path.Combine(root, "src", "map", "itemdb.hpp"))
                    && File.Exists(Path.Combine(root, "src", "map", "script_constants.hpp"));

            _lblDetect.Text = $"✓ db/re 확인   {(src ? "✓" : "✕")} src/map   {(npc ? "✓" : "✕")} npc/re/merchants/malangdo_costume.txt";
            _lblDetect.ForeColor = (src && npc) ? Color.SeaGreen : Color.DarkGoldenrod;
        }

        private async void Run(bool dryRun)
        {
            _log.Clear();

            string root = _txtRoot.Text.Trim();
            string? err = Generator.Validate(root);
            if (err != null) { MessageBox.Show(this, err, "경로 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (!File.Exists(_txtLua.Text.Trim()))
            {
                MessageBox.Show(this, "itemInfo 파일을 찾을 수 없습니다. 클라이언트 System 폴더의 itemInfo_true.lub 을 지정하세요.",
                    "경로 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_rbGrf.Checked && !File.Exists(_txtGrf.Text.Trim()) && !Directory.Exists(_txtGrf.Text.Trim()))
            {
                MessageBox.Show(this, "GRF / GPF 파일을 찾을 수 없습니다.", "경로 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!dryRun)
            {
                var r = MessageBox.Show(this,
                    "rAthena 의 db / src / npc 파일을 실제로 수정합니다.\n" +
                    (_cbBackup.Checked ? "(.bak 백업을 만든 뒤 진행합니다)\n\n" : "(백업 없이 진행합니다)\n\n") +
                    "계속할까요?",
                    "적용 확인", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                if (r != DialogResult.OK) return;
            }

            var opt = new GenOptions
            {
                RathenaRoot = root,
                LuaPath = _txtLua.Text.Trim(),
                PackagePath = _txtPkg.Text.Trim(),
                GrfPath = _rbGrf.Checked ? _txtGrf.Text.Trim() : "",
                MoveInfoPath = _rbGrf.Checked ? "" : _txtMove.Text.Trim(),
                EquipPropPath = _txtProp.Text.Trim(),
                DoStones = _cbStones.Checked,
                DoBoxes = _cbBoxes.Checked,
                DoSrc = _cbSrc.Checked,
                DoNpc = _cbNpc.Checked,
                DoCostumeEquip = _cbEquip.Checked,
                DoCombos = _cbCombos.Checked,
                PreserveScripts = _cbPreserve.Checked,
                Backup = _cbBackup.Checked,
                DryRun = dryRun,
            };
            SaveConfig();

            SetBusy(true, dryRun ? "미리보기 실행 중..." : "적용 중...");
            var sb = new StringBuilder();
            GenResult result = await Task.Run(() =>
            {
                var g = new Generator(opt, line => { });
                return g.Run();
            });

            foreach (string line in result.Log) sb.AppendLine(line);
            if (result.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("──────── 경고 요약 (" + result.Warnings.Count + "건) ────────");
                foreach (string w in result.Warnings) sb.AppendLine("  " + w);
            }
            _log.Text = sb.ToString();
            _log.SelectionStart = 0;
            _log.ScrollToCaret();

            SetBusy(false, result.Failed
                ? "실패 — 로그를 확인하세요."
                : dryRun ? "미리보기 완료. 문제 없으면 [적용] 을 누르세요."
                         : $"적용 완료 (경고 {result.Warnings.Count}건). 서버를 다시 컴파일하세요.");
        }

        private void SetBusy(bool busy, string status)
        {
            _btnApply.Enabled = _btnPreview.Enabled = !busy;
            _bar.MarqueeAnimationSpeed = busy ? 30 : 0;
            _status.Text = status;
            _status.ForeColor = busy ? Color.DimGray : Color.Black;
        }

        // ── 설정 저장 ───────────────────────────────────────────────────────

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
                    case "lua": _txtLua.Text = v; break;
                    case "pkg": _txtPkg.Text = v; break;
                    case "prop": _txtProp.Text = v; break;
                    case "grf": _txtGrf.Text = v; break;
                    case "move": _txtMove.Text = v; break;
                    case "grfmode": _rbGrf.Checked = v == "1"; _rbFiles.Checked = v != "1"; break;
                    case "stones": _cbStones.Checked = v == "1"; break;
                    case "boxes": _cbBoxes.Checked = v == "1"; break;
                    case "src": _cbSrc.Checked = v == "1"; break;
                    case "npc": _cbNpc.Checked = v == "1"; break;
                    case "equip": _cbEquip.Checked = v == "1"; break;
                    case "combos": _cbCombos.Checked = v == "1"; break;
                    case "preserve": _cbPreserve.Checked = v == "1"; break;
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
                sb.AppendLine("lua=" + _txtLua.Text.Trim());
                sb.AppendLine("pkg=" + _txtPkg.Text.Trim());
                sb.AppendLine("prop=" + _txtProp.Text.Trim());
                sb.AppendLine("grf=" + _txtGrf.Text.Trim());
                sb.AppendLine("move=" + _txtMove.Text.Trim());
                sb.AppendLine("grfmode=" + (_rbGrf.Checked ? 1 : 0));
                sb.AppendLine("stones=" + (_cbStones.Checked ? 1 : 0));
                sb.AppendLine("boxes=" + (_cbBoxes.Checked ? 1 : 0));
                sb.AppendLine("src=" + (_cbSrc.Checked ? 1 : 0));
                sb.AppendLine("npc=" + (_cbNpc.Checked ? 1 : 0));
                sb.AppendLine("equip=" + (_cbEquip.Checked ? 1 : 0));
                sb.AppendLine("combos=" + (_cbCombos.Checked ? 1 : 0));
                sb.AppendLine("preserve=" + (_cbPreserve.Checked ? 1 : 0));
                sb.AppendLine("backup=" + (_cbBackup.Checked ? 1 : 0));
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { /* 설정 저장 실패는 무시 */ }
        }
    }
}
