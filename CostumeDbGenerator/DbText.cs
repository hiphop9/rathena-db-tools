using System.Text;

namespace CostumeDbGenerator
{
    /// <summary>
    /// DB 파일을 읽고 쓴다. <b>읽을 때는 알아내고, 쓸 때는 CP949 로 통일한다.</b>
    ///
    /// 저장소마다 원본 인코딩이 다르다. 실제로 확인한 것만 적으면
    ///   rathena-Skylove  db/re/item_db_*.yml  CP949
    ///   순정 rathena     db/re/item_db_*.yml  UTF-8 (’ ū Ⅱ → 같은 글자가 들어 있다)
    ///
    /// <b>읽기</b> — 바이트를 보고 정한다. 예전에는 무조건 CP949 로 읽어서, UTF-8
    /// 저장소의 두 바이트 글자가 통째로 깨졌다. 19103 "Old King’s Crown" 이
    /// "Old King?셲 Crown" 이 된 게 그것이다.
    ///
    /// <b>쓰기</b> — 언제나 CP949 다. 이 툴이 넣는 이름은 한국 클라이언트에서
    /// 뽑은 한글이고, 서버는 YAML 바이트를 그대로 클라이언트에 넘긴다. 한국
    /// 클라이언트는 CP949 로 읽으므로 UTF-8 로 쓰면 게임에서 다 깨져 보인다.
    /// 원본 인코딩을 보존하면 mob_db 는 UTF-8, item_db 는 CP949 처럼 파일마다
    /// 갈려서 더 나쁘다.
    ///
    /// CP949 에 없는 글자(ū, é, em dash, zero-width space)는 '?' 가 된다.
    /// 대신 ’ Ⅱ → 는 CP949 에 있어서 제대로 읽기만 하면 그대로 살아남는다.
    /// </summary>
    public static class DbText
    {
        public static Encoding Cp949 => Encoding.GetEncoding(949);

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>
        /// 바이트를 보고 인코딩을 정한다.
        ///
        /// UTF-8 로 온전히 해독되고 여러 바이트짜리 글자가 하나라도 있으면 UTF-8 이다.
        /// CP949 로 쓴 한글은 UTF-8 해독에서 거의 반드시 걸린다 — 한글 한 글자가
        /// 0xB0~0xC8 로 시작하는 2바이트인데, UTF-8 은 그 자리에 0x80~0xBF 를
        /// 요구하기 때문이다. 아스키만 있으면 둘이 같으므로 CP949 로 둔다.
        /// </summary>
        public static Encoding Detect(byte[] b)
        {
            bool multi = false;
            for (int i = 0; i < b.Length; i++)
            {
                byte c = b[i];
                if (c < 0x80) continue;

                int extra;
                if ((c & 0xE0) == 0xC0) extra = 1;
                else if ((c & 0xF0) == 0xE0) extra = 2;
                else if ((c & 0xF8) == 0xF0) extra = 3;
                else return Cp949;

                if (i + extra >= b.Length) return Cp949;
                for (int k = 1; k <= extra; k++)
                    if ((b[i + k] & 0xC0) != 0x80) return Cp949;

                i += extra;
                multi = true;
            }
            return multi ? Utf8 : (Encoding)Cp949;
        }

        /// <summary>알아낸 인코딩으로 읽는다.</summary>
        public static string Read(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            string s = Detect(raw).GetString(raw);
            return s.Length > 0 && s[0] == '﻿' ? s.Substring(1) : s;
        }

        /// <summary>언제나 CP949 로 쓴다.</summary>
        public static void Write(string path, string text)
            => File.WriteAllText(path, text, Cp949);

        /// <summary>그 파일이 원래 무엇이었는지. 로그용.</summary>
        public static string NameOf(string path)
        {
            try { return Detect(File.ReadAllBytes(path)).CodePage == 949 ? "CP949" : "UTF-8"; }
            catch { return "?"; }
        }

        /// <summary>CP949 로 못 적는 글자가 있으면 그 목록을 준다. 없으면 빈 목록.</summary>
        public static List<char> Unencodable(string text)
        {
            var bad = new List<char>();
            var enc = Cp949;
            foreach (char c in text)
            {
                if (c < 0x80 || bad.Contains(c)) continue;
                string one = c.ToString();
                if (enc.GetString(enc.GetBytes(one)) != one) bad.Add(c);
            }
            return bad;
        }
    }
}
