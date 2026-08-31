using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ItemDbGenerator
{
    /// <summary>divine-pride 에서 받아온 아이템 정보 (필요한 것만).</summary>
    public sealed class DpItem
    {
        public int Id;
        public string AegisName = "";
        public int TypeId = -1;
        public int SubTypeId = -1;
        public int Slots;
        public double Weight;
        public int Attack, Defense;
        public string SubTypeName = "";  // divine-pride 의 subType 문자열
        public int Loca = -1;      // 착용 부위 비트
        public int Range = -1;
        public int Matk = -1;
        public int RequiredLevel = -1;
    }

    /// <summary>
    /// divine-pride.net API 조회기.
    ///
    /// 클라이언트 lua 만으로 종류를 판별 못 한 아이템에만 쓰는 <b>보조 수단</b>이다.
    /// 외부 서비스라 언제든 막힐 수 있으므로 다음을 지킨다.
    ///   - 받아온 결과는 로컬 캐시에 남긴다. API 가 죽어도 캐시분은 계속 쓴다.
    ///   - 실패해도 예외를 던지지 않는다. 그 아이템만 포기하고 넘어간다.
    ///   - 호출 간격을 두고, 일시적 오류는 몇 번 재시도한다.
    /// </summary>
    public sealed class DivinePride
    {
        private readonly string _key;
        private readonly string _cachePath;
        private readonly Dictionary<int, DpItem?> _cache = new Dictionary<int, DpItem?>();
        private bool _dirty;
        private const char SEP = '|';
        private const char NLC = (char)10;

        public int Hits, Misses, Errors, FromCache;

        /// <summary>연속 실패가 이만큼 쌓이면 더 부르지 않는다 (키 만료·차단 등).</summary>
        private int _consecutiveErrors;
        private const int GiveUpAfter = 8;
        public bool GaveUp => _consecutiveErrors >= GiveUpAfter;

        public DivinePride(string apiKey, string cachePath)
        {
            _key = apiKey;
            _cachePath = cachePath;
            Load();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        public DpItem? Get(int id)
        {
            DpItem? cached;
            if (_cache.TryGetValue(id, out cached)) { FromCache++; return cached; }
            if (GaveUp || _key.Length == 0) return null;

            DpItem? item = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    string json = Fetch(id);
                    item = Parse(id, json);
                    _consecutiveErrors = 0;
                    break;
                }
                catch (WebException we) when (Transient(we) && attempt < 2)
                {
                    Thread.Sleep(700 * (attempt + 1));
                }
                catch
                {
                    _consecutiveErrors++;
                    Errors++;
                    return null;   // 캐시에 넣지 않는다. 다음 실행 때 다시 시도.
                }
            }

            _cache[id] = item;
            _dirty = true;
            if (item != null) Hits++; else Misses++;
            Thread.Sleep(120);      // 예의상 간격
            return item;
        }

        private static bool Transient(WebException e)
        {
            var r = e.Response as HttpWebResponse;
            if (r == null) return true;                       // 타임아웃·연결 실패
            int c = (int)r.StatusCode;
            return c == 429 || c == 502 || c == 503 || c == 504;
        }

        private string Fetch(int id)
        {
            var req = (HttpWebRequest)WebRequest.Create(
                $"https://divine-pride.net/api/database/item/{id}?apiKey={_key}");
            req.UserAgent = "curl/8.0";                        // 기본 UA 는 차단된다
            req.Timeout = 25000;
            using var res = (HttpWebResponse)req.GetResponse();
            using var sr = new StreamReader(res.GetResponseStream(), Encoding.UTF8);
            return sr.ReadToEnd();
        }

        /// <summary>필요한 필드만 뽑는다. JSON 라이브러리를 끌어오지 않으려고 정규식으로 처리.</summary>
        private static DpItem? Parse(int id, string json)
        {
            if (json.Length == 0) return null;
            var it = new DpItem { Id = id };
            it.AegisName = Str(json, "aegisName");

            // divine-pride 가 응답 형식을 바꿨다.
            //   itemTypeId(정수) → type(문자열),  LOCA → equipLocation
            // 예전 형식도 그대로 받아준다. 캐시는 계속 정수로 남긴다.
            it.TypeId = Int(json, "itemTypeId");
            if (it.TypeId < 0) it.TypeId = TypeIdOf(Str(json, "type"), Str(json, "subType"));
            it.SubTypeId = Int(json, "itemSubTypeId");
            it.SubTypeName = Str(json, "subType");
            it.Slots = Int(json, "slots");
            it.Attack = Int(json, "attack");
            it.Defense = Int(json, "defense");
            it.Loca = Int(json, "LOCA");
            if (it.Loca < 0) it.Loca = Int(json, "equipLocation");
            it.Range = Int(json, "range");
            it.Matk = Int(json, "matk");
            it.RequiredLevel = Int(json, "requiredLevel");
            var m = Regex.Match(json, "\"weight\"\\s*:\\s*([\\d.]+)");
            if (m.Success) double.TryParse(m.Groups[1].Value,
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out it.Weight);
            return it.TypeId >= 0 ? it : null;
        }

        /// <summary>
        /// divine-pride 의 type 문자열 → 예전 itemTypeId 값.
        ///
        /// rAthena 에 이미 들어있는 아이템으로 대조해서 확인했다.
        ///   Weapon→Weapon, Armor→Armor, Card→Card, Ammo→Ammo,
        ///   "Shadow Equipment"→ShadowGear, Cash→Cash, Etc→Etc
        ///   Consumable 은 rAthena 쪽에서 Usable/Cash/Healing/DelayConsume 로
        ///   갈리는데 문자열만으로는 못 가른다. 제일 넓은 Usable 로 둔다.
        ///   subType 이 "Regeneration" 이면 회복약이라 Healing 쪽이지만
        ///   rAthena 는 Healing 도 Usable 취급이라 같은 값으로 충분하다.
        ///
        /// 펫 장비는 type 이 Armor 로 오고 subType 이 "Pet Equipment" 다.
        /// 알과 장비를 문자열로 못 가르므로 Armor 로 두고,
        /// 알 판별은 기존대로 설명문("알 부화기")에 맡긴다.
        /// </summary>
        private static int TypeIdOf(string type, string subType)
        {
            // 쉐도우 무기는 type 이 Weapon 으로 오고 subType 만 "Shadow Weapon" 이다.
            if (subType != null && subType.StartsWith("Shadow")) return 10;

            switch (type)
            {
                case "Weapon":            return 1;
                case "Armor":             return 2;
                case "Consumable":        return 3;
                case "Ammo":              return 4;
                case "Etc":               return 5;
                case "Card":              return 6;
                case "Cash":              return 7;
                case "Shadow Equipment":  return 10;
                default:                  return -1;   // "-" 나 빈 값
            }
        }

        private static string Str(string j, string key)
        {
            var m = Regex.Match(j, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static int Int(string j, string key)
        {
            var m = Regex.Match(j, "\"" + key + "\"\\s*:\\s*(-?\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        // ── 캐시 ────────────────────────────────────────────────────────
        // 한 줄에 한 아이템:
        //   id|aegis|typeId|subTypeId|slots|weight|atk|def|loca|range|matk|reqLv|subTypeName
        // (없는 아이템은 typeId 를 -1 로 남겨 재조회를 막는다)
        //
        // subTypeName 은 나중에 붙였다. 그게 없는 옛 줄은 버린다.
        // 안 그러면 회복 아이템을 Regeneration 으로 못 알아본다.

        private void Load()
        {
            if (!File.Exists(_cachePath)) return;
            foreach (string line in File.ReadAllLines(_cachePath, Encoding.UTF8))
            {
                var p = line.Split('|');
                int id;
                if (p.Length < 13 || !int.TryParse(p[0], out id)) continue;
                int ty = int.Parse(p[2]);
                if (ty < 0) { _cache[id] = null; continue; }
                _cache[id] = new DpItem
                {
                    Id = id,
                    AegisName = p[1],
                    TypeId = ty,
                    SubTypeId = int.Parse(p[3]),
                    Slots = int.Parse(p[4]),
                    Weight = double.Parse(p[5], System.Globalization.CultureInfo.InvariantCulture),
                    Attack = int.Parse(p[6]),
                    Defense = int.Parse(p[7]),
                    Loca = int.Parse(p[8]),
                    Range = int.Parse(p[9]),
                    Matk = int.Parse(p[10]),
                    RequiredLevel = int.Parse(p[11]),
                    SubTypeName = p[12],
                };
            }
        }

        public void Save()
        {
            if (!_dirty) return;
            var sb = new StringBuilder();
            foreach (var kv in _cache.OrderBy(x => x.Key))
            {
                var v = kv.Value;
                if (v == null)
                {
                    // 조회했지만 없는 아이템. 다시 안 부르도록 표시만 남긴다.
                    sb.Append(kv.Key).Append("||-1|-1|0|0|0|0|-1|-1|-1|-1|").Append(NLC);
                    continue;
                }
                sb.Append(kv.Key).Append(SEP).Append(v.AegisName).Append(SEP)
                  .Append(v.TypeId).Append(SEP).Append(v.SubTypeId).Append(SEP)
                  .Append(v.Slots).Append(SEP)
                  .Append(v.Weight.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(SEP)
                  .Append(v.Attack).Append(SEP).Append(v.Defense).Append(SEP)
                  .Append(v.Loca).Append(SEP).Append(v.Range).Append(SEP)
                  .Append(v.Matk).Append(SEP).Append(v.RequiredLevel).Append(SEP)
                  .Append(v.SubTypeName).Append(NLC);
            }
            try { File.WriteAllText(_cachePath, sb.ToString(), Encoding.UTF8); } catch { }
        }

        /// <summary>
        /// LOCA 비트 → rAthena Locations.
        /// 서버 장비 12,529건에서 단일 부위만 뽑아 API 와 대조해 확인한 값이다.
        /// </summary>
        private static readonly (int bit, string name)[] LocaBits =
        {
            (1,       "Head_Low"),      (2,       "Right_Hand"),
            (4,       "Garment"),       (8,       "Right_Accessory"),
            (16,      "Armor"),         (32,      "Left_Hand"),
            (64,      "Shoes"),         (128,     "Left_Accessory"),
            (256,     "Head_Top"),      (512,     "Head_Mid"),
            (1024,    "Costume_Head_Top"),   (2048,  "Costume_Head_Mid"),
            (4096,    "Costume_Head_Low"),   (8192,  "Costume_Garment"),
            (65536,   "Shadow_Armor"),       (131072,"Shadow_Weapon"),
            (262144,  "Shadow_Shield"),      (524288,"Shadow_Shoes"),
            (1048576, "Shadow_Right_Accessory"),
            (2097152, "Shadow_Left_Accessory"),
        };

        /// <summary>LOCA 값을 rAthena 부위 목록으로. 0 이하면 빈 목록.</summary>
        public static List<string> Locations(int loca)
        {
            var outp = new List<string>();
            if (loca <= 0) return outp;

            // 양손무기(34 = 2|32)·양손악세(136 = 8|128) 는 rAthena 에 전용 이름이 있다
            if (loca == 34) { outp.Add("Both_Hand"); return outp; }
            if (loca == 136) { outp.Add("Both_Accessory"); return outp; }

            foreach (var (bit, name) in LocaBits)
                if ((loca & bit) != 0) outp.Add(name);
            return outp;
        }

        /// <summary>
        /// divine-pride itemTypeId → rAthena Type.
        /// 서버에 이미 있는 아이템 48건과 대조해서 확인한 값이다.
        /// 애매한 것(펫·소모품 세부)은 여기서 정하지 않고 호출부가 판단한다.
        /// </summary>
        public static string? MapType(int typeId)
        {
            switch (typeId)
            {
                case 1: return "Weapon";
                case 2: return "Armor";
                case 3: return "Usable";
                case 4: return "Ammo";
                case 5: return "Etc";
                case 6: return "Card";
                case 7: return "Cash";
                case 9: return "Armor";
                case 10: return "ShadowGear";
                case 11: return "Card";
                default: return null;
            }
        }
    }
}
