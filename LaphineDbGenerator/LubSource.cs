using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GRF.Core;

namespace LaphineDbGenerator
{
    /// <summary>
    /// 루아(.lub) 파일 공급원.  GRF/GPF 컨테이너 또는 일반 폴더 중 하나를 감싸고,
    /// 파일 이름만으로 내부 경로를 자동 탐색해서 바이트를 돌려준다.
    /// </summary>
    public sealed class LubSource : IDisposable
    {
        public bool   IsGrf     { get; }
        public string RootPath  { get; }

        private readonly GrfHolder? _grf;

        private LubSource(string path, bool isGrf, GrfHolder? grf)
        {
            RootPath = path;
            IsGrf    = isGrf;
            _grf     = grf;
        }

        public static readonly string[] ContainerExtensions = { ".grf", ".gpf", ".thor", ".rgz" };

        public static bool LooksLikeContainer(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(ContainerExtensions, ext) >= 0;
        }

        public static LubSource Open(string path)
        {
            if (Directory.Exists(path))
                return new LubSource(path, false, null);

            if (!File.Exists(path))
                throw new FileNotFoundException($"경로를 찾을 수 없습니다: {path}");

            var grf = new GrfHolder(path);
            if (!grf.IsOpened)
            {
                grf.Close();
                throw new Exception($"GRF를 열 수 없습니다: {Path.GetFileName(path)}");
            }
            return new LubSource(path, true, grf);
        }

        /// <summary>파일 이름(확장자 포함)으로 내부 전체 경로를 찾는다. 없으면 null.</summary>
        public string? Locate(string fileName)
        {
            if (IsGrf)
            {
                var entry = FindEntry(fileName);
                return entry?.RelativePath;
            }

            // 폴더: 우선 바로 아래, 없으면 하위 전체 탐색
            string direct = Path.Combine(RootPath, fileName);
            if (File.Exists(direct)) return direct;

            foreach (var f in Directory.EnumerateFiles(RootPath, "*.lub", SearchOption.AllDirectories))
                if (string.Equals(Path.GetFileName(f), fileName, StringComparison.OrdinalIgnoreCase))
                    return f;

            // .lub 이 아니라 .lua 로 풀어둔 경우도 허용
            string luaName = Path.ChangeExtension(fileName, ".lua");
            foreach (var f in Directory.EnumerateFiles(RootPath, "*.lua", SearchOption.AllDirectories))
                if (string.Equals(Path.GetFileName(f), luaName, StringComparison.OrdinalIgnoreCase))
                    return f;

            return null;
        }

        private FileEntry? FindEntry(string fileName)
        {
            string needle = "\\" + fileName.ToLowerInvariant();
            foreach (FileEntry e in _grf!.FileTable.Entries)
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

        /// <summary>파일 내용을 읽는다. 못 찾으면 null.</summary>
        public byte[]? Read(string fileName, out string? foundPath)
        {
            foundPath = Locate(fileName);
            if (foundPath == null) return null;

            if (!IsGrf)
                return File.ReadAllBytes(foundPath);

            var entry = FindEntry(fileName)!;
            try
            {
                return entry.GetDecompressedData();
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"'{fileName}' 추출 실패 - 이 GRF는 암호화되어 있을 수 있습니다.\n" +
                    $"({ex.Message})\n" +
                    "→ 암호화되지 않은 패치 GRF를 고르거나, 파일을 폴더로 추출한 뒤 폴더를 선택하세요.", ex);
            }
        }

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
            if (IsGrf)
            {
                foreach (FileEntry e in _grf!.FileTable.Entries)
                    if (e.RelativePath.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 &&
                        e.RelativePath.EndsWith(".lub", StringComparison.OrdinalIgnoreCase))
                        result.Add(e.RelativePath);
            }
            else if (Directory.Exists(RootPath))
            {
                foreach (var f in Directory.EnumerateFiles(RootPath, "*.lub", SearchOption.AllDirectories))
                    if (Path.GetFileName(f).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                        result.Add(f);
            }
            return result.OrderBy(x => x).ToList();
        }

        public void Dispose()
        {
            try { _grf?.Close(); } catch { /* ignore */ }
        }
    }
}
