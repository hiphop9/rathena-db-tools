using System.Text.RegularExpressions;

namespace CostumeDbGenerator
{
    /// <summary>
    /// data/itemmoveinfov5.txt → rAthena <c>Trade:</c> 플래그.
    ///
    /// 형식 (탭 구분, 1 = 금지):
    ///   // 아이템 ID, drop, 교환창올리기, 창고, 카트, NPC판매, 메일, 옥션, 길드창고
    ///   2634  1 1 1 1 1 1 1 1   // 신랑결혼반지
    ///
    /// 이 대응은 추측이 아니라 기존 DB 6,781건과 대조해서 확인했다 (6,736건 일치).
    /// </summary>
    public sealed class ItemMoveInfo
    {
        /// <summary>컬럼 순서대로의 rAthena Trade 필드 이름.</summary>
        private static readonly string[] Cols =
        {
            "NoDrop", "NoTrade", "NoStorage", "NoCart",
            "NoSell", "NoMail", "NoAuction", "NoGuildStorage",
        };

        private readonly Dictionary<int, List<string>> _map = new Dictionary<int, List<string>>();

        public int Count => _map.Count;

        public static ItemMoveInfo Parse(string path)
        {
            var mi = new ItemMoveInfo();
            foreach (string raw in File.ReadAllLines(path, LuaItemInfo.Cp949))
            {
                int c = raw.IndexOf("//", StringComparison.Ordinal);
                string line = (c >= 0 ? raw.Substring(0, c) : raw).Trim();
                if (line.Length == 0) continue;

                string[] p = Regex.Split(line, @"\s+");
                if (p.Length < 9) continue;
                int id;
                if (!int.TryParse(p[0], out id)) continue;

                var flags = new List<string>();
                for (int i = 0; i < 8; i++)
                    if (p[i + 1] == "1") flags.Add(Cols[i]);

                if (flags.Count > 0) mi._map[id] = flags;
            }
            return mi;
        }

        /// <summary>해당 아이템의 <c>    Trade:</c> 블록. 제한이 없으면 빈 문자열.</summary>
        public string TradeBlock(int itemId)
        {
            List<string>? f;
            if (!_map.TryGetValue(itemId, out f) || f.Count == 0) return "";

            var sb = new System.Text.StringBuilder("    Trade:\n");
            foreach (string x in f) sb.Append("      ").Append(x).Append(": true\n");
            return sb.ToString();
        }
    }
}
