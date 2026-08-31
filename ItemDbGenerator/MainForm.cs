using System.Text;
using System.Drawing;
using System.Windows.Forms;

namespace ItemDbGenerator
{
    public sealed class MainForm : Form
    {
        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ItemDbGenerator.cfg");

        private readonly TextBox _txtRoot = new TextBox();
        private readonly TextBox _txtLua = new TextBox();
        private readonly ListBox _lstGrf = new ListBox();
        private Button _bGrfAdd = null!, _bGrfDel = null!, _bGrfUp = null!, _bGrfDown = null!;
        private readonly TextBox _txtProp = new TextBox();
        private readonly TextBox _txtName = new TextBox();
        private readonly TextBox _txtMove = new TextBox();
        private readonly TextBox _txtSlot = new TextBox();
        private readonly TextBox _txtPkg = new TextBox();
        private readonly Label _lbPkg = new Label();
        private Button _bPkg = null!;
        private readonly TextBox _txtMob = new TextBox();
        private readonly Label _lbMob = new Label();
        private Button _bMob = null!;
        private readonly TextBox _txtHatEf = new TextBox();
        private readonly Label _lbHatEf = new Label();
        private Button _bHatEf = null!;
        private readonly TextBox _txtSkill = new TextBox();
        private readonly Label _lbSkill = new Label();
        private Button _bSkill = null!;
        private readonly TextBox _txtLapU = new TextBox();
        private readonly Label _lbLapU = new Label();
        private Button _bLapU = null!;
        private readonly TextBox _txtLapS = new TextBox();
        private readonly Label _lbLapS = new Label();
        private Button _bLapS = null!;
        private readonly RadioButton _rbGrf = new RadioButton();
        private readonly RadioButton _rbFiles = new RadioButton();
        private readonly Label _lbProp = new Label(), _lbName = new Label(),
                               _lbMove = new Label(), _lbSlot = new Label();
        private Button _bProp = null!, _bName = null!, _bMove = null!, _bSlot = null!;
        private readonly CheckBox _cbCombos = new CheckBox();
        private readonly CheckBox _cbApi = new CheckBox();
        private readonly CheckBox _cbFixScripts = new CheckBox();
        private readonly TextBox _txtApiKey = new TextBox();
        private readonly CheckBox _cbNpcRa = new CheckBox();
        private readonly CheckBox _cbNpcSa = new CheckBox();
        private readonly CheckBox _cbRandOpt = new CheckBox();
        private readonly CheckBox _cbBuff = new CheckBox();
        private readonly CheckBox _cbCostumeEquip = new CheckBox();
        private readonly CheckBox _cbCostumeCombos = new CheckBox();
        private readonly CheckBox _cbStones = new CheckBox();
        private readonly CheckBox _cbBoxes = new CheckBox();
        private readonly CheckBox _cbSrc = new CheckBox();
        private readonly CheckBox _cbImport = new CheckBox();
        private readonly CheckBox _cbBackup = new CheckBox();
        private readonly CheckBox _cbLaphine = new CheckBox();
        private readonly CheckBox _cbRepair = new CheckBox();
        private readonly CheckBox _cbHatEf = new CheckBox();
        private readonly CheckBox _cbGnjoy = new CheckBox();
        private readonly CheckBox _cbReform = new CheckBox();
        private readonly CheckBox _cbSkill = new CheckBox();
        private readonly CheckBox _cbKorItem = new CheckBox();
        private readonly CheckBox _cbKorMob = new CheckBox();
        private readonly CheckBox _cbKorSkill = new CheckBox();
        private readonly Label _lblDetect = new Label();
        private readonly Button _btnPreview = new Button();
        private readonly Button _btnApply = new Button();
        private readonly TextBox _log = new TextBox();
        private readonly Label _status = new Label();
        private readonly ComboBox _cboLang = new ComboBox();

        /// <summary>
        /// 화면에 처음 찍힌 한글 문구. 언어를 바꿀 때 여기서 되짚어 번역한다.
        ///
        /// 컨트롤을 만들 때부터 Lang.T() 로 감싸지 않는 이유는, 그러면 한 번
        /// 정해진 문구를 되돌릴 방법이 없어서다. 영문으로 켜둔 뒤 한국어로
        /// 바꾸면 영문 문구를 키로 찾게 되어 아무것도 안 바뀐다.
        /// </summary>
        private readonly Dictionary<Control, string> _uiKo = new Dictionary<Control, string>();
        private bool _busyLang;

        public MainForm()
        {
            Text = "Item DB Generator  —  누락 아이템 일괄 추가";

            // 창 아이콘. exe 에 박아둔 것(ApplicationIcon)을 그대로 꺼내 쓴다.
            // 따로 리소스로 넣지 않으므로 아이콘 파일이 하나만 있으면 된다.
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Font = new Font("맑은 고딕", 9f);
            ClientSize = new Size(1480, 900);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1000, 560);

            // 설정은 왼쪽 고정폭(스크롤), 로그는 오른쪽 전체 높이.
            // 예전처럼 로그를 아래에 두면 화면이 짧을 때 통째로 잘린다.
            var left = new Panel
            {
                Dock = DockStyle.Left,
                Width = 916,
                AutoScroll = true,
                Padding = new Padding(0, 0, 6, 0),
            };

            int y = 12;

            var g1 = new GroupBox
            {
                Text = "① rAthena 폴더",
                Location = new Point(12, y),
                Size = new Size(876, 82),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _txtRoot.SetBounds(14, 26, 720, 25);
            _txtRoot.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtRoot.TextChanged += (s, e) => Detect();
            var b1 = MakeBrowse(742, 25);
            b1.Click += (s, e) => PickFolder(_txtRoot);
            _lblDetect.SetBounds(16, 55, 840, 18);
            _lblDetect.ForeColor = Color.DimGray;
            _lblDetect.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            g1.Controls.AddRange(new Control[] { _txtRoot, b1, _lblDetect });
            left.Controls.Add(g1);
            y += 92;

            var g2 = new GroupBox
            {
                Text = "② 클라이언트 자료",
                Location = new Point(12, y),
                Size = new Size(876, 555),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            g2.Controls.Add(new Label { Text = "itemInfo_true.lub", Location = new Point(16, 30), Size = new Size(210, 20) });
            _txtLua.SetBounds(232, 26, 502, 25);
            _txtLua.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            SetHint(_txtLua, @"클라이언트\System\itemInfo_true.lub");
            var bl = MakeBrowse(742, 25);
            bl.Click += (s, e) => PickFile(_txtLua, "itemInfo_true.lub  (클라이언트 System 폴더)",
                "itemInfo|itemInfo*.lua;itemInfo*.lub|lua/lub|*.lua;*.lub|모든 파일|*.*");

            _rbGrf.Text = "나머지 자료를 GRF / GPF 에서 자동으로 읽기";
            _rbGrf.SetBounds(16, 62, 380, 22);
            _rbGrf.Checked = true;
            _rbGrf.CheckedChanged += (s, e) => Sync();
            var lbOrder = new Label
            {
                Text = "위에 있는 것부터 찾습니다. 없으면 다음 GRF 로 넘어갑니다.",
                ForeColor = Color.DimGray
            };
            lbOrder.SetBounds(232, 84, 502, 16);

            _lstGrf.SetBounds(232, 102, 502, 82);
            _lstGrf.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lstGrf.SelectionMode = SelectionMode.MultiExtended;
            _lstGrf.HorizontalScrollbar = true;
            _lstGrf.AllowDrop = true;
            _lstGrf.DragEnter += (s, e) =>
                e.Effect = e.Data!.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            _lstGrf.DragDrop += (s, e) =>
            {
                foreach (string f in (string[])e.Data!.GetData(DataFormats.FileDrop)!)
                    if (!_lstGrf.Items.Contains(f)) _lstGrf.Items.Add(f);
            };

            _bGrfAdd = GrfBtn("추가...", 742, 101);
            _bGrfAdd.Click += (s, e) => AddGrf();
            _bGrfDel = GrfBtn("제거", 742, 129);
            _bGrfDel.Click += (s, e) =>
            {
                for (int i = _lstGrf.SelectedIndices.Count - 1; i >= 0; i--)
                    _lstGrf.Items.RemoveAt(_lstGrf.SelectedIndices[i]);
            };
            _bGrfUp = GrfBtn("▲ 위로", 742, 157);
            _bGrfUp.Click += (s, e) => MoveGrf(-1);
            _bGrfDown = GrfBtn("▼ 아래로", 742, 185);
            _bGrfDown.Click += (s, e) => MoveGrf(+1);

            g2.Controls.AddRange(new Control[] { lbOrder, _lstGrf, _bGrfAdd, _bGrfDel, _bGrfUp, _bGrfDown });

            _rbFiles.Text = "파일 직접 선택";
            // y=216 은 itemmoveinfov5.txt 행 자리다. 거기 두면 그 행에 가려서
            // 아예 안 보이고 눌리지도 않는다. GRF 목록(x=232~) 왼쪽 빈 자리로 뺀다.
            _rbFiles.SetBounds(16, 110, 200, 22);
            _rbFiles.CheckedChanged += (s, e) => Sync();

            Row(g2, _lbProp, "equipmentproperties.lub", _txtProp, ref _bProp, 220,
                @"data\luafiles514\lua files\equipmentproperties");
            Row(g2, _lbName, "itemdbnametbl.lub", _txtName, ref _bName, 253,
                @"data\luafiles514\lua files");
            Row(g2, _lbMove, "itemmoveinfov5.txt", _txtMove, ref _bMove, 286, "data");
            Row(g2, _lbSlot, "itemslotcounttable.txt", _txtSlot, ref _bSlot, 319, "data");
            Row(g2, _lbPkg, "packageitem.lub", _txtPkg, ref _bPkg, 352,
                @"data\luafiles514\lua files\probabilityinfo");
            Row(g2, _lbLapU, "lapineupgradebox.lub", _txtLapU, ref _bLapU, 385,
                @"data\luafiles514\lua files\datainfo");
            Row(g2, _lbLapS, "lapineddukddakbox.lub", _txtLapS, ref _bLapS, 418,
                @"data\luafiles514\lua files\datainfo");
            Row(g2, _lbMob, "navi_mob_krpri.lub", _txtMob, ref _bMob, 451,
                @"data\luafiles514\lua files
avigation");
            Row(g2, _lbSkill, "skilldescript.lub", _txtSkill, ref _bSkill, 484,
                @"data\luafiles514\lua files\skillinfoz");
            Row(g2, _lbHatEf, "hateffectids.lub", _txtHatEf, ref _bHatEf, 517,
                @"data\luafiles514\lua files\hateffectinfo");

            g2.Controls.AddRange(new Control[] { _txtLua, bl, _rbGrf, _rbFiles });
            left.Controls.Add(g2);
            y += 565;

            var g3 = new GroupBox
            {
                Text = "③ 생성 단계",
                Location = new Point(12, y),
                // 9단계(말랑도 NPC)를 rAthena / Santa 두 줄로 나누면서 또 늘었다.
                // 276 이면 마지막 줄이 잘린다.
                Size = new Size(876, 300),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            // 2열. 라벨이 길어서 3열로 두면 글자가 잘린다.
            const int cA = 16, cB = 450, cw = 428;
            Chk(g3, _cbRepair,        "0단계  기존 엔트리 교정 (이미 적용한 파일 복구)", cA,  24, cw, false);
            Chk(g3, _cbStones,        "1단계  의상 스톤 + 인챈트 카드",                cA,  48, cw, true);
            Chk(g3, _cbBoxes,         "1단계  스톤 상자 + 아이템그룹",                 cA,  72, cw, true);
            Chk(g3, _cbSrc,           "1단계  IG_ 상수 (src/map, 재컴파일 필요)",      cA,  96, cw, true);
            Chk(g3, _cbNpcRa,         "9단계  말랑도 NPC — rAthena 원본",              cA, 240, cw, false);
            Chk(g3, _cbNpcSa,         "9단계  말랑도 NPC — Santa (한글본)",             cA, 264, cw, false);
            Chk(g3, _cbCostumeEquip,  "1단계  의상 장비",                            cA, 120, cw, false);
            Chk(g3, _cbCostumeCombos, "1단계  의상 세트효과",                         cA, 144, cw, false);
            Chk(g3, _cbImport,        "2단계  나머지 누락 아이템 전체",                cA, 168, cw, true);
            Chk(g3, _cbCombos,        "2단계  세트효과 (item_combos.yml)",            cA, 192, cw, true);

            Chk(g3, _cbLaphine,       "3단계  라피네 상자 (laphine_*.yml)",           cB,  24, cw, false);
            Chk(g3, _cbGnjoy,         "6단계  라피네 보상 (gnjoy 공식 확률표)",         cB,  48, cw, false);
            Chk(g3, _cbKorItem,       "4단계  한글화  아이템 이름",                    cB,  72, cw, false);
            Chk(g3, _cbKorMob,        "4단계  한글화  몹 이름",                       cB,  96, cw, false);
            Chk(g3, _cbKorSkill,      "4단계  한글화  스킬 이름",                      cB, 120, cw, false);
            Chk(g3, _cbHatEf,         "5단계  모자효과 상수 (src/map, 재컴파일 필요)",   cB, 144, cw, false);
            Chk(g3, _cbReform,        "7단계  아이템 리폼/조율 (item_reform.yml)",      cB, 168, cw, false);
            Chk(g3, _cbSkill,         "8단계  없는 스킬 보충 (순정 rAthena 용)",         cA, 216, cw, false);
            Chk(g3, _cbRandOpt,        "10단계  랜덤옵션 그룹 (gnjoy 확률표)",          cB, 192, cw, false);
            Chk(g3, _cbBuff,           "11단계  소모품 버프 상태이상 (src/map, 재컴파일 필요)", cB, 216, cw, false);
            Chk(g3, _cbFixScripts,    "기존 Script 가 클라이언트와 다르면 교체",          cB, 240, cw, false);
            _cbBackup.Text = "저장 전 .bak 백업";
            _cbBackup.Checked = true;
            _cbBackup.SetBounds(cB, 216, cw, 22);
            g3.Controls.Add(_cbBackup);
            left.Controls.Add(g3);
            y += 310;

            var g4 = new GroupBox
            {
                Text = "④ divine-pride 보조조회 (선택) — lua 로 종류를 못 가린 아이템만 조회합니다",
                Location = new Point(12, y),
                Size = new Size(876, 82),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _cbApi.Text = "사용";
            _cbApi.SetBounds(16, 26, 70, 22);
            _cbApi.CheckedChanged += (s, e) => _txtApiKey.Enabled = _cbApi.Checked;
            _txtApiKey.SetBounds(90, 24, 644, 25);
            _txtApiKey.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtApiKey.Enabled = false;
            SetHint(_txtApiKey, Lang.T("divine-pride.net API 키"));
            g4.Controls.Add(new Label
            {
                Text = "받아온 정보는 divinepride_cache.txt 에 저장되어 다음 실행부터는 조회하지 않습니다.",
                Location = new Point(90, 52), Size = new Size(760, 18), ForeColor = Color.DimGray
            });
            g4.Controls.AddRange(new Control[] { _cbApi, _txtApiKey });
            left.Controls.Add(g4);
            y += 92;

            _btnPreview.Text = "미리보기 (저장 안 함)";
            _btnPreview.SetBounds(12, y, 260, 36);
            _btnPreview.Click += (s, e) => Run(true);
            _btnApply.Text = "적용 — 누락 아이템을 item_db 에 추가";
            _btnApply.SetBounds(280, y, 608, 36);
            _btnApply.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _btnApply.Click += (s, e) => Run(false);
            left.Controls.AddRange(new Control[] { _btnPreview, _btnApply });
            y += 46;

            var g5 = new GroupBox { Text = "진행 로그", Dock = DockStyle.Fill };
            _log.Multiline = true; _log.ScrollBars = ScrollBars.Both; _log.WordWrap = false;
            _log.ReadOnly = true; _log.BackColor = Color.White;
            _log.Font = new Font("Consolas", 9f);
            _log.Dock = DockStyle.Fill;
            _log.Margin = new Padding(0);
            g5.Padding = new Padding(8, 20, 8, 8);
            g5.Controls.Add(_log);

            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 12, 0) };
            right.Controls.Add(g5);

            // WinForms 는 나중에 넣은 컨트롤부터 Dock 을 적용한다.
            // 그래서 Fill 인 오른쪽을 먼저 넣어야 마지막에 남은 자리를 채운다.
            // (상태줄은 더 뒤에 넣어서 맨 아래 전체 폭을 먼저 가져간다)
            Controls.Add(right);
            Controls.Add(left);

            _status.Dock = DockStyle.Bottom;
            _status.Height = 22;
            _status.Padding = new Padding(14, 2, 0, 0);
            _status.ForeColor = Color.DimGray;
            _status.Text = "경로를 지정한 뒤 [미리보기] 로 먼저 확인하세요.";
            Controls.Add(_status);

            // 언어 막대. Dock 은 나중에 넣은 것부터 적용되므로 맨 마지막에
            // 넣어야 창 맨 위 전체 폭을 가져간다.
            var bar = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 5, 14, 0) };
            _cboLang.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboLang.Dock = DockStyle.Right;
            _cboLang.Width = 130;
            _cboLang.Items.AddRange(new object[] { "한국어", "English" });
            _cboLang.SelectedIndex = 0;
            _cboLang.SelectedIndexChanged += (s, e) =>
            {
                if (_busyLang) return;
                Lang.En = _cboLang.SelectedIndex == 1;
                ApplyLang();
                SaveConfig();
            };
            bar.Controls.Add(_cboLang);
            Controls.Add(bar);

            RegisterUiText(this);
            LoadConfig();
            ApplyLang();
            Sync();
            Detect();
        }

        /// <summary>
        /// 글자가 붙은 컨트롤을 훑어 한글 원문을 기억해둔다.
        ///
        /// 입력칸(TextBox)·목록(ListBox)·언어 콤보는 건드리지 않는다. 거기 든
        /// 건 문구가 아니라 사람이 넣은 경로다. 상태줄 두 개도 뺀다. 그건
        /// 실행 중에 계속 바뀌므로 처음 글자로 되돌리면 안 된다.
        /// </summary>
        private void RegisterUiText(Control c)
        {
            foreach (Control k in c.Controls)
            {
                if (k is TextBox || k is ListBox || k is ComboBox) continue;
                if (ReferenceEquals(k, _status) || ReferenceEquals(k, _lblDetect)) continue;
                if (k.Text.Length > 0 && !_uiKo.ContainsKey(k)) _uiKo[k] = k.Text;
                RegisterUiText(k);
            }
            if (ReferenceEquals(c, this) && Text.Length > 0 && !_uiKo.ContainsKey(this)) _uiKo[this] = Text;
        }

        private void ApplyLang()
        {
            _busyLang = true;
            _cboLang.SelectedIndex = Lang.En ? 1 : 0;
            _busyLang = false;

            foreach (var kv in _uiKo) kv.Key.Text = Lang.T(kv.Value);

            // 상태줄이 아직 첫 문구 그대로면 같이 바꾼다. 실행 결과가 찍혀
            // 있으면 그건 그대로 둔다.
            const string idle = "경로를 지정한 뒤 [미리보기] 로 먼저 확인하세요.";
            if (_status.Text == idle || _status.Text == Lang.T(idle)) _status.Text = Lang.T(idle);
            SetHint(_txtLua, Lang.T(@"클라이언트\System\itemInfo_true.lub"));
            SetHint(_txtApiKey, Lang.T("divine-pride.net API 키"));
            Detect();
        }

        /// <summary>
        /// 파일 한 줄. 어느 파일을 넣어야 하는지 알 수 있도록
        /// 라벨에 실제 파일명을, 입력칸에는 예상 경로를 흐린 글씨로 보여준다.
        /// </summary>
        private void Row(GroupBox g, Label lb, string fileName, TextBox tb, ref Button btn,
                         int top, string where)
        {
            lb.SetBounds(16, top + 4, 210, 20);
            lb.Text = fileName;
            tb.SetBounds(232, top, 502, 25);
            tb.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            SetHint(tb, where + "\\" + fileName);

            var b = MakeBrowse(742, top - 1);
            var target = tb;
            string filter = fileName.EndsWith(".txt")
                ? fileName + "|" + fileName + "|텍스트|*.txt|모든 파일|*.*"
                : fileName + "|" + fileName + "|lua/lub|*.lua;*.lub|모든 파일|*.*";
            b.Click += (s, e) => PickFile(target, fileName + "  (" + where + ")", filter);
            btn = b;
            g.Controls.AddRange(new Control[] { lb, tb, b });
        }

        /// <summary>입력칸이 비었을 때 보여줄 안내 문구 (Win32 EM_SETCUEBANNER).</summary>
        private static void SetHint(TextBox tb, string hint)
        {
            try { SendMessage(tb.Handle, 0x1501, (IntPtr)1, hint); } catch { }
            tb.HandleCreated += (s, e) => { try { SendMessage(tb.Handle, 0x1501, (IntPtr)1, hint); } catch { } };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private static void Chk(GroupBox g, CheckBox cb, string text, int x, int y, int w, bool on)
        {
            cb.Text = text; cb.Checked = on; cb.SetBounds(x, y, w, 22);
            g.Controls.Add(cb);
        }

        private static Button GrfBtn(string text, int x, int y)
        {
            var b = new Button { Text = text, Size = new Size(110, 26), Location = new Point(x, y) };
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            return b;
        }

        /// <summary>GRF 를 여러 개 한 번에 고른다. 고른 순서대로 목록 끝에 붙는다.</summary>
        private void AddGrf()
        {
            using (var d = new OpenFileDialog
            {
                Title = Lang.T("GRF / GPF  (여러 개 선택 가능)"),
                Filter = "GRF/GPF|*.grf;*.gpf;*.thor;*.rgz|" + Lang.T("모든 파일") + "|*.*",
                Multiselect = true
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in d.FileNames)
                    if (!_lstGrf.Items.Contains(f)) _lstGrf.Items.Add(f);
            }
        }

        /// <summary>선택한 항목을 위/아래로 옮긴다. 순서가 곧 탐색 우선순위다.</summary>
        private void MoveGrf(int delta)
        {
            var idx = _lstGrf.SelectedIndices.Cast<int>().ToList();
            if (idx.Count == 0) return;
            if (delta < 0) idx.Sort(); else idx.Sort((a, b) => b.CompareTo(a));
            if (idx[0] + delta < 0 || idx[0] + delta >= _lstGrf.Items.Count) return;

            foreach (int i in idx)
            {
                object item = _lstGrf.Items[i];
                _lstGrf.Items.RemoveAt(i);
                _lstGrf.Items.Insert(i + delta, item);
            }
            _lstGrf.ClearSelected();
            foreach (int i in idx) _lstGrf.SetSelected(i + delta, true);
        }

        /// <summary>목록의 GRF 경로들. 순서 그대로.</summary>
        private List<string> GrfList() =>
            _lstGrf.Items.Cast<object>().Select(o => o.ToString()!.Trim())
                   .Where(x => x.Length > 0).ToList();

        private static Button MakeBrowse(int x, int y)
        {
            var b = new Button { Text = "찾기...", Size = new Size(110, 27), Location = new Point(x, y) };
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            return b;
        }

        private void Sync()
        {
            bool grf = _rbGrf.Checked;
            foreach (Control c in new Control[] { _lstGrf, _bGrfAdd, _bGrfDel, _bGrfUp, _bGrfDown })
                c.Enabled = grf;
            foreach (Control c in new Control[] { _lbProp, _txtProp, _bProp, _lbName, _txtName, _bName,
                                                  _lbMove, _txtMove, _bMove, _lbSlot, _txtSlot, _bSlot,
                                                  _lbPkg, _txtPkg, _bPkg,
                                                  _lbLapU, _txtLapU, _bLapU,
                                                  _lbLapS, _txtLapS, _bLapS,
                                                  _lbMob, _txtMob, _bMob,
                                                  _lbSkill, _txtSkill, _bSkill,
                                                  _lbHatEf, _txtHatEf, _bHatEf })
                c.Enabled = !grf;
        }

        private void PickFolder(TextBox t)
        {
            using var d = new FolderBrowserDialog { Description = Lang.T("rAthena 최상위 폴더"), ShowNewFolderButton = false };
            if (Directory.Exists(t.Text)) d.SelectedPath = t.Text;
            if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.SelectedPath;
        }

        private void PickFile(TextBox t, string title, string filter)
        {
            filter = filter.Replace("모든 파일", Lang.T("모든 파일")).Replace("텍스트", Lang.T("텍스트"));
            using var d = new OpenFileDialog { Title = Lang.T(title), Filter = filter, CheckFileExists = true };
            if (File.Exists(t.Text)) d.InitialDirectory = Path.GetDirectoryName(t.Text);
            if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName;
        }

        private void Detect()
        {
            string root = _txtRoot.Text.Trim();
            if (root.Length == 0) { _lblDetect.Text = Lang.T("rAthena 폴더를 선택하세요."); _lblDetect.ForeColor = Color.DimGray; return; }
            string? err = ImportGenerator.Validate(root);
            if (err != null) { _lblDetect.Text = "✕ " + Lang.T(err); _lblDetect.ForeColor = Color.Firebrick; return; }
            _lblDetect.Text = Lang.T("✓ db/re 확인");
            _lblDetect.ForeColor = Color.SeaGreen;
        }

        private async void Run(bool dryRun)
        {
            _log.Clear();
            string? err = ImportGenerator.Validate(_txtRoot.Text.Trim());
            if (err != null) { MessageBox.Show(this, Lang.T(err), Lang.T("경로 오류"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (!File.Exists(_txtLua.Text.Trim()))
            { MessageBox.Show(this, Lang.T("itemInfo 파일을 찾을 수 없습니다."), Lang.T("경로 오류"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (_rbGrf.Checked && GrfList().Count == 0)
            { MessageBox.Show(this, Lang.T("GRF / GPF 를 찾을 수 없습니다."), Lang.T("경로 오류"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            if (!dryRun && MessageBox.Show(this,
                    Lang.T("item_db 파일들 끝에 누락 아이템을 추가합니다.\n기존 항목은 건드리지 않습니다.\n\n계속할까요?"),
                    Lang.T("적용 확인"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            bool grf = _rbGrf.Checked;
            var opt = new UnifiedOptions
            {
                RathenaRoot = _txtRoot.Text.Trim(),
                LuaPath = _txtLua.Text.Trim(),
                GrfPath = grf ? string.Join(";", GrfList()) : "",
                EquipPropPath = grf ? "" : _txtProp.Text.Trim(),
                NameTblPath = grf ? "" : _txtName.Text.Trim(),
                MoveInfoPath = grf ? "" : _txtMove.Text.Trim(),
                SlotCntPath = grf ? "" : _txtSlot.Text.Trim(),
                PackagePath = grf ? "" : _txtPkg.Text.Trim(),
                LaphineUpgradePath = grf ? "" : _txtLapU.Text.Trim(),
                LaphineSynthPath = grf ? "" : _txtLapS.Text.Trim(),
                MobNamePath = grf ? "" : _txtMob.Text.Trim(),
                SkillDescPath = grf ? "" : _txtSkill.Text.Trim(),

                DoStones = _cbStones.Checked,
                DoBoxes = _cbBoxes.Checked,
                DoSrc = _cbSrc.Checked,
                DoRandOpt = _cbRandOpt.Checked,
                DoBuffStatus = _cbBuff.Checked,
                DoNpcRathena = _cbNpcRa.Checked,
                DoNpcSanta = _cbNpcSa.Checked,
                DoCostumeEquip = _cbCostumeEquip.Checked,
                DoCostumeCombos = _cbCostumeCombos.Checked,

                DoImport = _cbImport.Checked,
                DoCombos = _cbCombos.Checked,

                DoRepair = _cbRepair.Checked,
                DoLaphine = _cbLaphine.Checked,
                DoHatEffect = _cbHatEf.Checked,
                DoGnjoy = _cbGnjoy.Checked,
                DoReform = _cbReform.Checked,
                DoSkill = _cbSkill.Checked,
                HatEffectPath = grf ? "" : _txtHatEf.Text.Trim(),
                DoKorItem = _cbKorItem.Checked,
                DoKorMob = _cbKorMob.Checked,
                DoKorSkill = _cbKorSkill.Checked,

                ApiKey = _cbApi.Checked ? _txtApiKey.Text.Trim() : "",
                // 키가 없어도 켠다. 캐시를 읽는 데는 키가 필요없다.
                // 끄면 이미 받아둔 캐시까지 못 써서 아이템이 무더기로
                // 주석 처리되고, 그걸 참조하는 그룹·리폼이 서버에서 터진다.
                UseApi = _cbApi.Checked,

                FixScripts = _cbFixScripts.Checked,
                Backup = _cbBackup.Checked,
                DryRun = dryRun,
            };
            SaveConfig();

            _btnApply.Enabled = _btnPreview.Enabled = false;
            _status.Text = Lang.T(dryRun ? "미리보기 실행 중..." : "적용 중...");

            var runner = new UnifiedRunner(opt);
            _log.Clear();

            // 실행 중에도 로그를 흘려보낸다. 예전에는 끝나야 한 번에 채웠는데,
            // divine-pride 조회처럼 몇 분씩 걸리는 구간에서 "적용 중..." 만 뜬 채
            // 멈춘 것처럼 보였다. 0.4초마다 새로 생긴 줄만 이어 붙이고,
            // 마지막 줄을 아래 상태줄에 띄워 어디까지 갔는지 보이게 한다.
            int shown = 0;
            using (var tick = new System.Windows.Forms.Timer { Interval = 400 })
            {
                tick.Tick += (s2, e2) =>
                {
                    var fresh = runner.LogSince(shown);
                    if (fresh.Count == 0) return;
                    shown += fresh.Count;
                    _log.AppendText(string.Join(Environment.NewLine, fresh) + Environment.NewLine);
                    string last = fresh[fresh.Count - 1].Trim();
                    if (last.Length > 0 && last[0] != '╔' && last[0] != '╚')
                        _status.Text = last.Length > 90 ? last.Substring(0, 90) + "…" : last;
                };
                tick.Start();
                await Task.Run(() => runner.Run());
                tick.Stop();
            }

            var sb = new StringBuilder();
            foreach (string l in runner.Log) sb.AppendLine(l);
            if (runner.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("──────── 경고 요약 (" + runner.Warnings.Count + "건) ────────");
                foreach (string w in runner.Warnings) sb.AppendLine("  " + w);
            }
            _log.Text = sb.ToString();
            _log.SelectionStart = 0; _log.ScrollToCaret();

            _btnApply.Enabled = _btnPreview.Enabled = true;
            _status.Text = Lang.T(runner.Failed ? "실패. 로그를 확인하세요."
                : dryRun ? "미리보기 완료. 문제 없으면 [적용]." : "적용 완료.");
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
                    case "lang": Lang.En = v == "1"; break;
                    case "root": _txtRoot.Text = v; break;
                    case "lua": _txtLua.Text = v; break;
                    case "grf":
                        _lstGrf.Items.Clear();
                        foreach (string one in v.Split(';'))
                            if (one.Trim().Length > 0) _lstGrf.Items.Add(one.Trim());
                        break;
                    case "prop": _txtProp.Text = v; break;
                    case "nametbl": _txtName.Text = v; break;
                    case "move": _txtMove.Text = v; break;
                    case "slots": _txtSlot.Text = v; break;
                    case "pkg": _txtPkg.Text = v; break;
                    case "lapu": _txtLapU.Text = v; break;
                    case "laps": _txtLapS.Text = v; break;
                    case "mob": _txtMob.Text = v; break;
                    case "skill": _txtSkill.Text = v; break;
                    case "grfmode": _rbGrf.Checked = v == "1"; _rbFiles.Checked = v != "1"; break;
                    case "combos": _cbCombos.Checked = v == "1"; break;
                    case "stones": _cbStones.Checked = v == "1"; break;
                    case "boxes": _cbBoxes.Checked = v == "1"; break;
                    case "src": _cbSrc.Checked = v == "1"; break;
                    case "import": _cbImport.Checked = v == "1"; break;
                    case "npc": _cbNpcRa.Checked = v == "1"; break;
                    case "npcsanta": _cbNpcSa.Checked = v == "1"; break;
                    case "randopt": _cbRandOpt.Checked = v == "1"; break;
                    case "buff": _cbBuff.Checked = v == "1"; break;
                    case "cequip": _cbCostumeEquip.Checked = v == "1"; break;
                    case "ccombos": _cbCostumeCombos.Checked = v == "1"; break;
                    case "api": _cbApi.Checked = v == "1"; _txtApiKey.Enabled = v == "1"; break;
                    case "fixscripts": _cbFixScripts.Checked = v == "1"; break;
                    case "apikey": _txtApiKey.Text = v; break;
                    case "backup": _cbBackup.Checked = v == "1"; break;
                    case "repair": _cbRepair.Checked = v == "1"; break;
                    case "laphine": _cbLaphine.Checked = v == "1"; break;
                    case "hatef": _cbHatEf.Checked = v == "1"; break;
                    case "gnjoy": _cbGnjoy.Checked = v == "1"; break;
                    case "hatefpath": _txtHatEf.Text = v; break;
                    case "koritem": _cbKorItem.Checked = v == "1"; break;
                    case "kormob": _cbKorMob.Checked = v == "1"; break;
                    case "korskill": _cbKorSkill.Checked = v == "1"; break;
                }
            }
        }

        private void SaveConfig()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("lang=" + (Lang.En ? 1 : 0));
                sb.AppendLine("root=" + _txtRoot.Text.Trim());
                sb.AppendLine("lua=" + _txtLua.Text.Trim());
                sb.AppendLine("grf=" + string.Join(";", GrfList()));
                sb.AppendLine("prop=" + _txtProp.Text.Trim());
                sb.AppendLine("nametbl=" + _txtName.Text.Trim());
                sb.AppendLine("move=" + _txtMove.Text.Trim());
                sb.AppendLine("slots=" + _txtSlot.Text.Trim());
                sb.AppendLine("pkg=" + _txtPkg.Text.Trim());
                sb.AppendLine("lapu=" + _txtLapU.Text.Trim());
                sb.AppendLine("laps=" + _txtLapS.Text.Trim());
                sb.AppendLine("mob=" + _txtMob.Text.Trim());
                sb.AppendLine("skill=" + _txtSkill.Text.Trim());
                sb.AppendLine("grfmode=" + (_rbGrf.Checked ? 1 : 0));
                sb.AppendLine("combos=" + (_cbCombos.Checked ? 1 : 0));
                sb.AppendLine("stones=" + (_cbStones.Checked ? 1 : 0));
                sb.AppendLine("boxes=" + (_cbBoxes.Checked ? 1 : 0));
                sb.AppendLine("src=" + (_cbSrc.Checked ? 1 : 0));
                sb.AppendLine("import=" + (_cbImport.Checked ? 1 : 0));
                sb.AppendLine("npc=" + (_cbNpcRa.Checked ? 1 : 0));
                sb.AppendLine("npcsanta=" + (_cbNpcSa.Checked ? 1 : 0));
                sb.AppendLine("randopt=" + (_cbRandOpt.Checked ? 1 : 0));
                sb.AppendLine("buff=" + (_cbBuff.Checked ? 1 : 0));
                sb.AppendLine("cequip=" + (_cbCostumeEquip.Checked ? 1 : 0));
                sb.AppendLine("ccombos=" + (_cbCostumeCombos.Checked ? 1 : 0));
                sb.AppendLine("api=" + (_cbApi.Checked ? 1 : 0));
                sb.AppendLine("fixscripts=" + (_cbFixScripts.Checked ? 1 : 0));
                sb.AppendLine("apikey=" + _txtApiKey.Text.Trim());
                sb.AppendLine("backup=" + (_cbBackup.Checked ? 1 : 0));
                sb.AppendLine("repair=" + (_cbRepair.Checked ? 1 : 0));
                sb.AppendLine("laphine=" + (_cbLaphine.Checked ? 1 : 0));
                sb.AppendLine("hatef=" + (_cbHatEf.Checked ? 1 : 0));
                sb.AppendLine("gnjoy=" + (_cbGnjoy.Checked ? 1 : 0));
                sb.AppendLine("hatefpath=" + _txtHatEf.Text.Trim());
                sb.AppendLine("koritem=" + (_cbKorItem.Checked ? 1 : 0));
                sb.AppendLine("kormob=" + (_cbKorMob.Checked ? 1 : 0));
                sb.AppendLine("korskill=" + (_cbKorSkill.Checked ? 1 : 0));
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
