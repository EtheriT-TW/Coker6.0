using AutoMapper;
using DevExtreme.AspNet.Data;
using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Article;
using EtheriT.Coker.Application.Shared.Dto;
using EtheriT.Coker.Application.Shared.Dto.Article;
using EtheriT.Coker.Application.Shared.Dto.Directory;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.enumType.Processor;
using EtheriT.Coker.Application.Shared.Dto.enumType.Directory;
using EtheriT.Coker.Application.Shared.Dto.Files;
using EtheriT.Coker.Application.Shared.Dto.Newsletter;
using EtheriT.Coker.Application.Shared.Dto.Processor;
using EtheriT.Coker.Application.Shared.Dto.Tag;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using EtheriT.Coker.Application.Shared.Processor;
using EtheriT.Coker.Application.Shared.Tag;
using EtheriT.Coker.Application.Token;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using HtmlAgilityPack;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking.Internal;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System.Net;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Permissions;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Shared.FileManagement;
using EtheriT.Coker.Application.Shared;
using Microsoft.AspNetCore.DataProtection;

namespace EtheriT.Coker.Application.Article
{
    public partial class ArticleAppService : IArticleAppService
    {
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly StringHandler stringHandler;
        private readonly IMapper mapper;
        private readonly IConfiguration configuration;
        private readonly ITagAppService tagAppService;
        private readonly IFileUploadAppService fileUploadAppService;
        private readonly ITokenAppService tokenAppService;
        private readonly IHtmlProcessor htmlProcessor;
        private readonly IPermissionsAppService permissionsAppService;
        private readonly IHtmlSanitizeService htmlSanitizeService;
        private readonly IFileReferenceWriter fileReferenceWriter;
        private readonly IFileReferenceScanner? imageCleanupScanner;
        private readonly IFileManagementAppService? imageCleanupFiles;
        private readonly IDataProtector? imageCleanupProtector;
        private readonly IUploadPathResolver? imageCleanupPaths;
        public ArticleAppService(
            CokerDbContext db,
            LoginUserData loginUserData,
            StringHandler stringHandler,
            IMapper mapper,
            IConfiguration configuration,
            ITagAppService tagAppService,
            IFileUploadAppService fileUploadAppService,
            ITokenAppService tokenAppService,
            IHtmlProcessor htmlProcessor,
            IPermissionsAppService permissionsAppService,
            IHtmlSanitizeService htmlSanitizeService,
            IFileReferenceWriter fileReferenceWriter,
            IFileReferenceScanner? imageCleanupScanner = null,
            IFileManagementAppService? imageCleanupFiles = null,
            IDataProtectionProvider? protectionProvider = null,
            IUploadPathResolver? imageCleanupPaths = null
        )
        {
            this.db = db;
            this.loginUserData = loginUserData;
            this.mapper = mapper;
            this.configuration = configuration;
            this.tagAppService = tagAppService;
            this.fileUploadAppService = fileUploadAppService;
            this.tokenAppService = tokenAppService;
            this.stringHandler = stringHandler;
            this.htmlProcessor = htmlProcessor;
            this.fileReferenceWriter = fileReferenceWriter;
            this.imageCleanupScanner = imageCleanupScanner;
            this.imageCleanupFiles = imageCleanupFiles;
            this.imageCleanupProtector = protectionProvider?.CreateProtector("Coker.Article.ImageCleanup.v1");
            this.imageCleanupPaths = imageCleanupPaths;
            this.permissionsAppService = permissionsAppService;
            this.htmlSanitizeService = htmlSanitizeService;
        }
        public async Task<ResponseMessageDto> AddUp(ArticleDto dto)
        {
            ResponseMessageDto output = new ResponseMessageDto() { Success = false };
            ResponseMessageDto tag_response = new ResponseMessageDto() { Success = false };

            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                long usetId = await loginUserData.GetUserId();
                var asoid = dto.Id;
                Core.Models.Article? editedArticle = null;
                bool clearsImportReview = false;

                if (dto.Id != null && dto.Id > 0 && !await CanSaveArticleAsync(dto.Id.Value))
                {
                    throw new Exception("此目錄已設定權限，您目前僅能檢視，不能儲存修改。");
                }

                if (dto.EventStartDate.HasValue && dto.EventEndDate.HasValue && dto.EventEndDate.Value < dto.EventStartDate.Value)
                {
                    throw new Exception("活動結束日期不可早於開始日期");
                }

                dto.LinkUrl = dto.LinkUrl?.Trim();
                if (!string.IsNullOrEmpty(dto.LinkUrl) && !IsValidLinkUrl(dto.LinkUrl))
                {
                    throw new Exception("外部連結請輸入 http:// 或 https:// 開頭的完整網址");
                }

                if (dto.Id == null || dto.Id == 0)
                {
                    Core.Models.Article a = mapper.Map<Core.Models.Article>(dto);
                    a.FK_WebsiteId = WebsiteID;
                    a.RemovedFromShelves = !a.RemovedFromShelves;
                    db.Article.Add(a);
                    await loginUserData.SaveChanges(a);
                    asoid = a.Id;
                }
                else
                {
                    var result = await db.Article.FirstOrDefaultAsync(e =>
                        e.Id == dto.Id && e.FK_WebsiteId == WebsiteID && !e.IsDeleted);

                    if (result != null)
                    {
                        mapper.Map(dto, result);
                        result.RemovedFromShelves = !result.RemovedFromShelves;
                        editedArticle = result;
                        if (result.HasPendingImportReview)
                        {
                            clearsImportReview = db.Entry(result).Properties.Any(property => property.IsModified
                                && !Equals(property.OriginalValue ?? "", property.CurrentValue ?? ""));
                            if (!clearsImportReview && dto.TagSelected.Count > 0)
                            {
                                var activeTags = (await db.Tag_Associates.AsNoTracking()
                                    .Where(t => t.FK_AId == result.Id && t.Type == TagAssociateTypeEnum.文章 && !t.IsDeleted)
                                    .Select(t => t.FK_TId).ToListAsync()).ToHashSet();
                                clearsImportReview = dto.TagSelected.GroupBy(t => t.FK_TId).Select(group => group.Last())
                                    .Any(tag => activeTags.Contains(tag.FK_TId) == tag.IsDeleted);
                            }
                        }
                        await loginUserData.SaveChanges(result);
                    }
                    else throw new Exception("查無文章資料");
                }

                if (asoid != null)
                {
                    var tagitem = new List<TagAssociateDto>();
                    foreach (var data in dto.TagSelected)
                    {
                        tagitem.Add(new TagAssociateDto()
                        {
                            Id = data.Id,
                            FK_AId = (long)asoid,
                            FK_TId = data.FK_TId,
                            Type = TagAssociateTypeEnum.文章,
                            IsDeleted = data.IsDeleted
                        });
                    }

                    tag_response = await tagAppService.TagAssociateAddDelect(tagitem);
                    if (tag_response.Success && clearsImportReview && editedArticle != null)
                        await ClearPendingImportReviewAsync(editedArticle);
                    output.Message = asoid.ToString();
                }

                output.Success = tag_response.Success;
                output.Message = asoid.ToString();
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }
            return output;
        }
        private static bool IsValidLinkUrl(string value) =>
            value.Length <= 2048 && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;

        public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions)
        {
            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                var result = db.Article.Where(e => !e.IsDeleted && e.FK_WebsiteId == WebsiteID);

                if (result != null)
                {
                    // Keep list metadata only; content is loaded separately when opening the editor.
                    var dataQuery = await (from e in result
                                           orderby e.Id descending
                                           select new ArticleListGetDto
                                           {
                                               Id = e.Id,
                                               Title = e.Title,
                                               HasPendingImportReview = e.HasPendingImportReview,
                                               Subtitle = e.Subtitle,
                                               Description = e.Description,
                                               Longitude = e.Longitude,
                                               Latitude = e.Latitude,
                                               Visible = e.Visible,
                                               Available = !e.RemovedFromShelves,
                                               SerNO = e.SerNO,
                                               Popular = e.Popular,
                                               PopularVisible = e.PopularVisible,
                                               Tags = String.Join("、", (
                                                           from ta in db.Tag_Associates
                                                           where ta.FK_AId == e.Id && ta.Type == TagAssociateTypeEnum.文章 && !ta.IsDeleted
                                                           join t in db.Tags on ta.FK_TId equals t.Id
                                                           where !t.IsDeleted && t.FK_WebsiteId == WebsiteID
                                                           select t.Title
                                                       ).ToList()),
                                               StartTime = e.StartTime,
                                               EndTime = e.EndTime,
                                               permanent = e.permanent,
                                               NodeDate = e.NodeDate,
                                               EventStartDate = e.EventStartDate,
                                               EventEndDate = e.EventEndDate,
                                               LastModificationTime = e.LastModificationTime ?? e.CreationTime,
                                           }).ToListAsync();
                    var output = DataSourceLoader.Load(dataQuery, loadOptions);
                    return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
                }
                else throw new Exception("查無文章資料");
            }
            catch (Exception e)
            {

            }

            return new JsonResult(new List<ArticleListGetDto>(), new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
        }
        public async Task<JsonResult> GetNewsletterList(DataSourceLoadOptions loadOptions)
        {
            string msg;
            try
            {
                long WebsiteID = await loginUserData.GetWebsiteId();
                var result = db.Article.Where(e => e.FK_WebsiteId == WebsiteID && !e.IsDeleted);
                if (result != null)
                {
                    var data = await (from e in result
                                      orderby e.Id descending
                                      select new ArticleListGetDto
                                      {
                                          Id = e.Id,
                                          Title = e.Title,
                                          Subtitle = e.Subtitle,
                                          Description = e.Description,
                                          Longitude = e.Longitude,
                                          Latitude = e.Latitude,
                                          Visible = e.Visible,
                                          SerNO = e.SerNO,
                                          Popular = e.Popular,
                                          PopularVisible = e.PopularVisible,
                                          SaveHtml = e.SaveHtml,
                                          Html = e.Html,
                                          SaveCss = e.SaveCss,
                                          Css = e.Css,
                                          DataJson = e.DataJson,
                                          Tags = String.Join("、", (
                                                      from ta in db.Tag_Associates
                                                      where ta.FK_AId == e.Id && ta.Type == TagAssociateTypeEnum.文章 && !ta.IsDeleted
                                                      join t in db.Tags on ta.FK_TId equals t.Id
                                                      where !t.IsDeleted && t.FK_WebsiteId == WebsiteID
                                                      select t.Title
                                                  ).ToList()),
                                          StartTime = e.StartTime,
                                          EndTime = e.EndTime,
                                          permanent = e.permanent,
                                          NodeDate = e.NodeDate,
                                          EventStartDate = e.EventStartDate,
                                          EventEndDate = e.EventEndDate,
                                      }).ToListAsync();
                    var dataQuery = data.Where(e => e.Tags.Contains("電子報")).ToList();

                    if (dataQuery != null)
                    {
                        foreach (ArticleListGetDto item in dataQuery)
                        {
                            if (string.IsNullOrEmpty(item.DataJson)) continue;
                            var myData = JsonConvert.DeserializeObject<NewsletterFrameDto>(item.DataJson ?? "");
                            if (myData != null && myData.No != 0)
                            {
                                item.Title = $"第{myData.No}期 {myData.Title}";
                            }
                        }
                    }
                    var output = DataSourceLoader.Load(dataQuery, loadOptions);
                    return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
                }
                else throw new Exception("查無電子報資料");
            }
            catch (Exception e)
            {
                msg = e.Message;
            }

            return new JsonResult(new List<ArticleListGetDto>() { new ArticleListGetDto { Title = msg } }, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
        }

        private async Task<bool> CanSaveArticleAsync(long articleId)
        {
            var websiteId = await loginUserData.GetWebsiteId();
            var userId = await loginUserData.GetUserId();

            if (await permissionsAppService.IsPowerUserPermissions())
            {
                return true;
            }

            var article = await db.Article
                .AsNoTracking()
                .Where(x => x.Id == articleId)
                .Where(x => x.FK_WebsiteId == websiteId)
                .Where(x => !x.IsDeleted)
                .Select(x => new
                {
                    x.Id,
                    x.CreatorUserId
                })
                .FirstOrDefaultAsync();

            if (article == null)
            {
                return false;
            }

            if (article.CreatorUserId == userId)
            {
                return true;
            }

            var articleTagIds = await db.Tag_Associates
                .AsNoTracking()
                .Where(x => !x.IsDeleted)
                .Where(x => x.Type == TagAssociateTypeEnum.文章)
                .Where(x => x.FK_AId == articleId)
                .Select(x => x.FK_TId)
                .Distinct()
                .ToListAsync();

            if (!articleTagIds.Any())
            {
                return true;
            }

            var relatedDirectoryIds = await db.Tag_Associates
                .AsNoTracking()
                .Where(x => !x.IsDeleted)
                .Where(x => x.Type == TagAssociateTypeEnum.目錄)
                .Where(x => articleTagIds.Contains(x.FK_TId))
                .Select(x => x.FK_AId)
                .Distinct()
                .ToListAsync();

            if (!relatedDirectoryIds.Any())
            {
                return true;
            }

            var hasPermissionDirectory = await db.PermissionDetail
                .AsNoTracking()
                .AnyAsync(x =>
                    x.FK_WebsiteId == websiteId &&
                    x.Type == (int)PermissionDetailsTypeEnum.目錄 &&
                    x.IsGranted &&
                    relatedDirectoryIds.Contains(x.FK_TargetId??0)
                );

            return !hasPermissionDirectory;
        }
        public async Task<ArticleGetDataDto> GetDataOne(long Id)
        {
            try
            {
                var result = await db.Article.Where(a => a.Id == Id).FirstOrDefaultAsync();

                if (result != null)
                {
                    var output = new ArticleGetDataDto
                    {
                        Id = result.Id,
                        Title = result.Title,
                        Subtitle = result.Subtitle,
                        Description = result.Description,
                        LinkUrl = result.LinkUrl,
                        Longitude = result.Longitude,
                        Latitude = result.Latitude,
                        Visible = result.Visible,
                        SerNO = result.SerNO,
                        Popular = result.Popular,
                        PopularVisible = result.PopularVisible,
                        TagDatas = new List<TagGetSelectedDto>(),
                        StartTime = result.StartTime,
                        EndTime = result.EndTime,
                        NodeDate = result.NodeDate,
                        EventStartDate = result.EventStartDate,
                        EventEndDate = result.EventEndDate,
                        RemovedFromShelves = !result.RemovedFromShelves,
                        permanent = result.permanent,
                        DataJson = string.IsNullOrEmpty(result.DataJson) ? null : JsonConvert.DeserializeObject<NewsletterFrameDto>(result.DataJson),
                        CanSave = await CanSaveArticleAsync(result.Id),
                        FileAreas = null,
                        Files = new List<FileGetArticleDisplayDto>()
                    };

                    if (output != null)
                    {
                        // 此處讀Html裡有哪些地方需要傳檔案
                        output.FileAreas = GetFileAreas(result.SaveHtml);

                        var fileDatas = await fileUploadAppService.getArticleFiles(output.Id);
                        if (fileDatas != null)
                        {
                            output.Files = fileDatas;
                        }

                        var tagDatas = await tagAppService.GetTagAssociate(new TagAssociateGetDto()
                        {
                            Fk_Aid = output.Id,
                            Type = TagAssociateTypeEnum.文章,
                        }
                        );

                        if (tagDatas != null)
                        {
                            output.TagDatas = tagDatas;
                        }
                    }

                    return output;
                }
                else throw new Exception("查無文章資料");
            }
            catch (Exception e)
            {
                return null;
            }
        }
        private List<FileTypeAreaDto> GetFileAreas(string html)
        {
            var output = new List<FileTypeAreaDto>();

            if (html != "")
            {
                var doc = htmlProcessor.LoadHtml(stringHandler.HtmlDecode(html));
                var FileAreas = htmlProcessor.Find(doc, "[data-edit-type]");
                var ResultNodes = FileAreas.Where(d => d.GetAttributeValue("data-edit-type", "") == "File" || d.GetAttributeValue("data-edit-type", "") == "Files").ToList();
                foreach (var node in ResultNodes)
                {
                    var temp = new FileTypeAreaDto();
                    temp.type = node.GetAttributeValue("data-edit-type", "");
                    temp.key = node.GetAttributeValue("data-edit-key", "").Trim('“', '”', '"'); ;
                    temp.label = node.GetAttributeValue("data-edit-label", "").Trim('“', '”', '"'); ;

                    output.Add(temp);
                }
            }
            return output;
        }
        public async Task<List<DirectoryReleInfoDto>> GetDirectoryReleInfo(DirectoryReleInfoInputDto dto)
        {
            string error = string.Empty;
            try
            {
                long WebsiteID = dto.SiteId == 0 ? await loginUserData.GetWebsiteId() : (long)dto.SiteId;
                List<long> siteIds = await db.MappingWebsiteRelationship.Where(e => e.FatherId == WebsiteID || e.Id == WebsiteID).Where(e => !e.IsDeleted).Select(e => e.Id).ToListAsync();
                if (siteIds.Count == 0) siteIds.Add(WebsiteID);
                var sites = await db.Websites.Where(e => siteIds.Contains(e.Id)).Where(e => !e.IsDeleted).ToListAsync();

                var output = new List<DirectoryReleInfoDto>();
                var articleData = new List<ArticleListGetDto>();
                var query = db.Article
                                .AsNoTracking()
                                .Where(e => siteIds.Contains(e.FK_WebsiteId))
                                .Where(e => !e.RemovedFromShelves)
                                .Where(e => e.Visible)
                                .Where(e => dto.Ids.Contains(e.Id))
                                .Where(e => e.permanent || e.StartTime < DateTime.Now && e.EndTime > DateTime.Now)
                                .Where(e => dto.Target == null || !string.IsNullOrEmpty(e.DataJson))
                                .OrderBy(a => a.SerNO)
                                .ThenByDescending(a => a.NodeDate)
                                .ThenByDescending(e => e.Id);
                // 鄰近搜尋必須先以全部候選據點計算距離，不能在排序前先依 SerNO/日期截斷。
                if (dto.FindNearest != true && dto.MaxLen != null && dto.MaxLen > 0)
                    query = (IOrderedQueryable<Core.Models.Article>)query.Take((int)dto.MaxLen);
                var result = new List<Core.Models.Article>();
                int skip = ((dto.Page ?? 1) - 1) * dto.ShowNum ?? 12 - 1;
                skip = skip < 0 ? 0 : skip;
                if (dto.FindNearest == true && dto.Longitude.HasValue && dto.Latitude.HasValue)
                {
                    var nearestLimit = dto.MaxLen.GetValueOrDefault(dto.ShowNum ?? 12);
                    if (nearestLimit <= 0) nearestLimit = dto.ShowNum ?? 12;
                    var distance = new List<DistanceTempDto>();
                    foreach (var data in query)
                    {
                        if (data.Longitude != null && data.Latitude != null)
                        {
                            var distemp = new DistanceTempDto();
                            distemp.Id = data.Id;
                            distemp.distance = Math.Sqrt(
                                Math.Pow(data.Longitude.Value - dto.Longitude.Value, 2) +
                                Math.Pow(data.Latitude.Value - dto.Latitude.Value, 2));
                            distance.Add(distemp);
                        }
                    }
                    distance.Sort((a, b) => a.distance < b.distance ? -1 : 1);
                    var newresult = new List<Core.Models.Article>();
                    for (var i = 0; i < Math.Min(nearestLimit, distance.Count); i++)
                    {
                        newresult.Add(query.Where(e => e.Id == distance[i].Id).First());
                    }
                    result = newresult;
                }
                else if (string.IsNullOrEmpty(dto.Target))
                    result = await query.Skip(skip).Take(dto.ShowNum ?? 12).ToListAsync();
                else
                    result = await query.Take(30).ToListAsync();
                if (string.IsNullOrEmpty(dto.Target))
                {
                    articleData = mapper.Map(result, articleData);
                    if (articleData != null)
                    {
                        var articleIds = articleData.Select(x => x.Id).ToList();
                        var imageRows = articleIds.Count == 0
                            ? new List<FileGetImgDto>()
                            : await fileUploadAppService.getImgsFiles(new FileGetImgsInputDto
                            {
                                Sid = articleIds,
                                Type = (int)FileBindTypeEnum.文章管理,
                                Size = 3
                            });
                        var imageMap = imageRows
                            .Where(x => !string.IsNullOrWhiteSpace(x.Link))
                            .GroupBy(x => x.Sid)
                            .ToDictionary(x => x.Key, x => x.OrderBy(y => y.Id).First().Link);
                        foreach (var data in articleData)
                        {
                            NewsletterFrameDto? DataJson = JsonConvert.DeserializeObject<NewsletterFrameDto>(data.DataJson ?? "{}");

                            var output_data = new DirectoryReleInfoDto();
                            var website = sites.Find(e => e.Id == data.FK_WebsiteId);
                            if (website != null)
                            {
                                output_data.type = DirectoryTypeEnum.文章;
                                output_data = mapper.Map(data, output_data);
                                output_data.Link = $"/article/{data.Id}";
                                output_data.IsExternalLink = !string.IsNullOrEmpty(data.LinkUrl);
                                output_data.MainImage = imageMap.TryGetValue(data.Id, out var image)
                                    ? image
                                    : StringHandler.ExtractHtmlMainImage(data.Html);
                                output_data.NodeDate = data.NodeDate;
                                output_data.OrgName = website.OrgName;
                                output_data.Title = ((DataJson != null && DataJson.No != 0) ? $"第{DataJson.No}期 " : "") + output_data.Title;
                                output_data.Subtitle = data.Subtitle;
                                if (data.Html != null && data.Html.IndexOf("activity_start_time") > 0)
                                {
                                    var g = Regex.Match(stringHandler.HtmlDecode(data.Html), "activity_start_time\">(.*?)<").Groups;
                                    if (!string.IsNullOrEmpty(g[0].Value)) output_data.StartTime = DateTime.Parse(g[1].Value);
                                }
                                if (data.Html != null && data.Html.IndexOf("activity_addr") > 0)
                                {
                                    var g = Regex.Match(stringHandler.HtmlDecode(data.Html), "activity_addr\">(.*?)<").Groups;
                                    if (!string.IsNullOrEmpty(g[0].Value)) output_data.Address = g[1].Value;
                                }
                                if (data.Html != null && data.Html.IndexOf("activity_location") > 0)
                                {
                                    var g = Regex.Match(stringHandler.HtmlDecode(data.Html), "activity_location\">(.*?)<").Groups;
                                    if (!string.IsNullOrEmpty(g[0].Value)) output_data.Location = g[1].Value;
                                }
                                output.Add(output_data);
                            }
                        }
                    }
                }
                else
                {
                    List<NewsletterFrameDto> list = new List<NewsletterFrameDto>();
                    foreach (var item in result.Take(30))
                    {
                        if (!string.IsNullOrEmpty(item.DataJson))
                        {
                            NewsletterFrameDto? obj = JsonConvert.DeserializeObject<NewsletterFrameDto>(item.DataJson);
                            if (obj != null) list.Add(obj);
                        }
                    }
                    if (list.Any())
                    {
                        switch (dto.Target.ToLower())
                        {
                            case "conten2":
                                var items = list.Select(e => e.Conten2).Where(e => e != null).Where(e => e.Visible ?? false).ToList();
                                mapper.Map(items, output).Skip(skip).Take(dto.ShowNum ?? 12).ToList();
                                break;
                        }
                    }
                }

                return output;
            }
            catch (Exception e)
            {
                return null;
            }
        }
        public async Task<ResponseMessageDto> Delete(long Id)
        {

            ResponseMessageDto output = new ResponseMessageDto() { Success = false };
            ResponseMessageDto tagdeleteresponse = new ResponseMessageDto() { Success = true };

            try
            {
                long usetId = await loginUserData.GetUserId();

                if (!await CanSaveArticleAsync(Id))
                {
                    throw new Exception("此目錄已設定權限，您目前僅能檢視，不能刪除文章。");
                }

                var result = db.Article.Where(e => e.Id == Id).FirstOrDefault();

                if (result != null)
                {
                    var tagids = await db.Tag_Associates.Where(e => e.FK_AId == Id && e.Type == TagAssociateTypeEnum.文章 && !e.IsDeleted).ToListAsync();

                    if (tagids != null)
                    {
                        foreach (var tagid in tagids)
                        {
                            var tagResponse = await tagAppService.TagAssociateDelete(tagid.Id);
                            if (!tagResponse.Success) tagdeleteresponse = tagResponse;
                        }
                    }

                    var delete_img_dto = new FileDeleteDto
                    {
                        Sid = result.Id,
                        Type = (int)FileBindTypeEnum.文章管理
                    };
                    var imgdelete_response = await fileUploadAppService.deleteFileById(delete_img_dto);

                    result.IsDeleted = true;
                    result.DeletionTime = DateTime.Now;
                    result.DeleterUserId = usetId;

                    db.SaveChanges();

                    // 文章已刪除；標籤或圖片清理失敗只提醒，不能回報成文章刪除失敗。
                    output.Success = true;
                    var cleanupErrors = new[] { tagdeleteresponse, imgdelete_response }
                        .Where(r => !r.Success)
                        .Select(r => string.IsNullOrWhiteSpace(r.Error) ? "未知錯誤" : r.Error)
                        .ToList();
                    if (cleanupErrors.Count > 0)
                        output.Message = "文章已刪除，但附屬資料清理失敗：" + string.Join("；", cleanupErrors);
                }
                else throw new Exception("查無文章資料");
            }
            catch (Exception e)
            {
                output.Success = false;
                output.Error = e.Message;
            }
            finally
            {
                await loginUserData.SetLogs(JsonConvert.SerializeObject(new { Id }), JsonConvert.SerializeObject(output));
            }
            return output;
        }
        public async Task<GetArticleContenDto> GetConten(SearchIDDto dto)
        {
            GetArticleContenDto results = new GetArticleContenDto();
            try
            {
                long siteId = await loginUserData.GetWebsiteId();
                var article = await db.Article.Where(e => e.FK_WebsiteId == siteId)
                                    .Where(e => e.Id == dto.Id)
                                    .Where(e => !e.IsDeleted)
                                    .FirstOrDefaultAsync();
                if (article != null)
                {
                    results.Title = article.Title;
                    results.CanSave = await CanSaveArticleAsync(article.Id);
                    results.Conten = new ArticleSaveContenDto
                    {
                        SaveHtml = article.SaveHtml,
                        SaveCss = article.SaveCss
                    };
                    results.Conten.SaveHtml = stringHandler.HtmlEncode(results.Conten.SaveHtml);
                    results.Success = true;
                }
                else throw new Exception("資料不存在");
            }
            catch (Exception ex)
            {
                results.Success = false;
                results.Error = ex.Message;
            }
            return results;
        }
        public async Task<ResponseMessageDto> ImportConten(ArticleSaveContenDto dto, bool manualEdit = true)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var userId = await loginUserData.GetUserId();

                if (!await CanSaveArticleAsync(dto.Id))
                {
                    throw new Exception("此目錄已設定權限，您目前僅能檢視，不能匯入修改。");
                }

                var websiteId = await loginUserData.GetWebsiteId();
                var article = await db.Article.FirstOrDefaultAsync(e => e.Id == dto.Id && e.FK_WebsiteId == websiteId && !e.IsDeleted);
                if (article == null) throw new Exception("資料不存在");
                var previousImages = await CaptureArticleImageIdsAsync(article);
                var previousDraftHtml = article.SaveHtml;
                var previousDraftCss = article.SaveCss;
                var saved = await SaveContenInternal(dto, writeAuditLog: false);
                if (!saved.Success)
                {
                    response = saved;
                    return response;
                }
                // Publish the normalized draft, never the original inline image payload.
                ArticleContenDto importDto = new ArticleContenDto
                {
                    Id = dto.Id,
                    Html = dto.SaveHtml,
                    Css = dto.SaveCss
                };
                var user = await loginUserData.GetUser();
                if (article != null)
                {
                    string orgName = await loginUserData.GetWebsiteOrgName();

                    importDto.Html = stringHandler.HtmlDecode(importDto.Html);
                    importDto.Html = htmlProcessor.RemoveNode(importDto.Html ?? "", ".backstageType");
                    importDto.Html = htmlProcessor.SetAttr(importDto.Html ?? "", "[target='_blank'] ", "rel", "noopener noreferrer");

                    importDto.Html = stringHandler.ResolveFrontUploadPath(importDto.Html ?? "", orgName);
                    importDto.Css = stringHandler.ResolveFrontUploadPath(importDto.Css ?? "", orgName);

                    var sanitized = await SanitizeArticlePublishedContentAsync(
                        article.FK_WebsiteId,
                        article.Id,
                        importDto.Html ?? "",
                        importDto.Css ?? "",
                        true
                    );

                    article.Css = sanitized.Css;
                    article.PageText = await SharedTables.SharedTableContent.WithTableTextAsync(db, htmlProcessor, article.FK_WebsiteId, sanitized.Html, htmlProcessor.text(sanitized.Html));
                    article.Html = stringHandler.HtmlEncode(sanitized.Html);
                    article.LastModificationTime = DateTime.Now;
                    article.LastModifierUserId = userId;

                    await loginUserData.SaveChanges(article);
                    await fileReferenceWriter.ReplaceSourceReferencesAsync(
                        article.FK_WebsiteId,
                        new FileReferenceSource("Article", article.Id, "Published",
                            new Dictionary<string, string?>
                            {
                                ["Html"] = article.Html,
                                ["Css"] = article.Css,
                                ["Description"] = article.Description,
                                ["Subtitle"] = article.Subtitle
                            }),
                        userId);
                    if (manualEdit && article.HasPendingImportReview && HasManualDraftChange(dto, previousDraftHtml, previousDraftCss))
                        await ClearPendingImportReviewAsync(article);
                    response.Success = true;
                    response.Object = await CreateArticleImageCleanupOfferAsync(article, previousImages);
                }
                else throw new Exception("資料不存在");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            finally
            {
                await loginUserData.SetLogs(SerializeArticleContentAudit(dto), SerializeArticleContentResponseAudit(response));
            }
            return response;
        }
        public Task<ResponseMessageDto> SaveConten(ArticleSaveContenDto dto)
        {
            return SaveContenInternal(dto, writeAuditLog: true);
        }
        private async Task<ResponseMessageDto> SaveContenInternal(ArticleSaveContenDto dto, bool writeAuditLog)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                if (!await CanSaveArticleAsync(dto.Id))
                {
                    throw new Exception("此目錄已設定權限，您目前僅能檢視，不能儲存修改。");
                }

                var websiteId = await loginUserData.GetWebsiteId();
                var article = await db.Article.FirstOrDefaultAsync(e => e.Id == dto.Id && e.FK_WebsiteId == websiteId && !e.IsDeleted);

                if (article != null)
                {
                    var previousImages = writeAuditLog ? await CaptureArticleImageIdsAsync(article) : new HashSet<long>();
                    var normalized = await fileUploadAppService.NormalizeInlineImagesAsync(dto.SaveHtml, dto.SaveCss);
                    dto.SaveHtml = stringHandler.HtmlEncode(normalized.Html);
                    dto.SaveCss = normalized.Css;

                    var checktokenresponse = await tokenAppService.CheckToken(null);
                    var isLogin = checktokenresponse.IsLogin;

                    var Files = await fileUploadAppService.getArticleFiles(dto.Id);
                    var doc = htmlProcessor.LoadHtml(stringHandler.HtmlDecode(dto.SaveHtml));
                    var EditData = htmlProcessor.Find(doc, "[data-edit-type]");
                    var FileInsertNode = EditData.Where(d => d.GetAttributeValue("data-edit-type", "") == "File" || d.GetAttributeValue("data-edit-type", "") == "Files").ToList();

                    // 即使檔案已全部刪除，仍須清除 SaveHtml 內先前產生的檔案連結。
                    if (FileInsertNode.Any())
                    {
                        foreach (var node in FileInsertNode)
                        {
                            var nodeType = node.GetAttributeValue("data-edit-type", "");
                            var areaKey = node.GetAttributeValue("data-edit-key", "");
                            var isSingle = nodeType.Equals("File", StringComparison.OrdinalIgnoreCase);

                            var templateName = node.GetAttributeValue("data-edit-template", "");
                            var templateNode = !string.IsNullOrWhiteSpace(templateName) ? htmlProcessor.Find(doc, $"#{templateName}")?.FirstOrDefault() : null;

                            if (templateNode == null)
                            {
                                var format = isSingle ? "{value}" : "{index}. {value}";
                                var idAttr = !string.IsNullOrWhiteSpace(templateName) ? $@" id=""{templateName}""" : "";
                                var html = @$"<a{idAttr} class=""download-item link_with_icon do_not_rename d-flex text-decoration-none edit_lock align-items-center d-none"">
                                                                        <div class=""icon pe-2""></div>
                                                                        <span data-edit-label=""檔案名稱"" data-edit-type=""string"" data-edit-format=""{format}"" class=""file-name name""></span>
                                                                        <span class=""download-btn"">
                                                                            <i class=""fas fa-lock""></i>
                                                                            <span class=""download-text"">下載</span>
                                                                            <i class=""fas fa-lock-open""></i>
                                                                        </span>
                                                                      </a>";

                                templateNode = HtmlNode.CreateNode(html);
                                node.PrependChild(templateNode);
                            }

                            ClearGeneratedFileNodes(node);

                            var candidates = Files.Where(f => f.isVisible && f.areakey.Equals(areaKey, StringComparison.OrdinalIgnoreCase));

                            if (isSingle) candidates = candidates.Take(1);

                            var list = candidates.ToList();

                            if (list.Count > 0)
                            {
                                var actualIndex = 1;
                                foreach (var file in list)
                                {
                                    var child = templateNode.CloneNode(true);
                                    child.Attributes.Remove("id");
                                    child.SetAttributeValue("class", string.Join(" ", child.GetAttributeValue("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(c => c != "d-none")));

                                    FileHtmlNodeSet(child, file, actualIndex.ToString(), isLogin);
                                    actualIndex++;

                                    node.AppendChild(child);
                                }
                            }
                            else
                            {
                                node.AppendChild(HtmlNode.CreateNode("<div class=\"no-files-msg\">無相關檔案可顯示</div>"));
                            }
                        }

                        dto.SaveHtml = doc.DocumentNode.OuterHtml;
                    }

                    var clearsImportReview = writeAuditLog && article.HasPendingImportReview
                        && HasManualDraftChange(dto, article.SaveHtml, article.SaveCss);
                    article.SaveHtml = dto.SaveHtml;
                    article.SaveCss = dto.SaveCss;
                    await loginUserData.SaveChanges(article);
                    await fileReferenceWriter.ReplaceSourceReferencesAsync(
                        article.FK_WebsiteId,
                        new FileReferenceSource("Article", article.Id, "Draft",
                            new Dictionary<string, string?>
                            {
                                ["SaveHtml"] = article.SaveHtml,
                                ["SaveCss"] = article.SaveCss,
                                ["DataJson"] = article.DataJson
                            }),
                        await loginUserData.GetUserId());
                    if (clearsImportReview)
                        await ClearPendingImportReviewAsync(article);
                    response.Success = true;
                    if (writeAuditLog)
                        response.Object = await CreateArticleImageCleanupOfferAsync(article, previousImages);
                }
                else throw new Exception("資料不存在");
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
            }
            finally
            {
                if (writeAuditLog)
                {
                    await loginUserData.SetLogs(SerializeArticleContentAudit(dto), SerializeArticleContentResponseAudit(response));
                }
            }
            return response;
        }
        private bool HasManualDraftChange(ArticleSaveContenDto dto, string? previousHtml, string? previousCss)
        {
            return dto.EditorContentChanged != false
                && (!string.Equals(stringHandler.HtmlDecode(dto.SaveHtml), stringHandler.HtmlDecode(previousHtml), StringComparison.Ordinal)
                    || !string.Equals(dto.SaveCss ?? "", previousCss ?? "", StringComparison.Ordinal));
        }

        private async Task ClearPendingImportReviewAsync(Core.Models.Article article)
        {
            article.HasPendingImportReview = false;
            await db.SaveChangesAsync();
        }

        private static string SerializeArticleContentResponseAudit(ResponseMessageDto response)
        {
            // Confirmation tickets are scoped bearer values, not audit content.
            if (response.Object is ArticleImageCleanupOfferDto offer)
                return JsonConvert.SerializeObject(new { response.Success, response.Error, response.Message,
                    CleanupImageCount = offer.Count, CleanupCheckFailed = offer.CheckFailed });
            return JsonConvert.SerializeObject(response);
        }

        private static string SerializeArticleContentAudit(ArticleSaveContenDto dto)
        {
            // Rejected inputs must not put megabytes of image data into audit logs.
            if ((dto.SaveHtml?.Length ?? 0) > 1024 * 1024
                || dto.SaveHtml?.Contains("data:", StringComparison.OrdinalIgnoreCase) == true)
                return JsonConvert.SerializeObject(new { dto.Id, HtmlLength = dto.SaveHtml?.Length ?? 0, CssLength = dto.SaveCss?.Length ?? 0, ContentOmitted = true });
            return JsonConvert.SerializeObject(dto);
        }

        public async Task<GetFrontContenOutputDto> GetFrontConten(ArticleGetFrontContenInputDto dto)
        {
            if (dto.siteId == null)
            {
                dto.siteId = configuration.GetValue<long>("WebConfig:SiteId");
            }
            GetFrontContenOutputDto result = new GetFrontContenOutputDto();
            try
            {
                var side = await db.Websites.Where(e => e.Id == dto.siteId).FirstOrDefaultAsync();
                var articl = await db.Article.Where(e => e.Id == dto.articleId).Where(e => !e.IsDeleted).Where(e => !e.RemovedFromShelves).Where(e => e.FK_WebsiteId == dto.siteId).FirstOrDefaultAsync();
                if (side != null)
                {
                    result.SiteName = side.Title;
                    if (articl != null)
                    {
                        var sanitized = await EnsureArticleDisplayContentSanitizedAsync(articl);
                        result.Id = (int)articl.Id;
                        result.NoIndex = !articl.Visible;
                        result.Title = articl.Title;
                        result.Description = articl.Description;
                        result.LinkUrl = articl.LinkUrl ?? "";
                        result.Html = stringHandler.HtmlEncode(sanitized.Html);
                        result.Css = sanitized.Css;
                        result.Html = result.Html != null ? result.Html.Replace("&lt;body&gt;", "").Replace("&lt;/body&gt;", "") : result.Html;
                        result.CreationTime = articl.CreationTime;
                        result.EventStartDate = articl.EventStartDate;
                        result.EventEndDate = articl.EventEndDate;
                        result.LastModificationTime = articl.LastModificationTime ?? articl.CreationTime;
                        result.PopularVisible = articl.PopularVisible;
                        result.Popular = articl.PopularVisible ? articl.Popular : null;
                        var images = await fileUploadAppService.getImgFiles(new FileGetImgInputDto { Sid = articl.Id, Type = (int)FileBindTypeEnum.文章管理, Size = 1 });
                        if (images.Count > 0)
                        {
                            result.ImageUrl = images[0].Link;
                        }
                    }
                }
            }
            catch (Exception e)
            { }
            return result;
        }

        public async Task<ResponseMessageDto> RebuildContentWithFiles(long AId, bool filesChanged = false, bool rebuildContent = true)
        {
            ResponseMessageDto response = new ResponseMessageDto();

            try
            {
                var query = db.Article.Where(e => e.Id == AId);
                if (filesChanged)
                {
                    var websiteId = await loginUserData.GetWebsiteId();
                    if (!await CanSaveArticleAsync(AId))
                        return response;
                    query = query.Where(e => e.FK_WebsiteId == websiteId && !e.IsDeleted);
                }
                var article = await query.FirstOrDefaultAsync();
                if (article != null && filesChanged && !rebuildContent)
                {
                    if (article.HasPendingImportReview)
                        await ClearPendingImportReviewAsync(article);
                    response.Success = true;
                    return response;
                }
                if (article != null)
                {
                    var checktokenresponse = await tokenAppService.CheckToken(null);
                    var isLogin = checktokenresponse.IsLogin;
                    var orgName = await loginUserData.GetWebsiteOrgName();

                    var Files = await fileUploadAppService.getArticleFiles(AId);

                    var SaveDoc = htmlProcessor.LoadHtml(stringHandler.HtmlDecode(article.SaveHtml));
                    var SaveEditData = htmlProcessor.Find(SaveDoc, "[data-edit-type]");
                    var SaveeNode = SaveEditData
                        .Where(d => d.GetAttributeValue("data-edit-type", "") == "File" || d.GetAttributeValue("data-edit-type", "") == "Files")
                        .ToList();

                    var html = stringHandler.HtmlDecode(article.Html ?? "");
                    var Doc = htmlProcessor.LoadHtml(html);
                    var EditData = htmlProcessor.Find(Doc, "[data-edit-type]");
                    var Node = EditData
                        .Where(d => d.GetAttributeValue("data-edit-type", "") == "File" || d.GetAttributeValue("data-edit-type", "") == "Files")
                        .ToList();

                    // Files 為空代表最後一個檔案已刪除，仍須重建 SaveHtml 與前台 Html。
                    if (SaveeNode.Any())
                    {
                        // 後台編輯用 SaveHtml：
                        // 保留 /upload/{OrgName}/，因為後台是在同一套管理站讀取實體網站檔案。
                        FileInsertNode(SaveeNode, SaveDoc, Files, isLogin);
                        article.SaveHtml = SaveDoc.DocumentNode.OuterHtml;

                        if (Node.Any())
                        {
                            // 前台發佈用 Html：
                            // 先插入檔案，再移除網站代碼，保持前台路徑為 /upload/。
                            FileInsertNode(Node, Doc, Files, isLogin);

                            var frontHtml = Doc.DocumentNode.OuterHtml;
                            frontHtml = stringHandler.ResolveFrontUploadPath(frontHtml, orgName);

                            var sanitized = await SanitizeArticlePublishedContentAsync(
                                article.FK_WebsiteId,
                                article.Id,
                                frontHtml,
                                article.Css ?? "",
                                true
                            );

                            article.PageText = await SharedTables.SharedTableContent.WithTableTextAsync(db, htmlProcessor, article.FK_WebsiteId, sanitized.Html, htmlProcessor.text(sanitized.Html));
                            article.Html = stringHandler.HtmlEncode(sanitized.Html);
                            article.Css = sanitized.Css;
                        }

                        await loginUserData.SaveChanges(article);
                        response.Success = true;
                    }
                    if (filesChanged)
                    {
                        if (article.HasPendingImportReview)
                            await ClearPendingImportReviewAsync(article);
                        response.Success = true;
                    }
                }
            }
            catch (Exception ex)
            {
                response.Success = false;
                response.Message = ex.Message;
                response.Error = ex.Message;
            }

            return response;
        }

        private Task<HtmlSanitizeResult> SanitizeArticlePublishedContentAsync(
            long websiteId,
            long articleId,
            string html,
            string css,
            bool force = false)
        {
            return htmlSanitizeService.EnsurePublicContentAsync(new HtmlSanitizeInput
            {
                WebsiteId = websiteId,
                SourceType = HtmlSanitizeSourceType.文章,
                SourceId = articleId,
                ContentKey = "Published",
                SanitizePolicy = "PublicHtml",
                Html = html ?? "",
                Css = css ?? "",
                Force = force
            });
        }

        private async Task<(string Html, string Css)> EnsureArticleDisplayContentSanitizedAsync(Core.Models.Article article)
        {
            var html = stringHandler.HtmlDecode(article.Html ?? "");
            var css = article.Css ?? "";
            var restoredHtml = htmlSanitizeService.RepairLegacyPublishedHtml(
                html,
                stringHandler.HtmlDecode(article.SaveHtml ?? "")
            );
            var repairedLegacyHtml = !string.Equals(html, restoredHtml, StringComparison.Ordinal);
            var sanitized = await SanitizeArticlePublishedContentAsync(
                article.FK_WebsiteId,
                article.Id,
                restoredHtml,
                css,
                repairedLegacyHtml
            );

            if (sanitized.WasSanitized)
            {
                article.Html = stringHandler.HtmlEncode(sanitized.Html);
                article.Css = sanitized.Css;
                article.PageText = await SharedTables.SharedTableContent.WithTableTextAsync(db, htmlProcessor, article.FK_WebsiteId, sanitized.Html, htmlProcessor.text(sanitized.Html));
                await loginUserData.SaveChanges(article);
            }

            return (sanitized.Html, sanitized.Css);
        }
        void FileInsertNode(List<HtmlNode> FileInsertNode, HtmlDocument Doc, List<FileGetArticleDisplayDto> Files, bool isLogin)
        {
            foreach (var node in FileInsertNode)
            {
                var nodeType = node.GetAttributeValue("data-edit-type", "");
                var areaKey = node.GetAttributeValue("data-edit-key", "");
                var isSingle = nodeType.Equals("File", StringComparison.OrdinalIgnoreCase);

                var templateName = node.GetAttributeValue("data-edit-template", "");
                var templateNode = !string.IsNullOrWhiteSpace(templateName) ? htmlProcessor.Find(Doc, $"#{templateName}")?.FirstOrDefault() : null;

                if (templateNode == null)
                {
                    var format = isSingle ? "{value}" : "{index}. {value}";
                    var idAttr = !string.IsNullOrWhiteSpace(templateName) ? $@" id=""{templateName}""" : "";
                    var html = @$"<a{idAttr} class=""download-item link_with_icon do_not_rename d-flex text-decoration-none edit_lock align-items-center d-none"">
                                                                    <div class=""icon pe-2""></div>
                                                                    <span data-edit-label=""檔案名稱"" data-edit-type=""string"" data-edit-format=""{format}"" class=""file-name name""></span>
                                                                    <span class=""download-btn"">
                                                                        <i class=""fas fa-lock""></i>
                                                                        <span class=""download-text"">下載</span>
                                                                        <i class=""fas fa-lock-open""></i>
                                                                    </span>
                                                                  </a>";

                    templateNode = HtmlNode.CreateNode(html);
                    node.PrependChild(templateNode);
                }

                ClearGeneratedFileNodes(node);

                var candidates = Files.Where(f => f.isVisible && f.areakey.Equals(areaKey, StringComparison.OrdinalIgnoreCase));

                if (isSingle) candidates = candidates.Take(1);

                var list = candidates.ToList();

                if (list.Count > 0)
                {
                    var actualIndex = 1;
                    foreach (var file in list)
                    {
                        var child = templateNode.CloneNode(true);
                        child.Attributes.Remove("id");
                        child.SetAttributeValue("class", string.Join(" ", child.GetAttributeValue("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(c => c != "d-none")));

                        FileHtmlNodeSet(child, file, actualIndex.ToString(), isLogin);
                        actualIndex++;

                        node.AppendChild(child);
                    }
                }
                else
                {
                    node.AppendChild(HtmlNode.CreateNode("<div class=\"no-files-msg\">無相關檔案可顯示</div>"));
                }
            }
        }
        void ClearGeneratedFileNodes(HtmlNode node)
        {
            // 自訂檔案樣板不一定是 a.download-item；實際產生的檔案節點都會帶 data-fid。
            node.SelectNodes(".//*[@data-fid]")?.ToList().ForEach(n => n.Remove());

            // 相容尚未帶 data-fid 的舊版預設檔案節點，但保留 d-none 隱藏樣板。
            node.SelectNodes(".//a[contains(concat(' ', normalize-space(@class), ' '), ' download-item ') and not(contains(concat(' ', normalize-space(@class), ' '), ' d-none '))]")
                ?.ToList()
                .ForEach(n => n.Remove());

            // 避免多次重建後累積「無檔案」訊息。
            node.SelectNodes(".//*[contains(concat(' ', normalize-space(@class), ' '), ' no-files-msg ')]")
                ?.ToList()
                .ForEach(n => n.Remove());
        }
        // 將之前前台才載入檔案的先全部Run一遍
        // 2026/05/14 21:15 正式站Run過一次
        public async Task<ResponseMessageDto> RebuildAllContentWithFiles()
        {
            ResponseMessageDto response = new ResponseMessageDto();
            var articles = await db.Article.ToListAsync();
            try
            {
                foreach (var article in articles)
                {
                    var doc = htmlProcessor.LoadHtml(stringHandler.HtmlDecode(article.Html));
                    var EditData = htmlProcessor.Find(doc, "[data-edit-type]");
                    var FileInsertNode = EditData.Where(d => d.GetAttributeValue("data-edit-type", "") == "File" || d.GetAttributeValue("data-edit-type", "") == "Files").ToList();

                    if (FileInsertNode.Any())
                    {
                        await RebuildContentWithFiles(article.Id);
                    }
                }
                response.Success = true;
            }
            catch (Exception ex)
            {
                response.Message = ex.Message;
            }
            return response;
        }
        private void FileHtmlNodeSet(HtmlNode MainNode, FileGetArticleDisplayDto File, string index, bool IsLogin)
        {
            MainNode.SetAttributeValue("download", File.Name);
            MainNode.SetAttributeValue("data-fid", File.Id.ToString());
            MainNode.SetAttributeValue("data-extension", File.Extension);

            if (File.isEncryption)
            {
                MainNode.SetAttributeValue("href", "");
                MainNode.SetAttributeValue("class", $"btn_downloadEncryptedFile do_not_rename {MainNode.GetAttributeValue("class", "")}");
            }
            else
            {
                MainNode.SetAttributeValue("href", File.Link[0]);
                MainNode.SetAttributeValue("class", $"do_not_rename {MainNode.GetAttributeValue("class", "")}");
            }

            var namenode = MainNode.SelectSingleNode(".//*[" + "contains(concat(' ', normalize-space(@class), ' '), ' file-name ') " + "or contains(concat(' ', normalize-space(@class), ' '), ' name ')" + "]");
            if (namenode != null)
            {
                var format = namenode.GetAttributeValue("data-edit-format", "");
                if (format != "") File.Name = format.Replace("{index}", index).Replace("{value}", File.Name);
                namenode.RemoveAllChildren();
                namenode.AppendChild(namenode.OwnerDocument.CreateTextNode(File.Name));
            }

            var downloadbtnNode = MainNode.SelectSingleNode(".//*[contains(concat(' ', normalize-space(@class), ' '), ' download-btn ')]");

            if (downloadbtnNode != null)
            {
                HtmlNode insidenode = null;
                if (File.isEncryption)
                {
                    if (IsLogin) insidenode = downloadbtnNode.SelectSingleNode(".//*[contains(concat(' ', normalize-space(@class), ' '), ' lock-open ')]") ?? HtmlNode.CreateNode("<i class=\"lock-open fas fa-lock-open\"></i>");
                    else insidenode = downloadbtnNode.SelectSingleNode(".//*[contains(concat(' ', normalize-space(@class), ' '), ' lock ')]") ?? HtmlNode.CreateNode("<i class=\"lock fas fa-lock\"></i>");
                }
                else insidenode = downloadbtnNode.SelectSingleNode(".//*[contains(concat(' ', normalize-space(@class), ' '), ' default ')]") ?? HtmlNode.CreateNode("<span class=\"default\">下載</span>");

                if (insidenode != null)
                {
                    downloadbtnNode.RemoveAllChildren();
                    downloadbtnNode.AppendChild(insidenode.CloneNode(true));
                }
            }
            else if (File.isEncryption && !IsLogin)
            {
                downloadbtnNode = HtmlNode.CreateNode("<span class=\"download-btn\"><i class=\"fas fa-lock\"></i></span>");
                MainNode.AppendChild(downloadbtnNode);
            }
        }
        public async Task<ResponseMessageDto> FindArticleOrgName(long Id)
        {
            ResponseMessageDto response = new ResponseMessageDto();
            try
            {
                var siteData = await loginUserData.GetAllFrontWebsiteIdAndOrgName();
                var siteids = siteData.Select(x => x.Id).ToList();
                var ariricle = await db.Article.Where(e => siteids.Contains(e.FK_WebsiteId) && e.Id == Id && !e.RemovedFromShelves).FirstOrDefaultAsync();
                if (ariricle == null) throw new Exception("文章不存在");
                var orgName = siteData.FirstOrDefault(e => e.Id == ariricle.FK_WebsiteId)?.OrgName ?? "";
                if (string.IsNullOrEmpty(orgName)) throw new Exception("文章不存在於您的網站或子網站");
                response.Message = orgName;
                response.Success = true;
            }
            catch (Exception e)
            {
                response.Message = e.Message;
            }
            return response;
        }
    }
}
