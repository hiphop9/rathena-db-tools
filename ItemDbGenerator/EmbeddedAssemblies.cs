using System.Reflection;

namespace ItemDbGenerator
{
    /// <summary>
    ///   참조 DLL 네 개(GRF / Utilities / ErrorManager / Encryption)를 exe 안에 리소스로 넣어두고,
    ///   CLR 이 그 어셈블리를 찾을 때 리소스에서 꺼내서 넘겨준다.
    ///   덕분에 exe 파일 하나만 있으면 돌아간다.
    ///
    ///   주의 : Program.Main 은 Install() 만 부르고 실제 일은 다른 메서드로 넘겨야 한다.
    ///          JIT 는 메서드에 들어가는 순간 그 안에서 쓰는 타입을 다 로드하려 들기 때문에,
    ///          Main 본문에서 GRF 타입을 직접 쓰면 핸들러를 달기도 전에 실패한다.
    /// </summary>
    internal static class EmbeddedAssemblies
    {
        /// <summary>csproj 의 EmbeddedResource LogicalName 과 같아야 한다.</summary>
        private const string Prefix = "ItemDbGenerator.Embedded.";

        private static readonly Dictionary<string, Assembly> Loaded =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        internal static void Install()
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        private static Assembly? Resolve(object? sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name ?? "";
            if (name.Length == 0) return null;

            lock (Loaded)
            {
                // 같은 어셈블리를 두 번 Load 하면 타입이 서로 다른 것이 되어버린다.
                if (Loaded.TryGetValue(name, out Assembly? already)) return already;

                byte[]? raw = ReadResource(Prefix + name + ".dll");
                if (raw == null) return null;   // 우리가 넣은 것이 아니면 CLR 에 맡긴다

                Assembly asm = Assembly.Load(raw);
                Loaded[name] = asm;
                return asm;
            }
        }

        private static byte[]? ReadResource(string resourceName)
        {
            Assembly self = typeof(EmbeddedAssemblies).Assembly;
            using Stream? s = self.GetManifestResourceStream(resourceName);
            if (s == null) return null;

            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
