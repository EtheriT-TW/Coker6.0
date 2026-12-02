using AutoMapper;
using EtheriT.Coker.Application.Dto;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.Shared.Dto.WebMenu;
using EtheriT.Coker.Application.Shared.Dto.Webs;
using EtheriT.Coker.Application.Webs.Dto;
using EtheriT.Coker.Application.Shared.i18n;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualBasic;
using Newtonsoft.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Linq;
using EtheriT.Coker.Application.Authorization;
using System.Xml.Linq;
using Hangfire.Storage;
using EtheriT.Coker.Application.Shared.Authorization;
using EtheriT.Coker.Application.Shared.Dto.enumType.OAuth;

namespace EtheriT.Coker.Application
{
    public class WebsiteApplication : IWebsiteApplication
    {
        private readonly CokerDbContext db;
        private readonly LoginUserData loginUserData;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly string ApplicationName;
        private readonly IFileUploadAppService fileUploadAppService;
        private readonly IConfiguration Configuration;
        private readonly IMapper mapper;
        private readonly ICookieManagerAppService cookieManager;
        public WebsiteApplication(
            CokerDbContext db,
            LoginUserData loginUserData,
            IConfiguration Configuration,
            IHttpContextAccessor httpContextAccessor,
            IFileUploadAppService fileUploadAppService,
            IMapper mapper,
            ICookieManagerAppService cookieManager
        )
        {
            this.db = db;
            this.httpContextAccessor = httpContextAccessor;
            this.loginUserData = loginUserData;
            this.Configuration = Configuration;
            this.fileUploadAppService = fileUploadAppService;
            this.mapper = mapper;
            this.cookieManager = cookieManager;
            ApplicationName = "Website";

        }
        public async Task<DefaultDataDto> GetDefaultData(long siteId, string? website)
        {
            var items = ReadOnlyRequestItems();
            var requestKey = (typeof(WebsiteApplication), "default", siteId, website);
            if (items != null && items.TryGetValue(requestKey, out var cached) && cached is DefaultDataDto snapshot)
            {
                if (snapshot.Id > 0) L.local = snapshot.locale;
                return CopyDefaultData(snapshot);
            }
            DefaultDataDto defaultData = new DefaultDataDto();

            long fid = siteId;
            string ParntOrgNames = "";
            if (website != null && !website.Equals("upload"))
            {
                ParntOrgNames = await GetParntOrgName(fid);
                var tempid = await GetSiteId(siteId, website.ToString());
                if (tempid != 0)
                {
                    siteId = tempid;
                }
            }
            var site = await db.Websites.Where(e => e.Id == siteId).Where(e => !e.IsDeleted).FirstOrDefaultAsync();
            if (site != null)
            {
                L.local = site.Locale;
                defaultData = new DefaultDataDto
                {
                    Id = site.Id,
                    OrgName = site.OrgName,
                    ParntOrgNames = ParntOrgNames,
                    Layout_Type = site.LayoutType ?? 0,
                    Level = (WebsiteLevelEnum)site.Level,
                    locale = site.Locale,
                    Root = site.DefaultUrl,
                    Description = site.Description,
                    Css = site.Css
                };
                if (!string.IsNullOrEmpty(defaultData.Root))
                    defaultData.Root = Regex.Replace(defaultData.Root, "/$", "");
                defaultData.View = defaultData.Layout_Type == 0 ? "Default" : $"Layout_{defaultData.Layout_Type}";
                defaultData.OrgName = (defaultData.OrgName == null || defaultData.OrgName == "") ? "Page" : defaultData.OrgName;

            }
            if (items != null) items[requestKey] = CopyDefaultData(defaultData);
            return defaultData;
        }

        // Only resolve an existing main-site menu. Never infer a missing separator or
        // treat a child site's code as a main-site page with the same name.
        public async Task<string?> ResolveMainWebsitePathAsync(long siteId, string escapedPath)
        {
            if (string.IsNullOrEmpty(escapedPath) || !escapedPath.StartsWith('/') ||
                escapedPath.StartsWith("//") || escapedPath.IndexOfAny(['?', '#', '\\', '\r', '\n']) >= 0)
                return null;

            var path = Uri.UnescapeDataString(escapedPath);
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0 || path.Contains("//") ||
                path.Any(char.IsControl) || path.Contains('\\') ||
                segments.Any(segment => segment is "." or ".." || segment.Contains('%')))
                return null;

            var first = segments[0];
            // These roots belong to infrastructure, not content-page aliases.
            if (new[] { "api", "embed", ".well-known", "robots.txt", "sitemap", "sitemap.xml",
                "upload", "css", "js", "images", "Shared", "lib", "Error" }
                .Contains(first, StringComparer.OrdinalIgnoreCase))
                return null;

            var mainCode = await db.Websites.AsNoTracking()
                .Where(site => site.Id == siteId && !site.IsDeleted)
                .Select(site => site.OrgName).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(mainCode) ||
                string.Equals(first, mainCode, StringComparison.OrdinalIgnoreCase))
                return null;

            var normalizedFirst = first.ToLowerInvariant();
            var childIds = db.MappingWebsiteRelationship
                .Where(link => link.FatherId == siteId && !link.IsDeleted)
                .Select(link => link.WebsiteId);
            if (await db.Websites.AsNoTracking().AnyAsync(site =>
                !site.IsDeleted && childIds.Contains(site.Id) &&
                site.OrgName != null && site.OrgName.ToLower() == normalizedFirst))
                return null;

            var exists = await db.WebMenus.AsNoTracking().AnyAsync(menu =>
                menu.FK_WebsiteId == siteId && !menu.IsDeleted && !menu.RemovedFromShelves &&
                menu.Visible && menu.RouterName != null && menu.RouterName.ToLower() == normalizedFirst);
            return exists ? $"/{Uri.EscapeDataString(mainCode)}{escapedPath}" : null;
        }

        private IDictionary<object, object?>? ReadOnlyRequestItems()
        {
            var context = httpContextAccessor.HttpContext;
            return context != null && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
                ? context.Items : null;
        }

        private static DefaultDataDto CopyDefaultData(DefaultDataDto value) => new()
        {
            Id = value.Id, OrgName = value.OrgName, ParntOrgNames = value.ParntOrgNames,
            Layout_Type = value.Layout_Type, Level = value.Level, locale = value.locale,
            Root = value.Root, Description = value.Description, Css = value.Css, View = value.View
        };

        private static List<WebsiteDataDto> CopyWebsiteData(List<WebsiteDataDto> values) => values.Select(value => new WebsiteDataDto
        {
            Id = value.Id, Title = value.Title, OrgName = value.OrgName, Logo = value.Logo,
            Contact = value.Contact, ContactMail = value.ContactMail, isSubsite = value.isSubsite
        }).ToList();
        public async Task<int> GetLayoutType(long Id)
        {
            var data = await (from w in db.Websites
                              where w.Id == Id
                              select w.LayoutType).FirstOrDefaultAsync();

            return data == null ? 0 : int.Parse(data.ToString());
        }
        public async Task<string> GetOrgName(long Id)
        {
            var data = await (from w in db.Websites
                              where w.Id == Id
                              select w.OrgName).FirstOrDefaultAsync();

            return data == null ? "Page" : data.ToString();
        }
        private async Task<string> GetParntOrgName(long Id)
        {
            var re = await db.MappingWebsiteRelationship
                .Where(e => !e.IsDeleted)
                .Where(e => e.FatherId == Id)
                .Select(e => e.WebsiteId).ToListAsync();
            var data = await (from w in db.Websites
                              where w.Id == Id || re.Contains(w.Id)
                              select w.OrgName).ToListAsync();

            return data == null ? "" : String.Join("|", data.ToArray());
        }
        public async Task<long> GetSiteId(long father_id, string key)
        {
            var childId = await (from w in db.MappingWebsiteRelationship
                                 where w.FatherId == father_id
                                 select w.WebsiteId).ToListAsync();
            if (childId.Count() > 0)
            {
                var id = await (from w in db.Websites
                                where w.OrgName == key
                                select w.Id).FirstOrDefaultAsync();
                if (childId.Contains(id))
                {
                    return id;
                }
            }
            return 0;
        }

        [Authorize]
        public async Task<List<WebsDto>> GetAll()
        {
            ClaimsPrincipal user = httpContextAccessor.HttpContext?.User;
            string name = user.Identity?.Name;
            bool isysUser = await loginUserData.isSystemUser();
            IQueryable<WebsDto> datas;
            if (isysUser)
            {
                datas = from w in db.Websites
                        select new WebsDto
                        {
                            Id = w.Id,
                            Name = w.Title,
                            OrgName = w.OrgName,
                            Description = w.Description ?? "",
                            Images = w.Icon ?? ""
                        };
            }
            else
            {
                datas = from w in db.Websites
                        join bind in db.MappingUserAndWebsites on w.Id equals bind.WebsiteId
                        join u in db.Users on bind.UserId equals u.Id
                        where u.Account == name
                        select new WebsDto
                        {
                            Id = w.Id,
                            Name = w.Title,
                            OrgName = w.OrgName,
                            Description = w.Description ?? "",
                            Images = w.Icon ?? ""
                        };
            }
            if (datas.Any())
            {
                long siteId = await loginUserData.GetWebsiteId();
                var output = await datas.ToListAsync();
                foreach (var data in output)
                {
                    if (!data.Images.Contains(data.OrgName)) data.Images = data.Images.Replace("/upload/", $"/upload/{data.OrgName}/");
                }
                if (siteId == 0 && output.Any())
                {
                    siteId = output.FirstOrDefault().Id;
                    await Exchange(new WebExchangeDto { Id = siteId });
                }
                var item = output.Find(e => e.Id == siteId);
                if (item != null) item.Check = true;
                return output;
            }
            else return new List<WebsDto>();
        }
        [Authorize]
        public async Task<WebsPageDto> GetPageAll(int? page)
        {
            ClaimsPrincipal user = httpContextAccessor.HttpContext?.User;
            string name = user.Identity?.Name;
            bool isysUser = await loginUserData.isSystemUser();
            WebsPageDto output = new WebsPageDto();
            List<WebsDto> data;
            if (isysUser)
            {
                data = await (from w in db.Websites
                              select new WebsDto
                              {
                                  Id = w.Id,
                                  Name = w.Title,
                                  OrgName = w.OrgName,
                                  Description = w.Description ?? "",
                                  Images = w.Icon ?? "/favicon.ico"
                              }).ToListAsync();
            }
            else
            {
                data = await (from w in db.Websites
                              join bind in db.MappingUserAndWebsites on w.Id equals bind.WebsiteId
                              join u in db.Users on bind.UserId equals u.Id
                              where u.Account == name
                              select new WebsDto
                              {
                                  Id = w.Id,
                                  Name = w.Title,
                                  OrgName = w.OrgName,
                                  Description = w.Description ?? "",
                                  Images = w.Icon ?? "/favicon.ico"
                              }).ToListAsync();
            }
            if (data.Any())
            {
                if (data.Count > 12) data = data.OrderByDescending(e => e.Id).ToList();
                foreach (var d in data)
                {
                    if (!d.Images.Contains(d.OrgName)) d.Images = d.Images.Replace("/upload/", $"/upload/{d.OrgName}/");
                }
                long siteId = await loginUserData.GetWebsiteId();
                if (siteId == 0 && data.Any())
                {
                    siteId = data.FirstOrDefault().Id;
                    await Exchange(new WebExchangeDto { Id = siteId });
                }
                var item = data.Find(e => e.Id == siteId);
                if (item != null)
                {
                    var item_index = data.FindIndex(e => e.Id == siteId);
                    output.TotalPage = (int)Math.Ceiling((data.Count / 24.0));
                    item.Check = true;
                    if (page != null)
                    {
                        if (page <= Math.Ceiling((data.Count / 24.0))) data = data.Skip(((int)page - 1) * 24).Take(24).ToList();
                        else data = data.Skip(((int)(Math.Ceiling(data.Count / 24.0)) - 1) * 24).Take(24).ToList();
                        output.PageNow = (int)page;
                    }
                    else
                    {
                        data = data.Skip((item_index / 24) * 24).Take(24).ToList();
                        output.PageNow = item_index / 24 + 1;
                    }
                }
                else data = data.Take(24).ToList();
                output.webs = data;
                return output;
            }
            else return new WebsPageDto();
        }
        [Authorize]
        public async Task<List<WebsDto>> GetSwitcherAll()
        {
            ClaimsPrincipal user = httpContextAccessor.HttpContext?.User;
            string name = user.Identity?.Name;
            bool isysUser = await loginUserData.isSystemUser();

            IQueryable<WebsDto> query;
            if (isysUser)
            {
                query = from w in db.Websites
                        select new WebsDto
                        {
                            Id = w.Id,
                            Name = w.Title,
                            OrgName = w.OrgName,
                            Description = w.Description ?? "",
                            Images = w.Icon ?? "/favicon.ico",
                            DefaultUrl = w.DefaultUrl ?? ""
                        };
            }
            else
            {
                query = from w in db.Websites
                        join bind in db.MappingUserAndWebsites on w.Id equals bind.WebsiteId
                        join u in db.Users on bind.UserId equals u.Id
                        where u.Account == name
                        select new WebsDto
                        {
                            Id = w.Id,
                            Name = w.Title,
                            OrgName = w.OrgName,
                            Description = w.Description ?? "",
                            Images = w.Icon ?? "/favicon.ico",
                            DefaultUrl = w.DefaultUrl ?? ""
                        };
            }

            var output = await query.ToListAsync();
            if (!output.Any()) return output;

            if (output.Count > 12) output = output.OrderByDescending(e => e.Id).ToList();

            var websiteIds = output.Select(e => e.Id).ToList();
            var companyMappings = await db.MappingCompanyAndWebsites
                .Where(e => websiteIds.Contains(e.FK_WebsiteId))
                .Where(e => !e.IsDeleted && e.Company != null && !e.Company.IsDeleted)
                .Select(e => new
                {
                    WebsiteId = e.FK_WebsiteId,
                    CompanyName = e.Company!.Name
                })
                .ToListAsync();

            var companyNamesByWebsite = companyMappings
                .Where(e => !string.IsNullOrWhiteSpace(e.CompanyName))
                .GroupBy(e => e.WebsiteId)
                .ToDictionary(
                    e => e.Key,
                    e => e.Select(x => x.CompanyName).Distinct().ToList());

            long siteId = await loginUserData.GetWebsiteId();
            if (siteId == 0)
            {
                siteId = output.First().Id;
                await Exchange(new WebExchangeDto { Id = siteId });
            }

            foreach (var website in output)
            {
                if (!string.IsNullOrEmpty(website.Images)
                    && !string.IsNullOrEmpty(website.OrgName)
                    && !website.Images.Contains(website.OrgName))
                {
                    website.Images = website.Images.Replace("/upload/", $"/upload/{website.OrgName}/");
                }

                if (companyNamesByWebsite.TryGetValue(website.Id, out var companyNames))
                    website.CompanyNames = companyNames;

                website.Check = website.Id == siteId;
            }

            return output;
        }
        public async Task<List<WebsiteDataDto>> GetAllData(long SiteId)
        {
            var items = ReadOnlyRequestItems();
            var requestKey = (typeof(WebsiteApplication), "all", SiteId);
            if (items != null && items.TryGetValue(requestKey, out var cached) && cached is List<WebsiteDataDto> snapshot)
                return CopyWebsiteData(snapshot);
            var issubsite = await (from w in db.MappingWebsiteRelationship
                                   where w.WebsiteId == SiteId
                                   where w.IsDeleted != true
                                   select w.Id).ToListAsync();
            var date = await (from w in db.Websites
                              where w.Id == SiteId
                              where w.IsDeleted != true
                              select new WebsiteDataDto
                              {
                                  Id = w.Id,
                                  Title = w.Title ?? "",
                                  OrgName = w.OrgName ?? "",
                                  Logo = w.Logo ?? "",
                                  Contact = w.Contact,
                                  ContactMail = w.ContactMail,
                                  isSubsite = issubsite == null ? false : true,
                              }).ToListAsync();
            if (date != null) {
                foreach (var item in date)
                {
                    if (string.IsNullOrEmpty(item.Logo)) {
                        var logo = await fileUploadAppService.getImgFiles( new Shared.Dto.Files.FileGetImgInputDto { 
                            Sid = item.Id,
                           Type = (int)FileBindTypeEnum.網站Logo,
                        });
                        if(logo.Any())
                            item.Logo = logo.FirstOrDefault().Link;
                    }
                }
            }
            if (items != null) items[requestKey] = CopyWebsiteData(date);
            return date;
        }
        public async Task<Company.CompanyDto?> GetCompanyData(long siteId)
        {
            return await db.MappingCompanyAndWebsites
                .AsNoTracking()
                .Where(e => !e.IsDeleted && e.FK_WebsiteId == siteId)
                .Where(e => e.Company != null && !e.Company.IsDeleted)
                .OrderBy(e => e.Id)
                .Select(e => new Company.CompanyDto
                {
                    Id = (int)e.Company!.Id,
                    Name = e.Company.Name ?? string.Empty,
                    TaxID = e.Company.TaxID ?? string.Empty,
                    Contact = e.Company.Contact ?? string.Empty,
                    Email = e.Company.Email ?? string.Empty,
                    Address = e.Company.Address ?? string.Empty,
                    AddressCountry = e.Company.AddressCountry,
                    AddressRegion = e.Company.AddressRegion,
                    AddressLocality = e.Company.AddressLocality,
                    PostalCode = e.Company.PostalCode,
                    StreetAddress = e.Company.StreetAddress
                })
                .FirstOrDefaultAsync();
        }
        public async Task<ResponseMessageDto> GetPrivacyAndTerms()
        {
            var response = new ResponseMessageDto() { Success = false };
            var websiteid = await loginUserData.GetWebsiteId();
            long privacy_id = 0;
            long terms_id = 0;
            try
            {
                var privacy = await db.WebMenus.Where(e => !e.IsDeleted && e.FK_WebsiteId == websiteid && e.RouterName == "footer_privacy").FirstOrDefaultAsync();
                if (privacy != null) privacy_id = privacy.Id;
                var terms = await db.WebMenus.Where(e => !e.IsDeleted && e.FK_WebsiteId == websiteid && e.RouterName == "terms").FirstOrDefaultAsync();
                if (terms != null) terms_id = terms.Id;
                response.Success = true;
                response.Message = $"{privacy_id} {terms_id}";
                return response;
            }
            catch (Exception ex)
            {
                response.Error = ex.Message;
                return response;
            }

        }
        public async Task<ResponseMessageDto> Exchange(WebExchangeDto dto)
        {
            ResponseMessageDto responseMessageDto = new ResponseMessageDto();
            try
            {
                if ((await loginUserData.CheckedWebSiteId(dto.Id)))
                {
                    long usetId = await loginUserData.GetUserId();
                    Guid secret = loginUserData.GetSecret();
                    var token = await db.Tokens
                                        .Where(t => t.id == secret)
                                        .Where(t => t.UserID == usetId)
                                        .FirstOrDefaultAsync();
                    var user = await db.Users.Where(e => e.Id == usetId).FirstOrDefaultAsync();
                    if (token != null)
                    {
                        token.websiteId = dto.Id;
                        responseMessageDto.Message = dto.Id.ToString();
                        await db.SaveChangesAsync();
                        cookieManager.Set(
                            "LastWebSite",
                            dto.Id.ToString(),
                            CookiePurposeEnum.LastWebsite);
                        responseMessageDto.Success = true;
                    }
                    else throw new Exception("金鑰失效");
                }
                else throw new Exception("網站不存在");
            }
            catch (Exception e)
            {
                responseMessageDto.Success = false;
                responseMessageDto.Error = e.Message;
            }
            await loginUserData.SetLogs(JsonConvert.SerializeObject(dto), JsonConvert.SerializeObject(responseMessageDto));
            return responseMessageDto;
        }
        public async Task<GetFrontContenOutputDto> GetPrivacyConten(GetFrontContenInputDto dto)
        {
            if (dto.siteId == null)
            {
                dto.siteId = Configuration.GetValue<long>("WebConfig:SiteId");
            }
            GetFrontContenOutputDto result = new GetFrontContenOutputDto();
            try
            {
                var side = await db.Websites.Where(e => e.Id == dto.siteId).FirstOrDefaultAsync();
                if (side != null)
                {
                    result.SiteName = side.Title;
                    result.LastModificationTime = null;
                    result.Html = (result.Html ?? "").Replace("&lt;body&gt;", "").Replace("&lt;/body&gt;", "");
                    result.CurrentUrl = $"/Privacy";
                    result.VisibleFooter = true;
                    result.VisibleHeader = true;
                }
            }
            catch { }
            return result;
        }
        public async Task<WebsiteEditOutputDto> GetWebsiteData()
        {
            WebsiteEditOutputDto result = new WebsiteEditOutputDto { Success = false, Website = new WebsiteEditDto(), Company = new Company.CompanyDto() };
            long siteId = await loginUserData.GetWebsiteId();
            try
            {
                var data = await db.Websites.Include(e => e.Company).Where(e => e.Id == siteId).Where(e => !e.IsDeleted).FirstOrDefaultAsync();
                if (data != null)
                {
                    var cid = data.Company.Where(e => !e.IsDeleted).Select(e => e.FK_CompanyId).ToList();
                    var com = await db.Companies.Where(e => cid.Contains(e.Id)).Where(e => !e.IsDeleted).FirstOrDefaultAsync();
                    mapper.Map(data, result.Website);
                    mapper.Map(com, result.Company);
                    Company.CompanyAddress.PrepareDisplay(result.Company);
                    result.Success = true;
                }
                else throw new Exception("網站不存在");
            }
            catch (Exception e)
            {
                result.Error = e.Message;
            }
            return result;
        }
        public async Task<ResponseMessageDto> Save(WebsiteEditDto dto)
        {
            var response = new ResponseMessageDto() { Success = false };
            var websiteid = await loginUserData.GetWebsiteId();
            try
            {
                if (websiteid == 0) throw new Exception("未再登入狀態");
                var data = await db.Websites.Where(e => e.Id == websiteid).Where(e => !e.IsDeleted).FirstOrDefaultAsync();

                if (data == null) throw new Exception("網站不存在");
                mapper.Map(dto, data);
                await loginUserData.SaveChanges(data);
                response.Success = true;
            }
            catch (Exception e)
            {
                response.Error = e.Message;
            }
            await loginUserData.SetLogs(JsonConvert.SerializeObject(dto), JsonConvert.SerializeObject(response));
            return response;
        }
        public async Task<ResponseMessageDto> LoadFrameCss()
        {
            var response = new ResponseMessageDto() { Success = false };
            var websiteid = await loginUserData.GetWebsiteId();
            try
            {
                if (websiteid == 0) throw new Exception("未再登入狀態");
                var data = await db.Websites.Where(e => e.Id == websiteid).FirstOrDefaultAsync();
                if (data == null) throw new Exception("網站不存在");
                response.Message = data.Css;
                response.Success = true;
            }
            catch (Exception e)
            {
                response.Error = e.Message;
            }
            return response;
        }
        public async Task<ResponseMessageDto> SettingCss(FrameCssDto dto)
        {
            var response = new ResponseMessageDto() { Success = false };
            var websiteid = await loginUserData.GetWebsiteId();
            try
            {
                if (websiteid == 0) throw new Exception("未再登入狀態");
                var data = await db.Websites.Where(e => e.Id == websiteid).FirstOrDefaultAsync();
                if (data == null) throw new Exception("網站不存在");
                data.Css = dto.Css;
                response.Success = true;
                await loginUserData.SetLogs(JsonConvert.SerializeObject(dto), JsonConvert.SerializeObject(response));
            }
            catch (Exception e)
            {
                response.Error = e.Message;
            }
            return response;
        }
        public async Task<string> GetDomain(long Id = 0) {
            if (Id == 0) {
                Id = Configuration.GetValue<long>("WebConfig:SiteId");
            }
            return await db.Websites.Where(e => e.Id == Id).Where(e => !e.IsDeleted).Select(e => e.DefaultUrl).FirstOrDefaultAsync() ?? "";
        }
        public async Task<bool> hasManySystem() { 
            var siteId = await loginUserData.GetWebsiteId();
            if(siteId == 0) siteId = Configuration.GetValue<long>("WebConfig:SiteId");
            return db.MappingWebsiteRelationship.Where(e => (e.FatherId == siteId || e.WebsiteId == siteId)).Count() > 0;
        }
    }
}
