using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GRF.Core;

namespace CostumeDbGenerator
{
    /// <summary>
    /// 루아(.lub) 파일 공급원.  GRF/GPF 컨테이너와 일반 폴더를 여러 개 겹쳐서
    /// 감싸고, 파일 이름만으로 내부 경로를 자동 탐색해서 바이트를 돌려준다.
    ///
    /// 여러 개를 주면 **추가한 순서대로** 찾는다. 먼저 나온 쪽이 이긴다.
    /// 클라이언트 DATA.INI 와 같은 규칙이라, 패치 GRF 를 앞에 두면
    /// 원본 data.grf 를 덮어쓴 파일이 우선한다.
    /// </summary>
    public sealed class LubSource : IDisposable
    {
        /// <summary>겹쳐진 공급원 하나. GRF 이거나 폴더다.</summary>
        private sealed class Layer
        {
            public string Path = "";
            public GrfHolder? Grf;          // null 이면 폴더
            public bool IsGrf => Grf != null;
        }

        private readonly List<Layer> _layers = new List<Layer>();

        /// <summary>첫 번째 공급원 경로. 로그·진단용.</summary>
        public string RootPath => _layers.Count > 0 ? _layers[0].Path : "";

        /// <summary>하나라도 GRF 가 섞여 있으면 true.</summary>
        public bool IsGrf => _layers.Any(l => l.IsGrf);

        /// <summary>겹쳐진 공급원 개수.</summary>
        public int LayerCount => _layers.Count;

        /// <summary>공급원 경로들을 순서대로.</summary>
        public IEnumerable<string> Paths => _layers.Select(l => l.Path);

        private LubSource() { }

        public static readonly string[] ContainerExtensions = { ".grf", ".gpf", ".thor", ".rgz" };

        public static bool LooksLikeContainer(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(ContainerExtensions, ext) >= 0;
        }

        /// <summary>여러 경로를 순서대로 겹쳐서 연다.</summary>
        public static LubSource Open(params string[] paths) => Open((IEnumerable<string>)paths);

        public static LubSource Open(IEnumerable<string> paths)
        {
            var src = new LubSource();
            var errors = new List<string>();

            // 세미콜론으로 이어붙인 목록도 받는다.
            // GUI/CLI 가 여러 GRF 를 한 문자열로 넘기기 때문이다.
            var flat = new List<string>();
            foreach (string raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                foreach (string piece in raw.Split(';'))
                    if (!string.IsNullOrWhiteSpace(piece)) flat.Add(piece);
            }

            foreach (string raw in flat)
            {
                string path = raw.Trim().Trim('"');

                if (Directory.Exists(path))
                {
                    src._layers.Add(new Layer { Path = path });
                    continue;
                }
                if (!File.Exists(path))
                {
                    errors.Add($"경로를 찾을 수 없습니다: {path}");
                    continue;
                }

                var grf = new GrfHolder(path);
                if (!grf.IsOpened)
                {
                    grf.Close();
                    errors.Add($"GRF를 열 수 없습니다: {Path.GetFileName(path)}");
                    continue;
                }
                src._layers.Add(new Layer { Path = path, Grf = grf });
            }

            if (src._layers.Count == 0)
            {
                src.Dispose();
                throw new FileNotFoundException(
                    errors.Count > 0
                        ? string.Join(Environment.NewLine, errors)
                        : "열 수 있는 GRF 나 폴더가 없습니다.");
            }
            return src;
        }

        /// <summary>파일 이름(확장자 포함)으로 내부 전체 경로를 찾는다. 없으면 null.</summary>
        public string? Locate(string fileName)
        {
            Layer? _;
            return Locate(fileName, out _);
        }

        private string? Locate(string fileName, out Layer? hit)
        {
            foreach (var layer in _layers)
            {
                if (layer.IsGrf)
                {
                    var entry = FindEntry(layer, fileName);
                    if (entry != null) { hit = layer; return entry.RelativePath; }
                    continue;
                }

                // 폴더: 우선 바로 아래, 없으면 하위 전체 탐색
                string direct = Path.Combine(layer.Path, fileName);
                if (File.Exists(direct)) { hit = layer; return direct; }

                string? found = ScanDir(layer.Path, fileName);
                if (found != null) { hit = layer; return found; }
            }
            hit = null;
            return null;
        }

        private static string? ScanDir(string root, string fileName)
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(root, "*.lub", SearchOption.AllDirectories))
                    if (string.Equals(Path.GetFileName(f), fileName, StringComparison.OrdinalIgnoreCase))
                        return f;

                // .lub 이 아니라 .lua 로 풀어둔 경우도 허용
                string luaName = Path.ChangeExtension(fileName, ".lua");
                foreach (var f in Directory.EnumerateFiles(root, "*.lua", SearchOption.AllDirectories))
                    if (string.Equals(Path.GetFileName(f), luaName, StringComparison.OrdinalIgnoreCase))
                        return f;

                // txt 같은 그 밖의 확장자
                if (!fileName.EndsWith(".lub", StringComparison.OrdinalIgnoreCase) &&
                    !fileName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var f in Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories))
                        return f;
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return null;
        }

        private static FileEntry? FindEntry(Layer layer, string fileName)
        {
            string needle = "\\" + fileName.ToLowerInvariant();
            foreach (FileEntry e in layer.Grf!.FileTable.Entries)
            {
                string rel = e.RelativePath;
                if (rel.Length >= needle.Length &&
                    rel.EndsWith(needle, StringComparison.OrdinalIgnoreCase))
                    return e;
                if (string.Equals(rel, fileName, StringComparison.OrdinalIgnoreCase))
                    return e;
            }
            return null;
        }

        /// <summary>
        /// 파일 내용을 읽는다. 못 찾으면 null.
        ///
        /// 앞쪽 GRF 에 파일이 있어도 암호화 등으로 추출이 실패하면
        /// 그 GRF 는 없는 셈 치고 다음 공급원으로 넘어간다.
        /// 그래야 암호화된 data.grf 뒤에 추출해 둔 폴더를 놓는 조합이 동작한다.
        /// </summary>
        public byte[]? Read(string fileName, out string? foundPath)
        {
            var failures = new List<string>();

            foreach (var layer in _layers)
            {
                if (!layer.IsGrf)
                {
                    string direct = Path.Combine(layer.Path, fileName);
                    string? hit = File.Exists(direct) ? direct : ScanDir(layer.Path, fileName);
                    if (hit == null) continue;
                    try
                    {
                        foundPath = hit;
                        return File.ReadAllBytes(hit);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(Path.GetFileName(layer.Path) + ": " + ex.Message);
                    }
                    continue;
                }

                var entry = FindEntry(layer, fileName);
                if (entry == null) continue;
                try
                {
                    byte[] data = entry.GetDecompressedData();
                    foundPath = entry.RelativePath;
                    return data;
                }
                catch (Exception ex)
                {
                    // 암호화된 GRF 일 수 있다. 없는 셈 치고 다음 공급원을 본다.
                    failures.Add(Path.GetFileName(layer.Path) + ": 추출 실패 (" + ex.Message + ")");
                }
            }

            LastFailures = failures;
            foundPath = null;
            return null;
        }

        /// <summary>직전 Read 가 실패한 이유들. 진단용.</summary>
        public List<string> LastFailures { get; private set; } = new List<string>();

        /// <summary>후보 이름들을 순서대로 시도한다.</summary>
        public byte[]? ReadAny(IEnumerable<string> fileNames, out string? foundPath, out string? matchedName)
        {
            foreach (var n in fileNames)
            {
                var data = Read(n, out foundPath);
                if (data != null) { matchedName = n; return data; }
            }
            foundPath = null; matchedName = null;
            return null;
        }

        /// <summary>이름 일부가 들어간 .lub 목록 (진단용).</summary>
        public List<string> Search(string keyword)
        {
            var result = new List<string>();
            foreach (var layer in _layers)
            {
                if (layer.IsGrf)
                {
                    foreach (FileEntry e in layer.Grf!.FileTable.Entries)
                        if (e.RelativePath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 &&
                            e.RelativePath.EndsWith(".lub", StringComparison.OrdinalIgnoreCase))
                            result.Add(e.RelativePath);
                }
                else if (Directory.Exists(layer.Path))
                {
                    try
                    {
                        foreach (var f in Directory.EnumerateFiles(layer.Path, "*.lub", SearchOption.AllDirectories))
                            if (Path.GetFileName(f).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                                result.Add(f);
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (IOException) { }
                }
            }
            return result.Distinct().OrderBy(x => x).ToList();
        }

        public void Dispose()
        {
            foreach (var l in _layers)
            {
                try { l.Grf?.Close(); } catch { /* ignore */ }
            }
            _layers.Clear();
        }
    }
}
