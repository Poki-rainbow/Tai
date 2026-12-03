using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Core.Librarys.Browser.Favicon
{
    public class FaviconDownloader
    {
        private const int MaxUrlLength = 4096;
        private const int FailureCacheCapacity = 512;
        private static readonly TimeSpan FailureCacheLifetime = TimeSpan.FromHours(6);
        private static readonly object _downloadLocker = new object();
        private static readonly Dictionary<string, DateTime> _failedUrls = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, Task<string>> _downloads = new Dictionary<string, Task<string>>();
        private static readonly HttpClient _client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 4 * 1024 * 1024
        };

        /// <summary>
        /// 下载文件
        /// </summary>
        /// <param name="url_">文件远程地址</param>
        /// <param name="saveName_">未识别图标扩展名时使用的参考文件名</param>
        public static Task<string> DownloadAsync(string url_, string saveName_)
        {
            if (string.IsNullOrEmpty(url_) || url_.Length > MaxUrlLength ||
                !Uri.TryCreate(url_, UriKind.Absolute, out var uri) ||
                !uri.IsWellFormedOriginalString() ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return Task.FromResult(string.Empty);
            }

            //  暂时不支持 SVG 图标，尝试获取 PNG。
            if (uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                var builder = new UriBuilder(uri);
                builder.Path = builder.Path.Substring(0, builder.Path.Length - 4) + ".png";
                uri = builder.Uri;
            }

            string url = uri.GetLeftPart(UriPartial.Query);
            string extension = uri.AbsolutePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) ||
                (!uri.AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                    saveName_ != null && saveName_.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                ? ".ico" : ".png";

            string fileName;
            using (var sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(url));
                fileName = BitConverter.ToString(hash, 0, 16).Replace("-", string.Empty) + extension;
            }
            string savePath = Path.Combine(FileHelper.GetRootDirectory(), "WebFavicons", fileName);

            lock (_downloadLocker)
            {
                if (_downloads.TryGetValue(savePath, out var download))
                {
                    return download;
                }
                if (_failedUrls.TryGetValue(url, out var expires))
                {
                    if (expires > DateTime.UtcNow)
                    {
                        return Task.FromResult(string.Empty);
                    }
                    _failedUrls.Remove(url);
                }

                download = Task.Run(() => DownloadFileAsync(uri, url, savePath));
                _downloads.Add(savePath, download);
                return download;
            }
        }

        private static async Task<string> DownloadFileAsync(Uri uri, string url, string savePath)
        {
            string temporaryPath = null;
            try
            {
                if (File.Exists(savePath) && new FileInfo(savePath).Length > 0)
                {
                    return savePath;
                }

                byte[] content = await _client.GetByteArrayAsync(uri).ConfigureAwait(false);
                if (content.Length == 0)
                {
                    throw new IOException("下载的图标文件为空。");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                temporaryPath = savePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temporaryPath, content);

                if (File.Exists(savePath))
                {
                    File.Replace(temporaryPath, savePath, null);
                }
                else
                {
                    File.Move(temporaryPath, savePath);
                }
                temporaryPath = null;
                return savePath;
            }
            catch (Exception ex)
            {
                if (RememberFailure(url))
                {
                    Logger.Warn($"下载图标失败，{ex.Message}");
                }
                return string.Empty;
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                lock (_downloadLocker)
                {
                    _downloads.Remove(savePath);
                }
            }
        }

        private static bool RememberFailure(string url)
        {
            lock (_downloadLocker)
            {
                DateTime now = DateTime.UtcNow;
                if (_failedUrls.TryGetValue(url, out var expires) && expires > now)
                {
                    return false;
                }
                if (_failedUrls.Count >= FailureCacheCapacity && !_failedUrls.ContainsKey(url))
                {
                    _failedUrls.Remove(_failedUrls.OrderBy(item => item.Value).First().Key);
                }
                _failedUrls[url] = now.Add(FailureCacheLifetime);
                return true;
            }
        }
    }
}
