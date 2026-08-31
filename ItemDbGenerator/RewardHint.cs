using System.Text;
using System.Text.RegularExpressions;
using CostumeDbGenerator;

namespace ItemDbGenerator
{
    /// <summary>
    /// 라피네 합성 상자의 보상 후보 힌트.
    ///
    /// 보상 목록 자체는 서버 데이터라 만들어낼 수 없다.
    ///   - lapineddukddakbox.lub 에는 재료만 있다 (reward 라는 단어조차 없다)
    ///   - divine-pride API 도 상자의 contains 가 비어 있고,
    ///     보상 아이템의 containedIn 에도 합성상자는 안 나온다
    ///
    /// 다만 한국어 설명문이 결과를 글로 적어두는 경우가 많다.
    ///     "... 조합하면, 젬스톤 웨폰 쉐도우 II, 젬스톤 쉴드 쉐도우 II 중 1개가 나옵니다"
    ///     "다음의 인챈트 스톤상자중 1개를 얻을 수 있다"
    ///     ―――――――――
    ///     의상 인챈트 스톤 상자13
    ///     ...
    ///
    /// 그래서 "결과 문구가 나온 줄 ~ 다음 구분선" 구간만 읽고,
    /// 그 안의 아이템 이름 중 재료가 아닌 것을 후보로 삼는다.
    /// 구간을 안 자르고 설명문 전체를 읽으면 재료 목록까지 섞여 들어간다.
    ///
    /// 이미 구현된 179건으로 재보니 정밀도 92% 다 (66건 중 61건 정확).
    /// 그래도 12건 중 1건은 틀리므로 절대 자동 적용하지 않고 주석으로만 남긴다.
    /// 보상이 틀리면 서버가 조용히 엉뚱한 아이템을 준다. 없는 것보다 나쁘다.
    /// </summary>
    public static class RewardHint
    {
        /// <summary>결과를 말하는 문구.</summary>
        private static readonly Regex Cue = new Regex(
            "제작할 수 있는|제작법이|나옵니다|획득할 수 있|개조해주는|구성 아이템 리스트|얻을 수 있다|얻을 수 있습니다");

        /// <summary>구간을 끊는 줄. 구분선이나 [소제목].</summary>
        private static readonly Regex Sep = new Regex(@"^[\s\-―—_=]{5,}$|^\[.*\]$|^_$");

        /// <summary>"MATK + 5%" 같은 인챈트 스탯 아이템은 이름이 겹쳐 노이즈가 된다.</summary>
        private static readonly Regex Stat = new Regex(
            @"^(ATK|MATK|DEF|MDEF|HIT|FLEE|CRI|CRIT|ASPD|STR|AGI|VIT|INT|DEX|LUK|"
            + @"MHP|MSP|MaxHP|MaxSP|POW|STA|WIS|SPL|CON|CRT)\b", RegexOptions.IgnoreCase);

        private const int MinLen = 4;    // 3글자 이하는 스킬명과 겹친다 (카타르, 슬래쉬)
        private const int MaxCand = 30;
        private const char NL = (char)10;

        public static int Annotate(string path, Dictionary<int, LuaItem> lua,
                                   Dictionary<int, string> idToAegis,
                                   List<string> log)
        {
            if (!File.Exists(path) || lua.Count == 0) return 0;

            var byName = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in lua)
            {
                string n = LuaItemInfo.StripColor(kv.Value.DisplayName).Trim();
                if (n.Length < MinLen || Stat.IsMatch(n) || n.Contains("%")) continue;
                int prev;
                if (!byName.TryGetValue(n, out prev) || kv.Key < prev) byName[n] = kv.Key;
            }
            // 긴 이름부터 맞춰야 부분일치 오검출이 줄어든다
            var names = byName.Keys.OrderByDescending(x => x.Length).ToList();

            var aegisToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in idToAegis) aegisToId[kv.Value] = kv.Key;

            // 읽기는 판별, 쓰기는 CP949. 무조건 CP949 로 읽으면 UTF-8 저장소가 깨진다.
            string[] lines = DbText.Read(path).Split(NL);
            var outp = new List<string>(lines.Length + 64);

            string? curAegis = null;
            var reqs = new HashSet<int>();
            int added = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];

                var im = Regex.Match(line, @"^#?  - Item:\s*(\S+)");
                if (im.Success)
                {
                    curAegis = im.Groups[1].Value;
                    reqs.Clear();
                    for (int j = i + 1; j < lines.Length; j++)
                    {
                        if (Regex.IsMatch(lines[j], @"^#?  - Item:")) break;
                        var rm = Regex.Match(lines[j], @"^#?      - Item:\s*(\S+)");
                        int rid;
                        if (rm.Success && aegisToId.TryGetValue(rm.Groups[1].Value, out rid))
                            reqs.Add(rid);
                    }
                }

                outp.Add(line);
                if (curAegis == null || !line.Contains("TODO_UNKNOWN_REWARD_GROUP")) continue;

                int boxId;
                LuaItem? it;
                if (!aegisToId.TryGetValue(curAegis, out boxId)) continue;
                if (!lua.TryGetValue(boxId, out it)) continue;

                string scoped = Scope(it.Description);
                if (scoped.Length == 0) continue;

                var cand = Extract(scoped, names, byName, reqs, boxId);
                if (cand.Count == 0 || cand.Count > MaxCand) continue;

                var parts = new List<string>();
                foreach (int id in cand)
                {
                    string nm = lua.ContainsKey(id)
                              ? LuaItemInfo.StripColor(lua[id].DisplayName) : "";
                    string ag;
                    parts.Add(idToAegis.TryGetValue(id, out ag)
                              ? $"{ag} ({nm})" : $"[item_db 미등록 {id}] ({nm})");
                }

                string indent = line.StartsWith("#") ? "#    " : "    ";
                outp.Add(indent + "# 보상 후보(설명문 추정, 반드시 확인): " + string.Join(", ", parts));
                added++;
            }

            if (added == 0) return 0;
            DbText.Write(path, string.Join(NL.ToString(), outp));
            log.Add($"      보상 후보 주석 {added}건 (설명문 추정, 정밀도 약 92% - 확인 필요)");
            return added;
        }

        /// <summary>결과 문구가 나온 줄부터 다음 구분선까지만 남긴다.</summary>
        private static string Scope(List<string> descLines)
        {
            var lines = descLines.Select(x => LuaItemInfo.StripColor(x).Trim()).ToList();
            var keep = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                if (!Cue.IsMatch(lines[i])) continue;
                keep.Add(lines[i]);            // 문구 줄 자체에 이름이 있을 수 있다

                int j = i + 1;
                bool got = false;
                while (j < lines.Count && (lines[j].Length == 0 || Sep.IsMatch(lines[j])))
                {
                    if (got) break;
                    j++;
                }
                while (j < lines.Count && lines[j].Length > 0 && !Sep.IsMatch(lines[j]))
                {
                    keep.Add(lines[j]);
                    got = true;
                    j++;
                }
            }
            return string.Join(NL.ToString(), keep);
        }

        /// <summary>본문에 나오는 아이템 이름을 길이 우선으로 찾는다. 겹치면 긴 쪽만.</summary>
        private static List<int> Extract(string text, List<string> names,
                                         Dictionary<string, int> byName,
                                         HashSet<int> exclude, int selfId)
        {
            var used = new bool[text.Length];
            var hits = new List<int>();

            foreach (string n in names)
            {
                int start = 0;
                while (true)
                {
                    int p = text.IndexOf(n, start, StringComparison.Ordinal);
                    if (p < 0) break;

                    bool free = true;
                    for (int k = p; k < p + n.Length; k++)
                        if (used[k]) { free = false; break; }

                    if (free)
                    {
                        for (int k = p; k < p + n.Length; k++) used[k] = true;
                        int id = byName[n];
                        if (id != selfId && !exclude.Contains(id) && !hits.Contains(id))
                            hits.Add(id);
                    }
                    start = p + 1;
                }
            }
            return hits;
        }
    }
}
