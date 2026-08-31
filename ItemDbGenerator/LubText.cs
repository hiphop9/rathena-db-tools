using System.Text;
using GRF.FileFormats.LubFormat;

namespace ItemDbGenerator
{
    /// <summary>lub 바이트를 lua 텍스트로. 바이트코드면 디컴파일한다.</summary>
    public static class LubText
    {
        public static string Read(byte[] data)
        {
            if (data.Length > 4 && data[0] == 0x1B && data[1] == (byte)'L' &&
                data[2] == (byte)'u' && data[3] == (byte)'a')
                return new Lub(data).Decompile();
            return Encoding.GetEncoding(949).GetString(data);
        }
    }
}
