using System.IO.Compression;
using System.Text;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// APK（ZIP）の中の AndroidManifest.xml（Android独自のバイナリXML）から、パッケージ名・版の番号（versionCode）・版の名前を読む。
    /// アプリの中の「更新があります」の知らせは、この番号を、端末のアプリの番号と比べて出す。
    /// 読めなければ null（アップロードは止めない。ただし、知らせは出ない）。
    /// </summary>
    public static class ApkManifestReader
    {
        public record Info(string Package, long VersionCode, string VersionName);

        private const int ResVersionCode = 0x0101021b;
        private const int ResVersionName = 0x0101021c;
        private const uint NoValue = 0xFFFFFFFF;

        public static Info? TryRead(string apkPath)
        {
            try
            {
                using var zip = ZipFile.OpenRead(apkPath);
                var entry = zip.GetEntry("AndroidManifest.xml");
                if (entry == null || entry.Length > 8 * 1024 * 1024) return null;
                using var ms = new MemoryStream();
                using (var s = entry.Open()) s.CopyTo(ms);
                return Parse(ms.ToArray());
            }
            catch { return null; }
        }

        public static Info? Parse(byte[] d)
        {
            try { return ParseCore(d); }
            catch { return null; }   // 形がおかしいときは、読めなかったことにする
        }

        private static Info? ParseCore(byte[] d)
        {
            if (d.Length < 8 || U16(d, 0) != 0x0003) return null;
            var pos = U16(d, 2);
            var strings = Array.Empty<string>();
            var resMap = Array.Empty<uint>();
            while (pos + 8 <= d.Length)
            {
                int type = U16(d, pos), hdr = U16(d, pos + 2);
                var size = U32(d, pos + 4);
                if (size < 8 || pos + (long)size > d.Length) return null;
                if (type == 0x0001) strings = ReadStrings(d, pos);
                else if (type == 0x0180)
                {
                    var n = (int)((size - hdr) / 4);
                    resMap = new uint[n];
                    for (var i = 0; i < n; i++) resMap[i] = U32(d, pos + hdr + 4 * i);
                }
                else if (type == 0x0102)
                {
                    // 最初の開始タグ（manifest）の、属性を読む
                    var body = pos + hdr;
                    var nameIdx = (int)U32(d, body + 4);
                    if (Str(strings, nameIdx) != "manifest") return null;
                    int attrStart = U16(d, body + 8), attrSize = U16(d, body + 10), attrCount = U16(d, body + 12);
                    string package = "", versionName = "";
                    long versionCode = -1;
                    for (var i = 0; i < attrCount; i++)
                    {
                        var a = body + attrStart + i * attrSize;
                        var ns = U32(d, a);
                        var an = (int)U32(d, a + 4);
                        var raw = U32(d, a + 8);
                        int dataType = d[a + 15];
                        var data = U32(d, a + 16);
                        var res = an >= 0 && an < resMap.Length ? resMap[an] : 0u;
                        var name = Str(strings, an);
                        if (name == "versionCode" || res == ResVersionCode)
                        {
                            if (dataType == 0x10 || dataType == 0x11) versionCode = (int)data;
                        }
                        else if (name == "versionName" || res == ResVersionName)
                        {
                            versionName = raw != NoValue ? Str(strings, (int)raw) : (dataType == 0x03 ? Str(strings, (int)data) : "");
                        }
                        else if (name == "package" && ns == NoValue)
                        {
                            package = raw != NoValue ? Str(strings, (int)raw) : (dataType == 0x03 ? Str(strings, (int)data) : "");
                        }
                    }
                    return versionCode >= 0 ? new Info(package, versionCode, versionName) : null;
                }
                pos += (int)size;
            }
            return null;
        }

        private static string Str(string[] s, int i) => i >= 0 && i < s.Length ? s[i] : "";

        private static string[] ReadStrings(byte[] d, int pos)
        {
            var hdr = U16(d, pos + 2);
            var count = (int)U32(d, pos + 8);
            var flags = U32(d, pos + 16);
            var stringsStart = (int)U32(d, pos + 20);
            var utf8 = (flags & 0x100) != 0;
            var res = new string[count];
            for (var i = 0; i < count; i++)
            {
                var p = pos + stringsStart + (int)U32(d, pos + hdr + 4 * i);
                if (utf8)
                {
                    SkipLen8(d, ref p);                    // 文字数
                    var bytes = ReadLen8(d, ref p);        // バイト数
                    res[i] = Encoding.UTF8.GetString(d, p, bytes);
                }
                else
                {
                    int len = U16(d, p); p += 2;
                    if ((len & 0x8000) != 0) { len = ((len & 0x7FFF) << 16) | U16(d, p); p += 2; }
                    res[i] = Encoding.Unicode.GetString(d, p, len * 2);
                }
            }
            return res;
        }

        private static void SkipLen8(byte[] d, ref int p) { ReadLen8(d, ref p); }

        private static int ReadLen8(byte[] d, ref int p)
        {
            int b = d[p++];
            if ((b & 0x80) != 0) b = ((b & 0x7F) << 8) | d[p++];
            return b;
        }

        private static int U16(byte[] d, int i) => d[i] | (d[i + 1] << 8);
        private static uint U32(byte[] d, int i) => (uint)(d[i] | (d[i + 1] << 8) | (d[i + 2] << 16) | (d[i + 3] << 24));
    }
}
