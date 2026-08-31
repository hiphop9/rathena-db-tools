using System.Reflection;
using System.Text;

namespace ItemDbGenerator
{
    /// <summary>
    /// 툴이 읽는 자료표(effect_rules.txt 등)의 자리를 잡아준다.
    ///
    /// 배포는 exe 하나로 한다 — DLL 은 EmbeddedAssemblies 가 리소스에서 꺼내 주고,
    /// 이 자료표들도 같이 리소스로 넣는다. 그런데 이 파일들은 사람이 고쳐 쓰는 것이다. 새 버프
    /// 상태이상을 적거나, 설명문 해석 규칙을 손보거나 하는 식이다. 리소스에서만
    /// 읽으면 고칠 방법이 없어진다.
    ///
    /// 그래서 이렇게 한다.
    ///   exe 옆에 파일이 있으면 그걸 쓴다 — 사람이 고친 것이 이긴다.
    ///   없으면 리소스에서 꺼내 exe 옆에 쓴 뒤 그걸 쓴다.
    ///
    /// 처음 실행하면 파일 네 개가 알아서 풀린다. 그 뒤로는 평소처럼 고치면 된다.
    /// 꺼내 쓰기에 실패해도(읽기전용 폴더 등) 리소스 내용을 그대로 돌려주므로
    /// 툴은 멈추지 않는다.
    /// </summary>
    public static class DataFile
    {
        /// <summary>자료표의 경로. 없으면 리소스에서 꺼내 만든다.</summary>
        public static string Path(string name)
        {
            string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            if (File.Exists(p)) return p;

            string? body = Resource(name);
            if (body == null) return p;               // 리소스에도 없으면 없는 경로 그대로

            try { File.WriteAllText(p, body, new UTF8Encoding(false)); }
            catch { /* 못 써도 Read 로 읽을 수 있다 */ }
            return p;
        }

        /// <summary>내용을 바로 읽는다. exe 옆 파일 우선, 없으면 리소스.</summary>
        public static string? Read(string name)
        {
            string p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            if (File.Exists(p))
            {
                try { return File.ReadAllText(p); } catch { }
            }
            return Resource(name);
        }

        private static string? Resource(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            // Costura 가 아니라 우리가 직접 넣은 리소스다. 이름은
            // "ItemDbGenerator.<파일이름>" 이 된다.
            string full = asm.GetManifestResourceNames()
                             .FirstOrDefault(x => x.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))
                          ?? "";
            if (full.Length == 0) return null;

            using var s = asm.GetManifestResourceStream(full);
            if (s == null) return null;
            using var r = new StreamReader(s, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return r.ReadToEnd();
        }
    }
}
