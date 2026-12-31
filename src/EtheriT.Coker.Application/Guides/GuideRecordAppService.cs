using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.Guides;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EtheriT.Coker.Application.Guides;

/// <summary>目前登入帳號的操作教學紀錄。</summary>
public sealed class GuideRecordAppService(CokerDbContext db, LoginUserData user)
{
    private static readonly TimeSpan RemindAfter = TimeSpan.FromHours(24);
    // 有「第一次使用」詢問的教學；新增時在這裡登記。
    private static readonly HashSet<string> Keys = ["canvas"];

    public async Task<GuideRecordStateDto> GetStateAsync(string? key)
    {
        var userId = await user.GetUserId();
        if (userId == 0 || key == null || !Keys.Contains(key)) return new GuideRecordStateDto();
        var record = await db.UserGuideRecords.AsNoTracking()
            .FirstOrDefaultAsync(item => item.FK_UserId == userId && item.GuideKey == key);
        return new GuideRecordStateDto
        {
            ShouldAsk = record == null
                || record.Status == UserGuideStatus.下次再提醒 && (record.RemindTime == null || record.RemindTime <= DateTime.Now)
        };
    }

    public async Task<ResponseMessageDto> SaveAsync(GuideRecordSaveDto input)
    {
        UserGuideStatus? status = input.Status switch
        {
            "Learned" => UserGuideStatus.學過,
            "Later" => UserGuideStatus.下次再提醒,
            "Never" => UserGuideStatus.不需要提醒,
            _ => null
        };
        var userId = await user.GetUserId();
        if (userId == 0 || status == null || !Keys.Contains(input.Key)) return new ResponseMessageDto { Error = "資料不正確。" };

        var record = await db.UserGuideRecords
            .FirstOrDefaultAsync(item => item.FK_UserId == userId && item.GuideKey == input.Key);
        if (record == null)
        {
            record = new UserGuideRecord { FK_UserId = userId, GuideKey = input.Key };
            db.UserGuideRecords.Add(record);
        }
        record.Status = status.Value;
        record.RemindTime = status == UserGuideStatus.下次再提醒 ? DateTime.Now.Add(RemindAfter) : null;
        await user.SaveChanges(record);
        return new ResponseMessageDto { Success = true };
    }
}
