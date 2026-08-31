namespace ItemDbGenerator
{
    /// <summary>
    /// lub 한 개를 가져오는 공통 경로.
    ///
    /// 1) 사용자가 ②에서 [찾기]로 직접 고른 파일이 있으면 그걸 쓴다.
    /// 2) 없으면 GRF 나 data 폴더에서 파일명으로 찾는다.
    ///
    /// 폴더 탐색은 하위 전체를 훑기 때문에, 직접 지정이 항상 우선이다.
    /// </summary>
    public static class SourceFile
    {
        /// <summary>실패 원인. 못 읽었을 때만 채워진다.</summary>
        public static string LastError = "";

        public static byte[]? Read(string explicitPath, string container,
                                   string[] names, out string? foundPath)
        {
            LastError = "";
            if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
            {
                foundPath = explicitPath;
                return File.ReadAllBytes(explicitPath);
            }

            foundPath = null;
            if (string.IsNullOrWhiteSpace(container))
            {
                LastError = "GRF/폴더가 지정되지 않았습니다.";
                return null;
            }

            try
            {
                using (var src = CostumeDbGenerator.LubSource.Open(container))
                {
                    string? dummy;
                    return src.ReadAny(names, out foundPath, out dummy);
                }
            }
            catch (Exception ex) { LastError = ex.Message; return null; }
        }
    }
}
