// net48에서 record, init 키워드 사용을 위한 폴리필
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace RuneDbGenerator
{
    internal static class DictExtensions
    {
        public static TValue GetValueOrDefault<TKey, TValue>(
            this System.Collections.Generic.Dictionary<TKey, TValue> dict,
            TKey key, TValue defaultValue = default!)
        {
            return dict.TryGetValue(key, out var val) ? val : defaultValue;
        }
    }
}
