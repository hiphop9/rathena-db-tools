using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LaphineDbGenerator
{
    public partial class Form1 : Form
    {
        private TextBox     txtSrc      = null!;
        private TextBox     txtDbDir    = null!;
        private TextBox     txtOutput   = null!;
        private Button      btnSrcGrf   = null!;
        private Button      btnSrcDir   = null!;
        private Button      btnDbBrowse = null!;
        private Button      btnGenerate = null!;
        private Button      btnLang     = null!;
        private CheckBox    chkComments = null!;
        private Label       lblStatus   = null!;
        private ProgressBar progressBar = null!;
        private GroupBox    grpSrc      = null!;
        private GroupBox    grpDb       = null!;
        private GroupBox    grpLog      = null!;

        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LaphineDbGenerator.cfg");

        private bool _isKorean = true;

        // 찾을 루아 파일 (대소문자 무시)
        private static readonly string[] UpgradeNames   = { "lapineupgradebox.lub" };
        private static readonly string[] SynthesisNames = { "lapineddukddakbox.lub" };

        private string T(string key) => _isKorean ? _ko[key] : _en[key];

        private static readonly Dictionary<string, string> _ko = new Dictionary<string, string>
        {
            ["title"]       = "Laphine DB Generator (GRF)",
            ["grpSrc"]      = "클라이언트 소스 - GRF 파일 또는 폴더 (lapineupgradebox.lub / lapineddukddakbox.lub 자동 탐색)",
            ["grpDb"]       = "rathena db 폴더 (item_db 조회 + laphine_*.yml 출력)",
            ["grpLog"]      = "진행 로그",
            ["btnGrf"]      = "📦 GRF",
            ["btnDir"]      = "📂 폴더",
            ["btnBrowse"]   = "📂 찾기",
            ["btnGenerate"] = "YML 파일 생성  ( laphine_upgrade.yml  /  laphine_synthesis.yml )",
            ["chkComments"] = "lub 의 한글 아이템 설명을 주석으로 함께 넣기",
            ["ready"]       = "GRF 또는 폴더와 db 폴더를 선택한 뒤 버튼을 누르세요.",
            ["busy"]        = "처리 중...",
            ["done"]        = "생성 완료!  db 폴더를 확인하세요.",
            ["error"]       = "오류 발생! 로그를 확인하세요.",
            ["dlgGrf"]      = "GRF 파일 선택",
            ["dlgSrcDir"]   = "루아 파일이 들어 있는 폴더 (예: data\\luafiles514\\lua files\\datainfo)",
            ["dlgDb"]       = "rathena db 폴더",
            ["errSrc"]      = "클라이언트 소스 경로가 올바르지 않습니다.",
            ["errDb"]       = "db 폴더 경로가 올바르지 않습니다.",
            ["errPathT"]    = "경로 오류",
            ["errT"]        = "오류",
            ["logStart"]    = "=== Laphine DB Generator 시작 ===",
            ["logSrc"]      = "소스     : ",
            ["logDb"]       = "db 경로  : ",
            ["logOut"]      = "출력 경로: ",
            ["logOpen"]     = "소스 여는 중...",
            ["logGrfMode"]  = "  모드: GRF 컨테이너",
            ["logDirMode"]  = "  모드: 폴더",
            ["logFind"]     = "루아 파일 탐색 중...",
            ["logFound"]    = "  찾음: ",
            ["logNotFound"] = "  [없음] ",
            ["logDecomp"]   = "  디컴파일 중... ",
            ["logParsed"]   = "  파싱 완료 - 박스 ",
            ["logItemDb"]   = "item_db 읽는 중...",
            ["logItemDbN"]  = "  아이템 수: ",
            ["logWrite"]    = "\nYML 생성 중...",
            ["logStatAct"]  = "    활성 항목      : ",
            ["logStatCmt"]  = "    주석 처리 항목 : ",
            ["logStatLine"] = "    주석 처리 줄   : ",
            ["logStatKeep"] = "    원문 보존      : ",
            ["logStatPh"]   = "    aegis_NNN 이름 : ",
            ["logWarnHdr"]  = "\n[주석 처리 목록]",
            ["logFinish"]   = "\n=== 완료! ===",
            ["logBackup"]   = "  (기존 파일은 .bak 으로 백업됨)",
            ["unit"]        = "개",
        };

        private static readonly Dictionary<string, string> _en = new Dictionary<string, string>
        {
            ["title"]       = "Laphine DB Generator (GRF)",
            ["grpSrc"]      = "Client source - GRF file or folder (auto-finds lapineupgradebox.lub / lapineddukddakbox.lub)",
            ["grpDb"]       = "rathena db folder (item_db lookup + laphine_*.yml output)",
            ["grpLog"]      = "Progress Log",
            ["btnGrf"]      = "📦 GRF",
            ["btnDir"]      = "📂 Folder",
            ["btnBrowse"]   = "📂 Browse",
            ["btnGenerate"] = "Generate YML  ( laphine_upgrade.yml  /  laphine_synthesis.yml )",
            ["chkComments"] = "Include the lub's Korean item descriptions as comments",
            ["ready"]       = "Select a GRF/folder and the db folder, then click the button.",
            ["busy"]        = "Processing...",
            ["done"]        = "Done!  Check the db folder.",
            ["error"]       = "Error occurred! Check the log.",
            ["dlgGrf"]      = "Select GRF file",
            ["dlgSrcDir"]   = "Folder containing the lua files (e.g. data\\luafiles514\\lua files\\datainfo)",
            ["dlgDb"]       = "rathena db folder",
            ["errSrc"]      = "Client source path is invalid.",
            ["errDb"]       = "db folder path is invalid.",
            ["errPathT"]    = "Path Error",
            ["errT"]        = "Error",
            ["logStart"]    = "=== Laphine DB Generator Start ===",
            ["logSrc"]      = "Source   : ",
            ["logDb"]       = "db path  : ",
            ["logOut"]      = "Output   : ",
            ["logOpen"]     = "Opening source...",
            ["logGrfMode"]  = "  Mode: GRF container",
            ["logDirMode"]  = "  Mode: folder",
            ["logFind"]     = "Searching lua files...",
            ["logFound"]    = "  Found: ",
            ["logNotFound"] = "  [Missing] ",
            ["logDecomp"]   = "  Decompiling... ",
            ["logParsed"]   = "  Parsed - boxes ",
            ["logItemDb"]   = "Loading item_db...",
            ["logItemDbN"]  = "  Items: ",
            ["logWrite"]    = "\nWriting YML...",
            ["logStatAct"]  = "    Active entries   : ",
            ["logStatCmt"]  = "    Commented entries: ",
            ["logStatLine"] = "    Commented lines  : ",
            ["logStatKeep"] = "    Preserved        : ",
            ["logStatPh"]   = "    aegis_NNN names  : ",
            ["logWarnHdr"]  = "\n[Commented out]",
            ["logFinish"]   = "\n=== Complete! ===",
            ["logBackup"]   = "  (existing files backed up as .bak)",
            ["unit"]        = "",
        };

        public Form1()
        {
            InitializeComponent();
            SetupLayout();
            LoadConfig();
        }

        private void SetupLayout()
        {
            this.Text          = "Laphine DB Generator (GRF)";
            this.Size          = new Size(760, 580);
            this.MinimumSize   = new Size(620, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font          = new Font("Segoe UI", 9f);

            btnLang = new Button
            {
                Text      = "EN",
                Left      = 700, Top = 10, Width = 40, Height = 24,
                Anchor    = AnchorStyles.Top | AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                Font      = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            };
            btnLang.Click += (s, e) => { _isKorean = !_isKorean; SaveConfig(); ApplyLanguage(); };

            // ── 소스 (GRF 또는 폴더) ────────────────────────────────────
            grpSrc = new GroupBox
            {
                Left   = 12, Top = 10, Width = 682, Height = 62,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtSrc = new TextBox
            {
                Left   = 10, Top = 24, Width = 496, Height = 24,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            btnSrcGrf = new Button { Left = 512, Top = 22, Width = 80, Height = 26, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnSrcGrf.Click += (s, e) => BrowseGrf();
            btnSrcDir = new Button { Left = 596, Top = 22, Width = 80, Height = 26, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnSrcDir.Click += (s, e) => BrowseFolder(txtSrc, T("dlgSrcDir"));
            grpSrc.Controls.AddRange(new Control[] { txtSrc, btnSrcGrf, btnSrcDir });

            // ── db 폴더 ──────────────────────────────────────────────────
            grpDb = new GroupBox
            {
                Left   = 12, Top = 80, Width = 682, Height = 62,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtDbDir = new TextBox
            {
                Left   = 10, Top = 24, Width = 580, Height = 24,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            btnDbBrowse = new Button { Left = 596, Top = 22, Width = 80, Height = 26, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnDbBrowse.Click += (s, e) => BrowseFolder(txtDbDir, T("dlgDb"));
            grpDb.Controls.AddRange(new Control[] { txtDbDir, btnDbBrowse });

            // ── 옵션 ─────────────────────────────────────────────────────
            chkComments = new CheckBox
            {
                Left = 16, Top = 150, Width = 500, Height = 22,
                Checked = true,
                Anchor  = AnchorStyles.Top | AnchorStyles.Left,
            };
            chkComments.CheckedChanged += (s, e) => SaveConfig();

            btnGenerate = new Button
            {
                Left      = 12, Top = 176, Width = 728, Height = 40,
                Anchor    = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(0, 120, 215),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font      = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            };
            btnGenerate.FlatAppearance.BorderSize = 0;
            btnGenerate.Click += BtnGenerate_Click;

            progressBar = new ProgressBar
            {
                Left    = 12, Top = 222, Width = 728, Height = 10,
                Anchor  = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Style   = ProgressBarStyle.Marquee,
                Visible = false,
            };

            lblStatus = new Label
            {
                Left      = 12, Top = 238, Width = 728, Height = 20,
                Anchor    = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.DimGray,
            };

            grpLog = new GroupBox
            {
                Left   = 12, Top = 262, Width = 728, Height = 268,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtOutput = new TextBox
            {
                Left       = 8, Top = 18, Width = 708, Height = 240,
                Multiline  = true,
                ScrollBars = ScrollBars.Both,
                WordWrap   = false,
                ReadOnly   = true,
                BackColor  = Color.FromArgb(20, 20, 20),
                ForeColor  = Color.LightGreen,
                Font       = new Font("Consolas", 9f),
                Anchor     = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            grpLog.Controls.Add(txtOutput);

            this.Controls.AddRange(new Control[]
            {
                btnLang, grpSrc, grpDb, chkComments, btnGenerate, progressBar, lblStatus, grpLog
            });

            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            btnLang.Text        = _isKorean ? "EN" : "한";
            grpSrc.Text         = T("grpSrc");
            grpDb.Text          = T("grpDb");
            grpLog.Text         = T("grpLog");
            btnSrcGrf.Text      = T("btnGrf");
            btnSrcDir.Text      = T("btnDir");
            btnDbBrowse.Text    = T("btnBrowse");
            btnGenerate.Text    = T("btnGenerate");
            chkComments.Text    = T("chkComments");
            lblStatus.Text      = T("ready");
            lblStatus.ForeColor = Color.DimGray;
        }

        // ── 설정 ─────────────────────────────────────────────────────────
        private void LoadConfig()
        {
            if (!File.Exists(ConfigPath)) return;
            var lines = File.ReadAllLines(ConfigPath);
            if (lines.Length > 0) txtSrc.Text      = lines[0];
            if (lines.Length > 1) txtDbDir.Text    = lines[1];
            if (lines.Length > 2) _isKorean        = lines[2] != "EN";
            if (lines.Length > 3) chkComments.Checked = lines[3] != "0";
            ApplyLanguage();
        }

        private void SaveConfig()
        {
            try
            {
                File.WriteAllLines(ConfigPath, new[]
                {
                    txtSrc.Text,
                    txtDbDir.Text,
                    _isKorean ? "KO" : "EN",
                    chkComments.Checked ? "1" : "0",
                });
            }
            catch { /* ignore */ }
        }

        private void BrowseGrf()
        {
            using var dlg = new OpenFileDialog
            {
                Title  = T("dlgGrf"),
                Filter = "GRF / Container (*.grf;*.gpf;*.thor)|*.grf;*.gpf;*.thor|All Files (*.*)|*.*",
            };
            try
            {
                if (File.Exists(txtSrc.Text))
                    dlg.InitialDirectory = Path.GetDirectoryName(txtSrc.Text);
                else if (Directory.Exists(txtSrc.Text))
                    dlg.InitialDirectory = txtSrc.Text;
            }
            catch { /* ignore */ }

            if (dlg.ShowDialog() == DialogResult.OK)
            {
                txtSrc.Text = dlg.FileName;
                SaveConfig();
            }
        }

        private void BrowseFolder(TextBox target, string desc)
        {
            using var dlg = new FolderBrowserDialog { Description = desc };
            try
            {
                if (Directory.Exists(target.Text)) dlg.SelectedPath = target.Text;
                else if (File.Exists(target.Text)) dlg.SelectedPath = Path.GetDirectoryName(target.Text);
            }
            catch { /* ignore */ }

            if (dlg.ShowDialog() == DialogResult.OK)
            {
                target.Text = dlg.SelectedPath;
                SaveConfig();
            }
        }

        // ── 생성 ─────────────────────────────────────────────────────────
        private async void BtnGenerate_Click(object sender, EventArgs e)
        {
            string src   = txtSrc.Text.Trim().Trim('"');
            string dbDir = txtDbDir.Text.Trim().Trim('"');

            if (!File.Exists(src) && !Directory.Exists(src))
            { MessageBox.Show(T("errSrc"), T("errPathT"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (!Directory.Exists(dbDir))
            { MessageBox.Show(T("errDb"), T("errPathT"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            SaveConfig();
            SetBusy(true);
            txtOutput.Clear();

            bool comments = chkComments.Checked;
            string outDir = ItemDb.ResolveOutputDir(dbDir);

            Log(T("logStart"));
            Log(T("logSrc") + src);
            Log(T("logDb")  + dbDir);
            Log(T("logOut") + outDir);
            Log("");

            try
            {
                bool korean = _isKorean;
                await Task.Run(() => Generate(src, dbDir, outDir, comments, korean));
                lblStatus.ForeColor = Color.DarkGreen;
                lblStatus.Text      = T("done");
            }
            catch (Exception ex)
            {
                Log("\n[Error] " + ex.Message);
                Log(ex.StackTrace ?? "");
                lblStatus.ForeColor = Color.Red;
                lblStatus.Text      = T("error");
                MessageBox.Show(ex.Message, T("errT"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void Generate(string src, string dbDir, string outDir, bool comments, bool korean)
        {
            Log(T("logOpen"));
            using var source = LubSource.Open(src);
            Log(source.IsGrf ? T("logGrfMode") : T("logDirMode"));

            Log(T("logFind"));

            byte[]? upgradeData   = source.ReadAny(UpgradeNames,   out string? upPath, out _);
            byte[]? synthesisData = source.ReadAny(SynthesisNames, out string? syPath, out _);

            if (upgradeData != null) Log(T("logFound") + upPath + $"  ({upgradeData.Length:N0} bytes)");
            else                     Log(T("logNotFound") + UpgradeNames[0]);

            if (synthesisData != null) Log(T("logFound") + syPath + $"  ({synthesisData.Length:N0} bytes)");
            else                       Log(T("logNotFound") + SynthesisNames[0]);

            if (upgradeData == null && synthesisData == null)
            {
                var found = source.Search("lapine");
                Log("");
                Log("이 소스에서 찾은 lapine 관련 lub:");
                if (found.Count == 0) Log("  (없음)");
                foreach (var f in found) Log("  " + f);
                throw new Exception(
                    "lapineupgradebox.lub / lapineddukddakbox.lub 를 찾지 못했습니다.\n" +
                    "다른 GRF 를 고르거나, 추출된 폴더를 선택하세요.");
            }

            List<UpgradeBox>   upgrades  = new();
            List<SynthesisBox> synthesis = new();

            if (upgradeData != null)
            {
                Log(T("logDecomp") + Path.GetFileName(upPath));
                string lua = LaphineParser.ToLuaSource(upgradeData);
                upgrades   = LaphineParser.ParseUpgrade(lua);
                Log(T("logParsed") + upgrades.Count + T("unit"));
            }

            if (synthesisData != null)
            {
                Log(T("logDecomp") + Path.GetFileName(syPath));
                string lua = LaphineParser.ToLuaSource(synthesisData);
                synthesis  = LaphineParser.ParseSynthesis(lua);
                Log(T("logParsed") + synthesis.Count + T("unit"));
            }

            Log("");
            Log(T("logItemDb"));
            var items = new ItemDb();
            items.Load(dbDir);
            foreach (var f in items.ScannedFiles) Log("  " + f);
            Log(T("logItemDbN") + items.IdToAegis.Count + T("unit"));

            if (items.IdToAegis.Count == 0)
                throw new Exception("item_db*.yml 을 찾지 못했습니다. rathena 의 db 폴더를 선택했는지 확인하세요.");

            Log(T("logWrite"));

            var allWarnings = new List<string>();

            if (upgrades.Count > 0)
            {
                string path = Path.Combine(outDir, "laphine_upgrade.yml");
                LogStats("laphine_upgrade.yml",
                         YamlWriter.WriteUpgrade(path, upgrades, items, comments, korean), allWarnings);
            }

            if (synthesis.Count > 0)
            {
                string path = Path.Combine(outDir, "laphine_synthesis.yml");
                LogStats("laphine_synthesis.yml",
                         YamlWriter.WriteSynthesis(path, synthesis, items, comments, korean), allWarnings);
            }

            if (allWarnings.Count > 0)
            {
                Log(T("logWarnHdr") + $" ({allWarnings.Count})");
                foreach (var w in allWarnings) Log("  " + w);
            }

            Log(T("logFinish"));
            Log(T("logBackup"));
        }

        private void LogStats(string fileName, WriteStats stats, List<string> warnings)
        {
            Log("  " + fileName);
            Log(T("logStatAct")  + stats.Active           + T("unit"));
            Log(T("logStatCmt")  + stats.CommentedEntries + T("unit"));
            Log(T("logStatLine") + stats.CommentedLines   + T("unit"));
            Log(T("logStatKeep") + stats.PreservedOnly    + T("unit"));
            Log(T("logStatPh")   + stats.PlaceholderNames + T("unit"));
            warnings.AddRange(stats.Warnings);
        }

        private void SetBusy(bool busy)
        {
            btnGenerate.Enabled = !busy;
            btnSrcGrf.Enabled   = !busy;
            btnSrcDir.Enabled   = !busy;
            btnDbBrowse.Enabled = !busy;
            btnLang.Enabled     = !busy;
            progressBar.Visible = busy;
            if (busy)
            {
                lblStatus.ForeColor = Color.DimGray;
                lblStatus.Text      = T("busy");
            }
        }

        private void Log(string msg)
        {
            if (InvokeRequired) { Invoke((Action)(() => Log(msg))); return; }
            txtOutput.AppendText(msg + "\r\n");
            txtOutput.SelectionStart = txtOutput.TextLength;
            txtOutput.ScrollToCaret();
        }
    }
}
