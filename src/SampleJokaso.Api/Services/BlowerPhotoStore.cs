using SampleJokaso.Api.Auth;
using SampleJokaso.Core.Entities;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// ブロワー案件の写真ファイルの置き場所。データベースと同じ場所（Render では永続ディスクの /var/data）の photos フォルダ。
    /// 再デプロイしても消えず、自動バックアップの対象にもできる。
    /// </summary>
    public class BlowerPhotoStore
    {
        private readonly string _root;

        public BlowerPhotoStore(IConfiguration config)
        {
            _root = Path.Combine(TokenService.DataDirectory(config), "photos");
        }

        public string PathOf(BlowerCasePhoto p) => Path.Combine(_root, p.BlowerCaseId.ToString(), p.FileName);

        public async Task<string> SaveAsync(int caseId, byte[] jpeg)
        {
            var dir = Path.Combine(_root, caseId.ToString());
            Directory.CreateDirectory(dir);
            var name = Guid.NewGuid().ToString("N") + ".jpg";
            await File.WriteAllBytesAsync(Path.Combine(dir, name), jpeg);
            return name;
        }

        public void Delete(BlowerCasePhoto p)
        {
            try { var path = PathOf(p); if (File.Exists(path)) File.Delete(path); }
            catch { /* ファイルが消せなくても、記録の削除は続ける */ }
        }

        public byte[]? Read(BlowerCasePhoto p)
        {
            var path = PathOf(p);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        /// <summary>JPEG の先頭（FF D8）か。写真以外のファイルを受け付けないための確認</summary>
        public static bool LooksLikeJpeg(byte[] data) => data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8;
    }
}
