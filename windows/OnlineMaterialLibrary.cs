using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace QiaoZi
{
    internal sealed class OnlineMaterial
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Category;
        public readonly PracticeLanguage Language;
        public readonly string Digest;

        public OnlineMaterial(string id, string title, string category, PracticeLanguage language, string digest)
        {
            Id = id;
            Title = title;
            Category = category;
            Language = language;
            Digest = digest;
        }

        public string Key { get { return Languages.Code(Language) + "/" + Id; } }
        public string RelativePath { get { return Key + ".json"; } }
    }

    internal sealed class OnlineMaterialLibrary
    {
        public const string DefaultProxyPrefix = "https://gh-proxy.com/";
        private const string CatalogFile = "index.json";
        private const int CatalogLimit = 1024 * 1024;
        private const int MaterialLimit = 4 * 1024 * 1024;
        private static readonly Uri Source = new Uri("https://raw.githubusercontent.com/YuqiPlus/ReiboType/main/materials/");
        private static readonly Regex Slug = new Regex(@"\A[a-z0-9](?:[a-z0-9-]{0,78}[a-z0-9])?\z", RegexOptions.CultureInvariant);
        private static readonly Regex Sha256 = new Regex(@"\A[a-fA-F0-9]{64}\z", RegexOptions.CultureInvariant);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string directory;
        private readonly Func<Uri, int, int, byte[]> fetch;
        private string proxyPrefix = DefaultProxyPrefix;
        public bool LastFetchUsedProxy { get; private set; }

        public OnlineMaterialLibrary(string directory, Func<Uri, int, int, byte[]> fetch = null)
        {
            this.directory = directory;
            this.fetch = fetch ?? Download;
        }

        public string ProxyPrefix
        {
            get { return proxyPrefix; }
            set { proxyPrefix = NormalizeProxyPrefix(value); }
        }

        public static string NormalizeProxyPrefix(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0)
                return "";

            Uri uri;
            if (value.Length > 1024 || value.Any(Char.IsControl) || value.IndexOf('\\') >= 0 ||
                !Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                String.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new ArgumentException("请输入 HTTPS 备用前缀，例如 " + DefaultProxyPrefix + "。留空可关闭备用地址。");
            return uri.AbsoluteUri.TrimEnd('/') + "/";
        }

        public OnlineMaterial[] ReadCatalog()
        {
            return ReadCache(Path.Combine(directory, CatalogFile), CatalogLimit, ParseCatalog) ?? new OnlineMaterial[0];
        }

        public OnlineMaterial[] RefreshCatalog()
        {
            OnlineMaterial[] fresh = ReadOnline(CatalogFile, CatalogLimit, ParseCatalog);
            var keys = new HashSet<string>(fresh.Select(item => item.Key), StringComparer.Ordinal);
            OnlineMaterial[] catalog = fresh.Concat(ReadCatalog().Where(item => !keys.Contains(item.Key)
                && HasDownload(item))).ToArray();
            byte[] bytes = Utf8.GetBytes(new JavaScriptSerializer { MaxJsonLength = CatalogLimit }.Serialize(new
            {
                version = 1,
                items = catalog.Select(item => new
                {
                    id = item.Id, title = item.Title, category = item.Category,
                    language = Languages.Code(item.Language), sha256 = item.Digest
                }).ToArray()
            }));
            if (bytes.Length > CatalogLimit)
                throw new InvalidDataException("在线目录过大。");
            WriteCache(Path.Combine(directory, CatalogFile), bytes);
            return catalog;
        }

        public bool HasDownload(OnlineMaterial entry)
        {
            return File.Exists(CachePath(entry));
        }

        public MaterialContent GetMaterial(OnlineMaterial entry)
        {
            string path = CachePath(entry);
            byte[] cached = ReadCache(path, MaterialLimit, bytes => bytes);
            MaterialContent previous = cached == null ? null : TryParseMaterial(entry, cached);
            if (previous != null && String.Equals(Digest(cached), entry.Digest, StringComparison.OrdinalIgnoreCase))
                return previous;

            try
            {
                var downloaded = ReadOnline(entry.RelativePath, MaterialLimit, bytes =>
                {
                    if (!String.Equals(Digest(bytes), entry.Digest, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("素材内容与目录版本不一致，请刷新在线目录后再试。");
                    MaterialContent material = ParseMaterial(entry, bytes);
                    if (material.Title != entry.Title || material.Category != entry.Category)
                        throw new InvalidDataException("素材标题或分类与在线目录不一致。");
                    return new { Bytes = bytes, Content = material };
                });
                WriteCache(path, downloaded.Bytes);
                return downloaded.Content;
            }
            catch (WebException)
            {
                if (previous != null)
                    return previous;
                throw;
            }
            catch (IOException)
            {
                if (previous != null)
                    return previous;
                throw;
            }
            catch (InvalidDataException)
            {
                if (previous != null)
                    return previous;
                throw;
            }
        }

        private string CachePath(OnlineMaterial entry)
        {
            return Path.Combine(directory, "downloads", Languages.Code(entry.Language), "material-" + entry.Id + ".json");
        }

        private T ReadOnline<T>(string relativePath, int limit, Func<byte[], T> parse)
        {
            var direct = new Uri(Source, relativePath);
            string prefix = ProxyPrefix;
            LastFetchUsedProxy = false;
            try { return parse(fetch(direct, limit, prefix.Length == 0 ? 8000 : 4500)); }
            catch (Exception error)
            {
                if (prefix.Length == 0 || !(error is WebException || error is IOException || error is InvalidDataException))
                    throw;
            }

            var fallback = new Uri(prefix + direct.AbsoluteUri);
            T result = parse(fetch(fallback, limit, 8000));
            LastFetchUsedProxy = true;
            return result;
        }

        private static OnlineMaterial[] ParseCatalog(byte[] bytes)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = CatalogLimit };
            Dictionary<string, object> root;
            try
            {
                root = serializer.DeserializeObject(Utf8.GetString(bytes).TrimStart('\uFEFF')) as Dictionary<string, object>;
            }
            catch (ArgumentException error) { throw new InvalidDataException("在线素材目录格式有误。", error); }
            catch (InvalidOperationException error) { throw new InvalidDataException("在线素材目录格式有误。", error); }
            object version, list;
            var items = root != null && root.TryGetValue("version", out version) && Object.Equals(version, 1)
                && root.TryGetValue("items", out list) ? list as object[] : null;
            if (items == null)
                throw new InvalidDataException("在线素材目录格式有误。");

            var result = new List<OnlineMaterial>(items.Length);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (object item in items)
            {
                var row = item as Dictionary<string, object>;
                string id = CatalogText(row, "id");
                string digest = CatalogText(row, "sha256");
                string languageCode = CatalogText(row, "language");
                PracticeLanguage language;
                if (!Slug.IsMatch(id) || !Sha256.IsMatch(digest) ||
                    !Languages.TryFromCode(languageCode, out language) || Languages.Code(language) != languageCode)
                    throw new InvalidDataException("在线目录中的编号、语言或校验值有误。");
                var entry = new OnlineMaterial(id, CatalogText(row, "title"), CatalogText(row, "category"), language, digest);
                if (!keys.Add(entry.Key))
                    throw new InvalidDataException("在线目录中存在重复的素材编号。");
                result.Add(entry);
            }
            return result.ToArray();
        }

        private static string CatalogText(Dictionary<string, object> row, string name)
        {
            object value;
            string text = row != null && row.TryGetValue(name, out value) ? value as string : null;
            if (String.IsNullOrWhiteSpace(text) || text.Length > 160 || text.Any(Char.IsControl))
                throw new InvalidDataException("在线目录中的 " + name + " 无效。");
            return text.Trim();
        }

        private static MaterialContent ParseMaterial(OnlineMaterial entry, byte[] bytes)
        {
            List<Article[]> pack;
            try { pack = MaterialImport.ParsePack(Utf8.GetString(bytes).TrimStart('\uFEFF')); }
            catch (DecoderFallbackException error) { throw new InvalidDataException("素材文件不是有效的 UTF-8 文本。", error); }
            if (pack.Count != 1 || Languages.ForArticle(pack[0][0]) != entry.Language)
                throw new InvalidDataException("在线素材文件须包含一篇与目录语言一致的练习。");
            return MaterialContent.Group(pack[0]).Single();
        }

        private static MaterialContent TryParseMaterial(OnlineMaterial entry, byte[] bytes)
        {
            try { return ParseMaterial(entry, bytes); }
            catch (InvalidDataException) { return null; }
        }

        private static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private static T ReadCache<T>(string path, int limit, Func<byte[], T> parse) where T : class
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    return parse(ReadLimited(stream, limit));
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (InvalidDataException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static void WriteCache(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                {
                    try { File.Move(temporary, path); }
                    catch (IOException)
                    {
                        if (!File.Exists(path))
                            throw;
                        File.Replace(temporary, path, null);
                    }
                }
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        internal static byte[] Download(Uri address, int limit, int timeout)
        {
            // The legacy Framework target needs an explicit protocol for GitHub HTTPS.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.AllowAutoRedirect = false;
            request.UserAgent = "ReiboType";
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new InvalidDataException("在线素材地址返回了意外的响应。");
                    if (response.ContentLength > limit)
                        throw new InvalidDataException("在线文件超过大小限制。");
                    using (Stream stream = response.GetResponseStream())
                        return ReadLimited(stream, limit);
                }
            }
            catch (WebException error)
            {
                if (error.Response != null)
                    error.Response.Close();
                throw;
            }
        }

        private static byte[] ReadLimited(Stream stream, int limit)
        {
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (output.Length + count > limit)
                        throw new InvalidDataException("在线文件超过大小限制。");
                    output.Write(buffer, 0, count);
                }
                return output.ToArray();
            }
        }
    }
}
