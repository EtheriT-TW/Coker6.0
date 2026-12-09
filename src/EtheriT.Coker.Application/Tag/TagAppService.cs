using DevExpress.XtraCharts.Native;
using DevExtreme.AspNet.Data;
using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.Tag;
using EtheriT.Coker.Application.Shared.Tag;
using EtheriT.Coker.Application.Shared.JsonObject;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Org.BouncyCastle.Asn1.X509;
using System.Linq;
using System.Security.Cryptography;

namespace EtheriT.Coker.Application.Tag
{
    public class TagAppService : ITagAppService
    {
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly StringHandler stringHandler;
        private readonly IConfiguration configuration;
        private readonly IWebsiteCacheStateAppService websiteCacheStateAppService;
        public TagAppService(
            CokerDbContext db,
            LoginUserData loginUserData,
            StringHandler stringHandler,
            IConfiguration configuration,
            IWebsiteCacheStateAppService websiteCacheStateAppService
        )
        {
            this.db = db;
            this.loginUserData = loginUserData;
            this.stringHandler = stringHandler;
            this.configuration = configuration;
            this.websiteCacheStateAppService = websiteCacheStateAppService;
        }
        public async Task<ResponseMessageDto> TagAddUp(DevExpressDto dto)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };
            var data = JsonConvert.DeserializeObject<TagGetAllListDto>(dto.Values);
            // DevExtreme 更新時只送出有改的欄位，用 JObject 判斷哪些欄位真的有帶，避免把沒改的欄位洗成預設值。
            var values = Newtonsoft.Json.Linq.JObject.Parse(string.IsNullOrWhiteSpace(dto.Values) ? "{}" : dto.Values);
            bool HasValue(string name) => values.Property(name, StringComparison.OrdinalIgnoreCase) != null;
            static string? NormalizeBrandName(string? value)
            {
                var text = value?.Trim();
                if (string.IsNullOrEmpty(text)) return null;
                return text.Length > 100 ? text.Substring(0, 100) : text;
            }

            try
            {
                long usetId = await loginUserData.GetUserId();
                long webid = await loginUserData.GetWebsiteId();
                var db_t = new Core.Models.Tag();

                if (data != null)
                {
                    var titleChanged = HasValue(nameof(TagGetAllListDto.Title));
                    db_t = titleChanged
                        ? db.Tags.Where(e => e.FK_WebsiteId == webid && e.Title == data.Title && e.Id != (dto.Key ?? 0)).FirstOrDefault()
                        : null;
                    if (dto.Key == null && db_t == null)
                    {
                        Core.Models.Tag t = new Core.Models.Tag
                        {
                            FK_WebsiteId = webid,
                            Title = data.Title,
                            IsBrand = data.IsBrand,
                            BrandName = NormalizeBrandName(data.BrandName),
                            CreatorUserId = usetId,
                        };
                        db.Tags.Add(t);
                        db.SaveChanges();
                    }
                    else if (db_t != null)
                    {
                        output.Success = false;
                        output.Message = "標籤名稱已存在";
                    }
                    else
                    {
                        db_t = db.Tags.Where(e => e.Id == dto.Key).FirstOrDefault();

                        if (db_t != null)
                        {
                            if (titleChanged) db_t.Title = data.Title;
                            if (HasValue(nameof(TagGetAllListDto.IsBrand))) db_t.IsBrand = data.IsBrand;
                            if (HasValue(nameof(TagGetAllListDto.BrandName))) db_t.BrandName = NormalizeBrandName(data.BrandName);
                            db_t.LastModifierUserId = usetId;
                            db_t.LastModificationTime = DateTime.Now;
                            db.SaveChanges();
                        }
                    }

                    output.Success = true;
                }
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<ResponseMessageDto> TagGroupAddUp(DevExpressDto dto)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };
            var data = JsonConvert.DeserializeObject<TagGroupGetAllListDto>(dto.Values);


            try
            {
                long webid = await loginUserData.GetWebsiteId();
                long usetId = await loginUserData.GetUserId();

                if (data != null)
                {
                    long assoid = 0;
                    if (dto.Key == null)
                    {
                        Core.Models.Tag_Group tg = new Core.Models.Tag_Group
                        {
                            Title = data.Title,
                            Disp_Opt = data.Disp_Opt == null ? true : (bool)data.Disp_Opt,
                            CreatorUserId = usetId,
                            FK_WebsiteId = webid,
                        };
                        db.Tag_Groups.Add(tg);
                        db.SaveChanges();
                        assoid = tg.Id;
                    }
                    else
                    {
                        var db_tg = db.Tag_Groups.Where(e => e.Id == dto.Key).FirstOrDefault();

                        if (db_tg != null)
                        {
                            if (data.Title != null) db_tg.Title = data.Title;
                            if (data.Disp_Opt != null) db_tg.Disp_Opt = (bool)data.Disp_Opt;
                            db_tg.LastModifierUserId = usetId;
                            db_tg.LastModificationTime = DateTime.Now;
                            db.SaveChanges();
                            assoid = (long)dto.Key;
                        }
                    }

                    if (data.FK_Tid.Count > 0 && assoid > 0)
                    {
                        output = await this.Tag_TagGroupAddUp(new Tag_TagGroupListDto()
                        {
                            FK_TGId = assoid,
                            FK_TId = data.FK_Tid,
                        });
                    }
                    else
                    {
                        output.Success = true;
                    }
                }
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<ResponseMessageDto> Tag_TagGroupAddUp(Tag_TagGroupListDto dto)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long usetId = await loginUserData.GetUserId();
                for (var i = 0; i < dto.FK_TId.Count; i++)
                {
                    var result = await db.Tag_TagGroups.Where(e => e.FK_TGId == dto.FK_TGId && e.FK_TId == dto.FK_TId[i] && !e.IsDeleted).FirstOrDefaultAsync();
                    if (result == null)
                    {
                        Core.Models.Tag_TagGroup t_tg = new Core.Models.Tag_TagGroup
                        {
                            FK_TGId = dto.FK_TGId,
                            FK_TId = dto.FK_TId[i],
                            CreatorUserId = usetId,
                        };
                        db.Tag_TagGroups.Add(t_tg);
                        db.SaveChanges();
                    }
                }
                output.Success = true;
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions, string? tids)
        {
            try
            {
                var list_tid = stringHandler.ParseCsvIds(tids);
                long webid = await loginUserData.GetWebsiteId();
                List<long> siteIds = await db.MappingWebsiteRelationship.Where(e => e.FatherId == webid).Where(e => !e.IsDeleted).Select(e => e.Id).ToListAsync();
                siteIds.Add(webid);

                var dataQuery = await (from t in db.Tags.Include(e => e.Tag_TagGroups)
                                       join s in db.Websites on t.FK_WebsiteId equals s.Id
                                       where !t.IsDeleted && siteIds.Contains(t.FK_WebsiteId)
                                       orderby t.Id descending
                                       select new TagGetAllListDto
                                       {
                                           IsSelected = list_tid.Contains(t.Id),
                                           Id = t.Id,
                                           Title = t.Title,
                                           TagGroupTitle = t.Tag_TagGroups != null ?
                                                            string.Join(", ",
                                                                t.Tag_TagGroups
                                                                .Select(ttg => ttg.Tag_Group)
                                                                .Where(tgg => tgg != null && !tgg.IsDeleted)
                                                                .Select(tgg => tgg!.Title)
                                                            ) : null,
                                           SiteNameTitle = s.Title,
                                           IsBrand = t.IsBrand,
                                           BrandName = t.BrandName
                                       }).ToListAsync();

                var output = DataSourceLoader.Load(dataQuery, loadOptions);
                return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
            }
            catch (Exception e)
            {

            }

            return new JsonResult(new List<TagGetAllListDto>(), new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
        }
        public async Task<JsonResult> GetAllGroupList(DataSourceLoadOptions loadOptions)
        {
            try
            {
                long webid = await loginUserData.GetWebsiteId();

                var dataQuery = from tg in db.Tag_Groups
                                where !tg.IsDeleted && tg.FK_WebsiteId == webid
                                select new TagGroupGetAllListDto
                                {
                                    Id = tg.Id,
                                    Title = tg.Title,
                                    Disp_Opt = tg.Disp_Opt,
                                    FK_Tid = null,
                                    TagTitle = null,
                                };

                var output = await DataSourceLoader.LoadAsync(dataQuery, loadOptions);
                if (output != null)
                {
                    foreach (var data in output.data)
                    {
                        var tag_taggroups = await db.Tag_TagGroups.Where(e => e.FK_TGId == (long)data.GetType().GetProperty("Id").GetValue(data, null) && !e.IsDeleted).ToListAsync();
                        if (tag_taggroups.Count > 0)
                        {
                            var temp_tagids = new List<long>();
                            var temp_tagtitles = new List<string>();
                            for (var i = 0; i < tag_taggroups.Count; i++)
                            {
                                var tag_name = await db.Tags.Where(e => e.Id == tag_taggroups[i].FK_TId && !e.IsDeleted).FirstOrDefaultAsync();
                                if (tag_name != null)
                                {
                                    temp_tagids.Add(tag_name.Id);
                                    temp_tagtitles.Add(tag_name.Title);
                                }
                            }
                            data.GetType().GetProperty("FK_Tid").SetValue(data, temp_tagids);
                            data.GetType().GetProperty("TagTitle").SetValue(data, temp_tagtitles);
                        }
                    }
                }

                return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
            }
            catch (Exception e)
            {

            }

            return new JsonResult(new List<TagGroupGetAllListDto>(), new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
        }
        public IQueryable<TagGroupLookupDto> TagGroupLookUp(long websiteId)
        {
            var query = from tg in db.Tag_Groups
                        where tg.FK_WebsiteId == websiteId
                        select new TagGroupLookupDto
                        {
                            TagGroupId = tg.Id,
                            TagGroupTitle = tg.Title
                        };            
            return query;
        }
        public async Task<ResponseMessageDto> TagAssociateAddDelect(List<TagAssociateDto> dto)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long usetId = await loginUserData.GetUserId();
                List<Core.Models.Tag_Associate> TagBindings = new List<Core.Models.Tag_Associate>();
                var all = db.Tag_Associates.Select(e => new { e.Id, e.FK_AId, e.FK_TId }).ToList();

                for (int i = 0; i < dto.Count; i++)
                {
                    var data = dto[i];
                    var ass = await db.Tag_Associates.Where(e => e.FK_AId == data.FK_AId && e.FK_TId == data.FK_TId && e.Type == data.Type).FirstOrDefaultAsync();
                    if (ass != null) data.Id = ass.Id;
                    else data.Id = 0;
                    if (data.Id == 0 && !data.IsDeleted)
                    {
                        Core.Models.Tag_Associate ta = new Core.Models.Tag_Associate
                        {
                            FK_TId = data.FK_TId,
                            FK_AId = data.FK_AId,
                            Type = data.Type,
                            CreatorUserId = usetId,
                        };
                        TagBindings.Add(ta);
                    }
                    else if (data.Id > 0 && !data.IsDeleted && ass != null)
                    {
                        ass.IsDeleted = false;
                        ass.DeleterUserId = null;
                        ass.DeletionTime = null;
                    }
                    else if (data.Id > 0 && data.IsDeleted)
                    {
                        await this.TagAssociateDelete((long)data.Id);
                    }
                }
                db.Tag_Associates.AddRange(TagBindings);
                await db.SaveChangesAsync();
                await TouchDirectoryContentByTagIdsAsync(dto.Select(x => x.FK_TId));
                output.Success = true;
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<List<TagGetSelectedDto>> GetTagAssociate(TagAssociateGetDto dto)
        {
            try
            {

                long WebsiteID = await loginUserData.GetWebsiteId();
                if (WebsiteID == 0)
                {
                    WebsiteID = configuration.GetValue<long>("WebConfig:SiteId");
                }
                List<long> siteIds = await db.MappingWebsiteRelationship.Where(e => e.FatherId == WebsiteID).Where(e => !e.IsDeleted).Select(e => e.Id).ToListAsync();
                siteIds.Add(WebsiteID);

                var output = from ta in db.Tag_Associates
                             where ta.FK_AId == dto.Fk_Aid && ta.Type == dto.Type && !ta.IsDeleted
                             join t in db.Tags on ta.FK_TId equals t.Id
                             where !t.IsDeleted && siteIds.Contains(t.FK_WebsiteId)
                             group t by new { t.Id, t.Title } into g
                             select new TagGetSelectedDto
                             {
                                 FK_TId = g.Key.Id,
                                 Tag_Name = g.Key.Title
                             };

                return await output.ToListAsync();

            }
            catch (Exception e) { }

            return null;
        }
        public async Task<List<TagGetAllDataDto>> GetProductDataAll(long PId)
        {
            try
            {
                var output = await (from ta in db.Tag_Associates
                                    where !ta.IsDeleted && ta.FK_AId == PId && ta.Type == TagAssociateTypeEnum.商品
                                    from t in db.Tags
                                    where ta.FK_TId == t.Id
                                    select new TagGetAllDataDto
                                    {
                                        Id = ta.Id,
                                        FK_TId = ta.FK_TId,
                                        Title = t.Title
                                    }).ToListAsync();

                return output;
            }
            catch (Exception e)
            {

            }

            return null;
        }
        public async Task<List<TagGetAllDataDto>> GetAdvertiseDataAll(long AdId)
        {
            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                if (WebsiteID == 0)
                {
                    WebsiteID = configuration.GetValue<long>("WebConfig:SiteId");
                }
                var output = await (from ta in db.Tag_Associates
                                    where !ta.IsDeleted && ta.FK_AId == AdId && ta.Type == TagAssociateTypeEnum.廣告
                                    from t in db.Tags
                                    where ta.FK_TId == t.Id && t.FK_WebsiteId == WebsiteID
                                    select new TagGetAllDataDto
                                    {
                                        Id = ta.Id,
                                        FK_TId = ta.FK_TId,
                                        Title = t.Title,
                                        SearchId =
                                            db.Tag_Associates.Where(e => !e.IsDeleted && e.FK_TId == ta.FK_TId && e.Type == TagAssociateTypeEnum.商品).Any() ?
                                                3 :
                                                db.TechnicalCertificates.Where(e => !e.IsDeleted && e.Title == t.Title && t.FK_WebsiteId == WebsiteID).Any() ? 3 :
                                                    db.Prods.Where(e => !e.IsDeleted && (e.Title.Contains(t.Title) || (e.Html ?? "").Contains(t.Title)) && t.FK_WebsiteId == WebsiteID).Any() ? 3 : 0
                                    }).ToListAsync();

                return output;
            }
            catch (Exception e)
            {

            }

            return new List<TagGetAllDataDto>();
        }
        public async Task<List<TagGetAllDataDto>> GetArticleDataAll(long AId) {
            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                if (WebsiteID == 0)
                {
                    WebsiteID = configuration.GetValue<long>("WebConfig:SiteId");
                }
                var output = await(from ta in db.Tag_Associates
                                   where !ta.IsDeleted && ta.FK_AId == AId && ta.Type == TagAssociateTypeEnum.文章
                                   from t in db.Tags
                                   where ta.FK_TId == t.Id && t.FK_WebsiteId == WebsiteID
                                   select new TagGetAllDataDto
                                   {
                                       Id = ta.Id,
                                       FK_TId = ta.FK_TId,
                                       Title = t.Title
                                   }).ToListAsync();

                return output;
            }
            catch (Exception e)
            {

            }

            return new List<TagGetAllDataDto>();
        }
        public async Task<TagGetAllListDto?> GetTagByName(string name)
        {
            try
            {
                var siteId = await loginUserData.GetWebsiteId();
                var output = await (from ta in db.Tags.Include(e => e.Website)
                                    where !ta.IsDeleted && ta.Title.Contains(name) && ta.FK_WebsiteId == siteId
                                    select new TagGetAllListDto
                                    {
                                        Id = ta.Id,
                                        Title = ta.Title,
                                        SiteNameTitle = ta.Website == null ? "" : ta.Website.Title
                                    }).FirstOrDefaultAsync();

                return output;
            }
            catch (Exception e)
            {

            }

            return null;
        }
        public async Task<ResponseMessageDto> TagDelete(long Id)
        {

            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long userId = await loginUserData.GetUserId();
                var db_tas = await db.Tag_Associates.Where(e => e.FK_TId == Id).ToListAsync();
                foreach (var db_ta in db_tas)
                {
                    db_ta.IsDeleted = true;
                    db_ta.DeleterUserId = userId;
                    db_ta.DeletionTime = DateTime.Now;
                    db.SaveChanges();
                }
                await TouchDirectoryContentByTagIdsAsync(new[] { Id });

                var db_ttgs = await db.Tag_TagGroups.Where(e => e.FK_TId == Id).ToListAsync();
                foreach (var db_ttg in db_ttgs)
                {
                    db_ttg.IsDeleted = true;
                    db_ttg.DeleterUserId = userId;
                    db_ttg.DeletionTime = DateTime.Now;
                    var db_ttg_remain = await db.Tag_TagGroups.Where(e => e.FK_TGId == db_ttg.FK_TGId && !e.IsDeleted).ToListAsync();
                    if (db_ttg_remain.Count == 1)
                    {
                        var db_tg = await db.Tag_Groups.Where(e => e.Id == db_ttg.FK_TGId && !e.IsDeleted).FirstOrDefaultAsync();
                        db_tg.Disp_Opt = false;
                        db_tg.LastModifierUserId = userId;
                        db_tg.LastModificationTime = DateTime.Now;
                    }
                    db.SaveChanges();
                }

                var db_t = db.Tags.Where(e => e.Id == Id).FirstOrDefault();
                if (db_t != null)
                {
                    db_t.IsDeleted = true;
                    db_t.DeletionTime = DateTime.Now;
                    db_t.DeleterUserId = userId;
                    db.SaveChanges();
                    output.Success = true;
                }
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<ResponseMessageDto> TagGroupDelete(long Id)
        {

            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long userId = await loginUserData.GetUserId();
                var db_ttgs = await db.Tag_TagGroups.Where(e => e.FK_TGId == Id).ToListAsync();
                foreach (var db_ttg in db_ttgs)
                {
                    db_ttg.IsDeleted = true;
                    db_ttg.DeleterUserId = userId;
                    db_ttg.DeletionTime = DateTime.Now;
                    db.SaveChanges();
                }

                var db_tg = db.Tag_Groups.Where(e => e.Id == Id).FirstOrDefault();
                if (db_tg != null)
                {
                    db_tg.IsDeleted = true;
                    db_tg.DeletionTime = DateTime.Now;
                    db_tg.DeleterUserId = userId;
                    db.SaveChanges();
                    output.Success = true;
                }
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }
        public async Task<ResponseMessageDto> TagAssociateDelete(long Id)
        {

            ResponseMessageDto output = new ResponseMessageDto() { Success = false };

            try
            {
                long usetId = await loginUserData.GetUserId();
                var db_ta = await db.Tag_Associates.Where(e => e.Id == Id).ToListAsync();

                if (db_ta != null)
                {
                    foreach (var item in db_ta)
                    {
                        item.IsDeleted = true;
                        item.DeletionTime = DateTime.Now;
                        item.DeleterUserId = usetId;
                        db.SaveChanges();
                        output.Success = true;
                    }
                    await TouchDirectoryContentByTagIdsAsync(db_ta.Select(x => x.FK_TId));
                }
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }

            return output;
        }

        private async Task TouchDirectoryContentByTagIdsAsync(IEnumerable<long> tagIds)
        {
            var ids = tagIds.Distinct().ToList();
            if (ids.Count == 0) return;

            var tagWebsiteIds = await db.Tags.AsNoTracking()
                .Where(x => ids.Contains(x.Id))
                .Select(x => x.FK_WebsiteId)
                .Distinct()
                .ToListAsync();
            if (tagWebsiteIds.Count == 0) return;

            var parentWebsiteIds = await db.MappingWebsiteRelationship.AsNoTracking()
                .Where(x => !x.IsDeleted && tagWebsiteIds.Contains(x.Id))
                .Select(x => x.FatherId)
                .Distinct()
                .ToListAsync();
            foreach (var websiteId in tagWebsiteIds.Concat(parentWebsiteIds).Where(x => x > 0).Distinct())
            {
                await websiteCacheStateAppService.TouchByWebsiteIdAsync(
                    websiteId,
                    WebsiteCacheKeys.DirectoryContent);
            }
        }
    }
}
