using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    /// <summary>
    /// 만든 스크립트를 rAthena DB 의 관례에 맞춘다.
    ///
    /// 두 가지다. 둘 다 동작은 같고 읽기와 일관성 문제다.
    ///
    /// 1. if 블록 안은 들여쓴다.
    ///    기존 item_db_equip.yml 의 if 블록 5,600개가 전부 들여쓰기돼 있다.
    ///    예외가 하나도 없다.
    ///
    /// 2. getrefine() / getenchantgrade() 는 한 번만 부르고 변수에 담는다.
    ///    기존 DB 는 getrefine() 4,668회 중 4,122회가 ".@r = getrefine();" 형태다.
    ///    아이템 단위로 보면 4,517개가 딱 한 번만 부르고, 세 번 이상 부르는 건
    ///    5개뿐이다. 관례가 뚜렷하다.
    ///
    /// 세트효과의 getequiprefinerycnt(EQI_X) 는 부위마다 값이 달라서 건드리지 않는다.
    /// </summary>
    public static class ScriptStyle
    {
        private const char NL = (char)10;

        /// <summary>변수로 뽑을 대상. 두 번 이상 나오면 앞에 선언을 붙인다.</summary>
        private static readonly (string call, string var)[] Cacheable =
        {
            ("getrefine()", ".@r"),
            ("getenchantgrade()", ".@g"),
        };

        public static List<string> Format(List<string> lines)
        {
            var body = Cache(lines);
            return Indent(body);
        }

        /// <summary>
        /// 완성된 YAML 아이템 블록 안의 "Script: |" 부분을 정리한다.
        ///
        /// 스크립트를 만들어 내는 자리가 여덟 군데라 각각 손보는 대신
        /// 다 만들어진 블록을 한 번만 훑는다.
        ///
        /// 주석(// …)은 건드리지 않고 들여쓰기만 맞춘다.
        /// </summary>
        public static string FormatBlock(string yaml)
        {
            const string head = "    Script: |" + "\n";
            int at = yaml.IndexOf(head, StringComparison.Ordinal);
            if (at < 0) return yaml;

            int from = at + head.Length;
            int to = from;
            var body = new List<string>();
            foreach (string ln in yaml.Substring(from).Split((char)10))
            {
                if (!ln.StartsWith("      ")) break;
                body.Add(ln.Substring(6));
                to += ln.Length + 1;
            }
            if (body.Count == 0) return yaml;

            var done = Format(body);
            var sb = new System.Text.StringBuilder();
            sb.Append(yaml, 0, from);
            foreach (string l in done) sb.Append("      ").Append(l).Append((char)10);
            sb.Append(yaml.Substring(to));
            return sb.ToString();
        }

        private static List<string> Cache(List<string> lines)
        {
            var head = new List<string>();
            var outp = new List<string>(lines);

            foreach (var (call, var_) in Cacheable)
            {
                int n = 0;
                foreach (string l in outp)
                    n += Count(l, call);
                if (n < 2) continue;

                // 이미 누가 담아뒀으면 그대로 둔다
                if (outp.Exists(l => l.TrimStart().StartsWith(var_ + " =")))
                    continue;

                head.Add(var_ + " = " + call + ";");
                for (int i = 0; i < outp.Count; i++)
                    outp[i] = outp[i].Replace(call, var_);
            }

            head.AddRange(outp);
            return head;
        }

        private static int Count(string s, string sub)
        {
            int n = 0, i = 0;
            while ((i = s.IndexOf(sub, i, StringComparison.Ordinal)) >= 0) { n++; i += sub.Length; }
            return n;
        }

        /// <summary>블록 깊이만큼 세 칸씩 들여쓴다 (기존 DB 와 같은 폭).</summary>
        private static List<string> Indent(List<string> lines)
        {
            var outp = new List<string>(lines.Count);
            int depth = 0;
            foreach (string raw in lines)
            {
                string l = raw.Trim();
                if (l.Length == 0) continue;
                if (l.StartsWith("}")) depth = Math.Max(0, depth - 1);
                outp.Add(new string(' ', depth * 3) + l);
                if (l.EndsWith("{")) depth++;
            }
            return outp;
        }
    }
}
