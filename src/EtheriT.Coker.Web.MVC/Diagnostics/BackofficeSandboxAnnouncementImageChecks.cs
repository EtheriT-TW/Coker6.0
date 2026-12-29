using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Shared.Announcement;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Directory = System.IO.Directory;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task AnnouncementImageCleanup(BackofficeSandbox box)
    {
        var directory = Path.Combine(box.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "announcement-images");
        var old = DateTime.UtcNow.AddDays(-AnnouncementImageCleanupWorking.RetentionDays - 1);
        string Image(char digit, string extension = ".png") => new string(digit, 32) + extension;
        string Url(string fileName) => $"{AnnouncementFiles.RequestPath}/{fileName}";
        AnnouncementImageCleanupWorking Worker() => new(box.Db,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AnnouncementFiles.SettingKey] = directory
            }).Build(),
            NullLogger<AnnouncementImageCleanupWorking>.Instance);

        // 資料夾不存在時略過，也不自行建立
        await Worker().CleanupAsync();
        Require(!Directory.Exists(directory), "Cleanup must not create a missing image folder.");

        Directory.CreateDirectory(directory);
        var shared = Image('a');
        var draft = Image('b', ".jpg");
        var background = Image('c', ".webp");
        var removed = Image('d');
        var unused = Image('e');
        var recent = Image('f');
        const string unrelated = "manual.png";
        foreach (var fileName in new[] { shared, draft, background, removed, unused, recent, unrelated })
        {
            var path = Path.Combine(directory, fileName);
            await File.WriteAllTextAsync(path, "fixture-only");
            if (fileName != recent)
                File.SetLastWriteTimeUtc(path, old);
        }

        SystemAnnouncement Announcement(string content, SystemAnnouncementStatusEnum status, bool deleted = false) =>
            new() { Title = "檢測", Content = content, PublishDate = DateTime.Today, Status = status, IsDeleted = deleted };
        var first = Announcement($"<p><img src=\"{Url(shared)}\"></p>", SystemAnnouncementStatusEnum.發佈);
        box.Db.SystemAnnouncements.AddRange(
            first,
            Announcement($"<p><img src=\"{Url(shared)}\"></p>", SystemAnnouncementStatusEnum.發佈),
            Announcement($"<p><img src=\"{Url(draft)}\"></p>", SystemAnnouncementStatusEnum.草稿),
            Announcement($"<style>.a {{ background: url(\"{Url(background)}\") }}</style><p>文字</p>", SystemAnnouncementStatusEnum.發佈),
            Announcement($"<p><img src=\"{Url(removed)}\"></p>", SystemAnnouncementStatusEnum.發佈, deleted: true));
        await box.Db.SaveChangesAsync();

        bool Exists(string fileName) => File.Exists(Path.Combine(directory, fileName));
        await Worker().CleanupAsync();
        Require(!Exists(unused), "An old image that no announcement uses must be deleted.");
        Require(Exists(shared) && Exists(draft) && Exists(background) && Exists(removed),
            "Images used by published, draft, CSS or soft-deleted announcements must remain.");
        Require(Exists(recent) && Exists(unrelated), "Recent uploads and files not created by announcements must remain.");

        // 共用的圖片從其中一則移除後，另一則還在用就不能刪
        first.Content = "<p>已移除圖片</p>";
        await box.Db.SaveChangesAsync();
        await Worker().CleanupAsync();
        Require(Exists(shared), "A shared image must remain while another announcement uses it.");

        foreach (var item in box.Db.SystemAnnouncements.Where(item => item.Content.Contains(shared)))
            item.Content = "<p>已移除圖片</p>";
        await box.Db.SaveChangesAsync();
        await Worker().CleanupAsync();
        Require(!Exists(shared) && Exists(draft), "A shared image must be deleted only after its last use is removed.");
    }
}
