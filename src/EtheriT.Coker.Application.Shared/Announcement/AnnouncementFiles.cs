using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace EtheriT.Coker.Application.Shared.Announcement
{
    /// <summary>
    /// 公告圖片：Platform 上傳、MVC 後台顯示，兩站把 VirtualDirectory:Announcements 指到同一個資料夾，
    /// 並用同一個相對網址讀取，資料庫只存相對路徑，換網域不用改內容。
    /// </summary>
    public static class AnnouncementFiles
    {
        public const string RequestPath = "/announcement-files";
        public const string SettingKey = "VirtualDirectory:Announcements";

        /// <summary>白名單：只有這些副檔名可以上傳與讀取。SVG 可以夾帶 script，不開放。</summary>
        public static readonly IReadOnlyDictionary<string, string> ImageTypes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [".jpg"] = "image/jpeg",
                [".png"] = "image/png",
                [".gif"] = "image/gif",
                [".webp"] = "image/webp",
                [".avif"] = "image/avif"
            };

        // 上傳時產生的檔名：內容雜湊值的前 32 個十六進位字元＋白名單副檔名
        private static readonly Regex FileNamePattern = new(
            @"[0-9a-f]{32}\.(?:jpg|png|gif|webp|avif)(?![0-9a-z])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>內容用到的公告圖片檔名；img、style 標籤與 style 屬性都會找到。</summary>
        public static IEnumerable<string> FindFileNames(string? content) =>
            FileNamePattern.Matches(content ?? string.Empty).Select(match => match.Value);

        /// <summary>是不是公告上傳產生的檔案；資料夾內的其他檔案一律不處理。</summary>
        public static bool IsImageFileName(string fileName)
        {
            var match = FileNamePattern.Match(fileName);
            return match.Success && match.Length == fileName.Length;
        }

        /// <summary>沒有設定或不是完整路徑時回傳 null。</summary>
        public static string? GetDirectory(IConfiguration configuration)
        {
            var directory = configuration[SettingKey];
            return !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory) ? directory : null;
        }

        public static void UseAnnouncementFiles(this IApplicationBuilder app, IConfiguration configuration, ILogger logger)
        {
            var fileProvider = new AnnouncementFileProvider(configuration, logger);
            // 啟動時先開一次，設定有問題會馬上寫進記錄
            fileProvider.Open();

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = fileProvider,
                RequestPath = RequestPath,
                // 不在白名單的檔案一律當作不存在
                ContentTypeProvider = new FileExtensionContentTypeProvider(
                    new Dictionary<string, string>(ImageTypes, StringComparer.OrdinalIgnoreCase)),
                OnPrepareResponse = context =>
                {
                    // 檔名是內容的雜湊值，內容不會變，可以長期快取
                    context.Context.Response.Headers["Cache-Control"] = "public,max-age=31536000,immutable";
                    context.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                }
            });
        }

        /// <summary>
        /// 每次讀取都依目前的設定找資料夾，與上傳一致；改了路徑不必重新啟動網站。
        /// </summary>
        private sealed class AnnouncementFileProvider(IConfiguration configuration, ILogger logger) : IFileProvider
        {
            private sealed record Source(string? Directory, IFileProvider Files);

            private volatile Source? _source;

            public IFileInfo GetFileInfo(string subpath) => Open().GetFileInfo(subpath);

            public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

            public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

            public IFileProvider Open()
            {
                var directory = GetDirectory(configuration);
                var source = _source;
                if (source is not null && source.Directory == directory)
                {
                    return source.Files;
                }

                if (directory is null)
                {
                    logger.LogWarning("{SettingKey} 未設定或不是完整路徑，公告圖片無法使用", SettingKey);
                    _source = new Source(null, new NullFileProvider());
                    return _source.Files;
                }

                try
                {
                    System.IO.Directory.CreateDirectory(directory);
                    var files = new PhysicalFileProvider(directory);
                    _source = new Source(directory, files);
                    logger.LogInformation("公告圖片資料夾：{Directory}", directory);
                    return files;
                }
                catch (Exception ex)
                {
                    // 只影響公告圖片，不能讓整個網站無法啟動；不記住失敗，權限修好後下次讀取就會恢復
                    logger.LogError(ex, "公告圖片資料夾無法使用：{Directory}", directory);
                    return new NullFileProvider();
                }
            }
        }
    }
}
