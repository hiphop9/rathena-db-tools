using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RuneDbGenerator
{
    public partial class Form1 : Form
    {
        private TextBox     txtLuaDir    = null!;
        private TextBox     txtDbDir     = null!;
        private TextBox     txtOutput    = null!;
        private Button      btnLuaBrowse = null!;
        private Button      btnDbBrowse  = null!;
        private Button      btnGenerate  = null!;
        private Button      btnLang      = null!;
        private Label       lblStatus    = null!;
        private ProgressBar progressBar  = null!;
        private GroupBox    grpLua       = null!;
        private GroupBox    grpDb        = null!;
        private GroupBox    grpLog       = null!;

        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RuneDbGenerator.cfg");

        private bool _isKorean = true;

        // ── 문자열 리소스 ────────────────────────────────────────────────
        private string T(string key) => _isKorean ? _ko[key] : _en[key];

        private static readonly Dictionary<string, string> _ko = new Dictionary<string, string>
        {
            ["title"]          = "Rune DB Generator",
            ["grpLua"]         = "루아 파일 경로 (run/ 폴더 선택  ← runesystemid.lub 등 포함)",
            ["grpDb"]          = "DB 폴더 경로 (db/ 선택  ← re/item_db*.yml 포함, 출력도 여기에 저장됨)",
            ["grpLog"]         = "진행 로그",
            ["btnBrowse"]      = "📂 찾기",
            ["btnGenerate"]    = "YML 파일 생성  ( rune_db.yml  /  runebook_db.yml  /  runedecomposition_db.yml )",
            ["statusReady"]    = "경로를 선택한 뒤 버튼을 누르세요.",
            ["statusBusy"]     = "처리 중...",
            ["statusDone"]     = "생성 완료!  DB 폴더를 확인하세요.",
            ["statusError"]    = "오류 발생! 로그를 확인하세요.",
            ["dlgLua"]         = "루아 파일이 있는 폴더 (run/)",
            ["dlgDb"]          = "DB 폴더 (db/)",
            ["errLuaPath"]     = "루아 폴더 경로가 올바르지 않습니다.",
            ["errDbPath"]      = "DB 폴더 경로가 올바르지 않습니다.",
            ["errPathTitle"]   = "경로 오류",
            ["errMissingFile"] = "필수 루아 파일이 없습니다:\n",
            ["errFileTitle"]   = "파일 없음",
            ["errTitle"]       = "오류",
            ["logStart"]       = "=== Rune DB Generator 시작 ===",
            ["logLuaDir"]      = "루아 경로 : ",
            ["logDbDir"]       = "DB 경로   : ",
            ["logDecompNote"]  = "(컴파일된 .lub 파일은 GRF 라이브러리로 자동 디컴파일됩니다)",
            ["logExtract"]     = "\n기존 rune_db.yml 에서 Scripts 보존 중...",
            ["logExtracted"]   = "  보존된 세트 수: ",
            ["logWriting"]     = "\n파일 생성 중...",
            ["logDone"]        = "  [완료] ",
            ["logKept"]        = "  [유지] ",
            ["logCreated"]     = "  [생성] ",
            ["logFinish"]      = "=== 완료! ===",
            ["logTotal"]       = "  세트 총합     : ",
            ["logApplied"]     = "  Scripts 적용  : ",
            ["logMissing"]     = "  [주의] Scripts 없는 세트 ",
            ["logMissingSuf"]  = "개:",
            ["logSavedAt"]     = "\n저장 위치: ",
            ["unit"]           = "개",
        };

        private static readonly Dictionary<string, string> _en = new Dictionary<string, string>
        {
            ["title"]          = "Rune DB Generator",
            ["grpLua"]         = "Lua file path (select run/ folder  ← contains runesystemid.lub etc.)",
            ["grpDb"]          = "DB folder path (select db/  ← contains re/item_db*.yml, output saved here)",
            ["grpLog"]         = "Progress Log",
            ["btnBrowse"]      = "📂 Browse",
            ["btnGenerate"]    = "Generate YML  ( rune_db.yml  /  runebook_db.yml  /  runedecomposition_db.yml )",
            ["statusReady"]    = "Select paths and click the button.",
            ["statusBusy"]     = "Processing...",
            ["statusDone"]     = "Done!  Check the DB folder.",
            ["statusError"]    = "Error occurred! Check the log.",
            ["dlgLua"]         = "Folder containing Lua files (run/)",
            ["dlgDb"]          = "DB folder (db/)",
            ["errLuaPath"]     = "Lua folder path is invalid.",
            ["errDbPath"]      = "DB folder path is invalid.",
            ["errPathTitle"]   = "Path Error",
            ["errMissingFile"] = "Required Lua file not found:\n",
            ["errFileTitle"]   = "File Not Found",
            ["errTitle"]       = "Error",
            ["logStart"]       = "=== Rune DB Generator Start ===",
            ["logLuaDir"]      = "Lua path : ",
            ["logDbDir"]       = "DB path  : ",
            ["logDecompNote"]  = "(Compiled .lub files are auto-decompiled via GRF library)",
            ["logExtract"]     = "\nPreserving Scripts from existing rune_db.yml...",
            ["logExtracted"]   = "  Preserved sets: ",
            ["logWriting"]     = "\nGenerating files...",
            ["logDone"]        = "  [Done] ",
            ["logKept"]        = "  [Kept] ",
            ["logCreated"]     = "  [Created] ",
            ["logFinish"]      = "=== Complete! ===",
            ["logTotal"]       = "  Total sets    : ",
            ["logApplied"]     = "  Scripts applied: ",
            ["logMissing"]     = "  [Warning] Sets without Scripts: ",
            ["logMissingSuf"]  = "",
            ["logSavedAt"]     = "\nSaved to: ",
            ["unit"]           = "",
        };

        public Form1()
        {
            InitializeComponent();
            SetupLayout();
            LoadConfig();
        }

        private void SetupLayout()
        {
            this.Text          = "Rune DB Generator";
            this.Size          = new Size(700, 540);
            this.MinimumSize   = new Size(580, 480);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font          = new Font("Segoe UI", 9f);

            // ── 언어 전환 버튼 ───────────────────────────────────────────
            btnLang = new Button
            {
                Text      = "EN",
                Left      = 648, Top = 10, Width = 40, Height = 24,
                Anchor    = AnchorStyles.Top | AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                Font      = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            };
            btnLang.Click += (s, e) => { _isKorean = !_isKorean; SaveConfig(); ApplyLanguage(); };

            // ── 루아 경로 ────────────────────────────────────────────────
            grpLua = new GroupBox
            {
                Left   = 12, Top = 10, Width = 630, Height = 60,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtLuaDir = new TextBox
            {
                Left     = 10, Top = 22, Width = 530, Height = 24,
                Anchor   = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ReadOnly = true, Cursor = Cursors.Hand,
            };
            txtLuaDir.Click += (s, e) => BrowseFolder(txtLuaDir, T("dlgLua"));
            btnLuaBrowse = new Button { Left = 548, Top = 20, Width = 72, Height = 26, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnLuaBrowse.Click += (s, e) => BrowseFolder(txtLuaDir, T("dlgLua"));
            grpLua.Controls.AddRange(new Control[] { txtLuaDir, btnLuaBrowse });

            // ── DB 경로 ──────────────────────────────────────────────────
            grpDb = new GroupBox
            {
                Left   = 12, Top = 78, Width = 630, Height = 60,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtDbDir = new TextBox
            {
                Left     = 10, Top = 22, Width = 530, Height = 24,
                Anchor   = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ReadOnly = true, Cursor = Cursors.Hand,
            };
            txtDbDir.Click += (s, e) => BrowseFolder(txtDbDir, T("dlgDb"));
            btnDbBrowse = new Button { Left = 548, Top = 20, Width = 72, Height = 26, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnDbBrowse.Click += (s, e) => BrowseFolder(txtDbDir, T("dlgDb"));
            grpDb.Controls.AddRange(new Control[] { txtDbDir, btnDbBrowse });

            // ── 생성 버튼 ────────────────────────────────────────────────
            btnGenerate = new Button
            {
                Left      = 12, Top = 150, Width = 676, Height = 40,
                Anchor    = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(0, 120, 215),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font      = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            };
            btnGenerate.FlatAppearance.BorderSize = 0;
            btnGenerate.Click += BtnGenerate_Click;

            // ── 진행 바 ──────────────────────────────────────────────────
            progressBar = new ProgressBar
            {
                Left    = 12, Top = 197, Width = 676, Height = 10,
                Anchor  = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Style   = ProgressBarStyle.Marquee,
                Visible = false,
            };

            // ── 상태 레이블 ──────────────────────────────────────────────
            lblStatus = new Label
            {
                Left      = 12, Top = 213, Width = 676, Height = 20,
                Anchor    = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Color.DimGray,
            };

            // ── 로그 출력 ────────────────────────────────────────────────
            grpLog = new GroupBox
            {
                Left   = 12, Top = 236, Width = 676, Height = 255,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            txtOutput = new TextBox
            {
                Left       = 8, Top = 18, Width = 656, Height = 222,
                Multiline  = true,
                ScrollBars = ScrollBars.Vertical,
                ReadOnly   = true,
                BackColor  = Color.FromArgb(20, 20, 20),
                ForeColor  = Color.LightGreen,
                Font       = new Font("Consolas", 9f),
                Anchor     = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            grpLog.Controls.Add(txtOutput);

            this.Controls.AddRange(new Control[]
            {
                btnLang, grpLua, grpDb, btnGenerate, progressBar, lblStatus, grpLog
            });

            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            btnLang.Text         = _isKorean ? "EN" : "한";
            grpLua.Text          = T("grpLua");
            grpDb.Text           = T("grpDb");
            grpLog.Text          = T("grpLog");
            btnLuaBrowse.Text    = T("btnBrowse");
            btnDbBrowse.Text     = T("btnBrowse");
            btnGenerate.Text     = T("btnGenerate");
            lblStatus.Text       = T("statusReady");
            lblStatus.ForeColor  = Color.DimGray;
        }

        // ── 설정 저장/불러오기 (경로 + 언어) ─────────────────────────────
        private void LoadConfig()
        {
            if (!File.Exists(ConfigPath)) return;
            var lines = File.ReadAllLines(ConfigPath);
            if (lines.Length > 0) txtLuaDir.Text = lines[0];
            if (lines.Length > 1) txtDbDir.Text  = lines[1];
            if (lines.Length > 2) _isKorean      = lines[2] != "EN";
            ApplyLanguage();
        }

        private void SaveConfig()
        {
            File.WriteAllLines(ConfigPath, new[]
            {
                txtLuaDir.Text,
                txtDbDir.Text,
                _isKorean ? "KO" : "EN"
            });
        }

        // ── 폴더 탐색 ────────────────────────────────────────────────────
        private void BrowseFolder(TextBox target, string desc)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description  = desc,
                SelectedPath = target.Text,
            };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                target.Text = dlg.SelectedPath;
                SaveConfig();
            }
        }

        // ── 생성 버튼 클릭 ───────────────────────────────────────────────
        private async void BtnGenerate_Click(object sender, EventArgs e)
        {
            string luaDir = txtLuaDir.Text.Trim();
            string dbDir  = txtDbDir.Text.Trim();

            if (!Directory.Exists(luaDir))
            { MessageBox.Show(T("errLuaPath"), T("errPathTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (!Directory.Exists(dbDir))
            { MessageBox.Show(T("errDbPath"), T("errPathTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            var needed = new[] { "runesystemid.lub", "runeset_info.lub", "runeset_reward.lub", "runeSystem_table.lub", "rune_info.lub" };
            foreach (var f in needed)
            {
                if (!File.Exists(Path.Combine(luaDir, f)))
                {
                    MessageBox.Show(T("errMissingFile") + f, T("errFileTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            SetBusy(true);
            txtOutput.Clear();
            Log(T("logStart"));
            Log(T("logLuaDir") + luaDir);
            Log(T("logDbDir")  + dbDir);
            Log(T("logDecompNote"));
            Log("");

            try
            {
                await Task.Run(() =>
                {
                    var parser = new LuaParser();
                    parser.ParseAll(luaDir, dbDir, msg => Invoke((Action)(() => Log(msg))));

                    string runeDbPath   = Path.Combine(dbDir, "rune_db.yml");
                    string runebookPath = Path.Combine(dbDir, "runebook_db.yml");
                    string decompPath   = Path.Combine(dbDir, "runedecomposition_db.yml");

                    Invoke((Action)(() => Log(T("logExtract"))));
                    var scripts = YamlWriter.ExtractScripts(runeDbPath);
                    Invoke((Action)(() => Log(T("logExtracted") + scripts.Count + T("unit"))));

                    Invoke((Action)(() => Log(T("logWriting"))));

                    YamlWriter.WriteRuneDb(runeDbPath, parser, scripts);
                    Invoke((Action)(() => Log(T("logDone") + "rune_db.yml")));

                    YamlWriter.WriteRunebookDb(runebookPath, parser);
                    Invoke((Action)(() => Log(T("logDone") + "runebook_db.yml")));

                    bool existed = File.Exists(decompPath);
                    YamlWriter.WriteDecompositionDb(decompPath);
                    Invoke((Action)(() => Log((existed ? T("logKept") : T("logCreated")) + "runedecomposition_db.yml")));

                    int totalSets = 0;
                    foreach (var v in parser.SetInfo.Values) totalSets += v.Count;

                    var missingIds = new System.Collections.Generic.List<int>();
                    foreach (var tagSets in parser.SetInfo.Values)
                        foreach (int setId in tagSets.Keys)
                            if (!scripts.ContainsKey(setId) && !ScriptData.BuiltinScripts.ContainsKey(setId))
                                missingIds.Add(setId);

                    Invoke((Action)(() =>
                    {
                        Log("");
                        Log(T("logFinish"));
                        Log(T("logTotal")   + totalSets + T("unit"));
                        Log(T("logApplied") + (totalSets - missingIds.Count) + T("unit"));
                        if (missingIds.Count > 0)
                        {
                            Log(T("logMissing") + missingIds.Count + T("logMissingSuf"));
                            foreach (int id in missingIds)
                                Log("    - SetId " + id);
                        }
                        Log(T("logSavedAt") + dbDir);
                    }));
                });

                lblStatus.ForeColor = Color.DarkGreen;
                lblStatus.Text = T("statusDone");
            }
            catch (Exception ex)
            {
                Log("\n[Error] " + ex.Message);
                Log(ex.StackTrace ?? "");
                lblStatus.ForeColor = Color.Red;
                lblStatus.Text = T("statusError");
                MessageBox.Show(ex.Message, T("errTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            btnGenerate.Enabled  = !busy;
            btnLuaBrowse.Enabled = !busy;
            btnDbBrowse.Enabled  = !busy;
            btnLang.Enabled      = !busy;
            progressBar.Visible  = busy;
            if (busy)
            {
                lblStatus.ForeColor = Color.DimGray;
                lblStatus.Text = T("statusBusy");
            }
        }

        private void Log(string msg)
        {
            if (InvokeRequired) { Invoke((Action)(() => Log(msg))); return; }
            txtOutput.AppendText(msg + "\r\n");
        }
    }
}
