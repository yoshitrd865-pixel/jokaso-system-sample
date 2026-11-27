using SampleJokaso.Api.Auth;
using SampleJokaso.Core.Entities;

namespace SampleJokaso.Api.Services
{
    /// <summary>
    /// 元請けからの依頼の写真の置き場所：データ用ディスクの photos/requests/依頼Id/。
    /// photos の下なので、R2（社外）へのバックアップにも、いっしょに入る。
    /// </summary>
    public class RequestPhotoStore
    {
        private readonly string _root;

        public RequestPhotoStore(IConfiguration config)
        {
            _root = Path.Combine(TokenService.DataDirectory(config), "photos", "requests");
        }

        public string PathOf(ClientRequestPhoto p) => Path.Combine(_root, p.ClientRequestId.ToString(), p.FileName);

        public async Task<string> SaveAsync(int requestId, byte[] jpeg)
        {
            var dir = Path.Combine(_root, requestId.ToString());
            Directory.CreateDirectory(dir);
            var name = Guid.NewGuid().ToString("N") + ".jpg";
            await File.WriteAllBytesAsync(Path.Combine(dir, name), jpeg);
            return name;
        }

        public void Delete(ClientRequestPhoto p)
        {
            try { var path = PathOf(p); if (File.Exists(path)) File.Delete(path); }
            catch { /* ファイルが消せなくても、記録の削除は続ける */ }
        }
    }
}
