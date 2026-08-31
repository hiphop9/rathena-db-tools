using System.Text;
using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    /// <summary>
    /// rAthena yml 을 "엔트리 블록" 단위로 다루는 최소 편집기.
    ///
    /// 정식 YAML 파서를 쓰지 않는 이유:
    ///   기존 파일의 주석 / 들여쓰기 / 항목 순서 / CP949 인코딩을 100% 그대로 보존해야 하기 때문.
    ///   건드리는 블록만 교체하고 나머지 바이트는 손대지 않는다.
    /// </summary>
    public sealed class YamlBlockDb
    {
        private readonly Regex _keyLine;
        private string _header = "";
        private readonly List<string> _order = new List<string>();
        // 그룹 이름은 yml 과 스크립트에서 대소문자가 뒤섞여 쓰인다
        // (Group: ENCHANT_STONE_BOX17  ↔  getgroupitem(IG_Enchant_Stone_Box17)).
        // rAthena 의 상수 조회가 대소문자를 가리지 않으므로 여기서도 무시한다.
        private readonly Dictionary<string, string> _blocks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Path { get; private set; } = "";
        public Encoding Encoding { get; private set; } = Encoding.UTF8;

        /// <summary>파일에 원래 있던 키 (신규 판정용).</summary>
        public HashSet<string> OriginalKeys { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> Keys => _order;
        public int Count => _order.Count;

        /// <param name="keyPattern">엔트리 시작 줄. 그룹 1이 키. 예: <c>^  - Id: (\d+)\s*$</c></param>
        public YamlBlockDb(string keyPattern)
        {
            _keyLine = new Regex(keyPattern, RegexOptions.Multiline | RegexOptions.Compiled);
        }

        public static YamlBlockDb LoadItemDb(string path) =>
            new YamlBlockDb(@"^  - Id: (\d+)[ \t]*$").Load(path);

        public static YamlBlockDb LoadGroupDb(string path) =>
            new YamlBlockDb(@"^  - Group: (\S+)[ \t]*$").Load(path);

        public YamlBlockDb Load(string path)
        {
            Path = path;
            // 읽을 때는 원본 인코딩을 알아내고, 쓸 때는 CP949 로 통일한다.
            // 무조건 CP949 로 읽으면 UTF-8 저장소의 두 바이트 글자가 깨진다.
            // 19103 "Old King’s Crown" 이 그렇게 망가졌다.
            Encoding = DbText.Cp949;
            string text = DbText.Read(path).Replace("\r\n", "\n");

            var matches = _keyLine.Matches(text);
            if (matches.Count == 0)
            {
                _header = text;
                return this;
            }

            _header = text.Substring(0, matches[0].Index);
            for (int i = 0; i < matches.Count; i++)
            {
                int start = matches[i].Index;
                int end = (i + 1 < matches.Count) ? matches[i + 1].Index : text.Length;
                string key = matches[i].Groups[1].Value;
                string block = text.Substring(start, end - start);

                if (_blocks.ContainsKey(key))
                {
                    // 중복 ID: 뒤에 오는 정의로 덮되 순서는 유지
                    _blocks[key] = block;
                }
                else
                {
                    _order.Add(key);
                    _blocks.Add(key, block);
                }
                OriginalKeys.Add(key);
            }
            return this;
        }

        public bool Contains(string key) => _blocks.ContainsKey(key);
        public bool Contains(int key) => Contains(key.ToString());

        public string? Get(string key) => _blocks.TryGetValue(key, out var v) ? v : null;
        public string? Get(int key) => Get(key.ToString());

        /// <summary>블록 안에서 <c>    Field: value</c> 한 줄을 읽는다.</summary>
        public string? GetField(string key, string field)
        {
            string? b = Get(key);
            if (b == null) return null;
            var m = Regex.Match(b, @"^\s{4}" + Regex.Escape(field) + @":[ \t]*(.*)$", RegexOptions.Multiline);
            if (!m.Success) return null;
            return Unquote(m.Groups[1].Value.Trim());
        }

        public string? GetField(int key, string field) => GetField(key.ToString(), field);

        /// <summary>
        /// 블록 안의 <c>    Script: |</c> 섹션 전체(키 줄 + 들여쓴 본문)를 그대로 떼어온다.
        /// 없으면 null.
        /// </summary>
        public string? GetScriptBlock(string key)
        {
            string? b = Get(key);
            if (b == null) return null;
            var m = Regex.Match(b, @"^    Script:[ \t]*\|.*$", RegexOptions.Multiline);
            if (!m.Success) return null;

            var lines = b.Split('\n');
            int startLine = b.Substring(0, m.Index).Split('\n').Length - 1;
            var sb = new StringBuilder();
            sb.Append(lines[startLine]).Append('\n');

            // 빈 줄은 스크립트 안에도 있고 엔트리 사이 구분에도 있다.
            // 뒤에 들여쓴 줄이 더 나올 때만 본문으로 인정한다.
            // (그냥 이어붙이면 엔트리 사이 빈 줄까지 삼켜서 없던 줄이 생긴다)
            var pending = new List<string>();
            for (int i = startLine + 1; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.Length == 0) { pending.Add(ln); continue; }
                if (!ln.StartsWith("      ")) break;
                foreach (string p in pending) sb.Append(p).Append('\n');
                pending.Clear();
                sb.Append(ln).Append('\n');
            }
            return sb.ToString();
        }

        public string? GetScriptBlock(int key) => GetScriptBlock(key.ToString());

        /// <summary>있으면 교체, 없으면 파일 끝에 추가.</summary>
        public void Upsert(string key, string block)
        {
            if (!block.EndsWith("\n")) block += "\n";
            if (!_blocks.ContainsKey(key)) _order.Add(key);
            _blocks[key] = block;
        }

        public void Upsert(int key, string block) => Upsert(key.ToString(), block);

        public string Render()
        {
            var sb = new StringBuilder(_header.Length + _order.Count * 120);
            sb.Append(_header);
            foreach (string k in _order) sb.Append(_blocks[k]);
            return sb.ToString();
        }

        public void Save(string? path = null)
        {
            string target = path ?? Path;
            File.WriteAllText(target, Render(), Encoding);
        }

        // ── YAML 스칼라 처리 ────────────────────────────────────────────────

        private static string Unquote(string v)
        {
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"')
                return v.Substring(1, v.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return v;
        }

        /// <summary>rAthena yml 에 안전하게 넣을 수 있는 스칼라로 변환.</summary>
        public static string Scalar(string v)
        {
            bool needQuote =
                v.Length == 0 ||
                v != v.Trim() ||
                v.Contains(": ") || v.EndsWith(":") ||
                v.Contains(" #") ||
                v.Contains("%") ||
                v.Contains("\"") ||
                "-?:,[]{}#&*!|>'\"%@`".IndexOf(v[0]) >= 0;

            if (!needQuote) return v;
            return "\"" + v.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
