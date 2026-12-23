using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EtheriT.Coker.Application;
using EtheriT.Coker.Application.BackgroundJob;
using EtheriT.Coker.Application.Common;
using EtheriT.Coker.Application.FileManagement;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Shared;
using EtheriT.Coker.Application.Shared.Ai;
using EtheriT.Coker.Application.Shared.Dto.enumType;
using EtheriT.Coker.Application.SiteCrawl;
using EtheriT.Coker.Core.Models;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Directory = System.IO.Directory;

var root = Directory.GetCurrentDirectory();
var name = Path.GetFileName(root);
if (!Regex.IsMatch(name, "^CokerUrl_[0-9a-f]{32}$") || Path.GetDirectoryName(root) != Path.TrimEndingDirectorySeparator(Path.GetTempPath()))
    throw new Exception("Only an isolated temporary directory is allowed.");
var upload = Directory.CreateDirectory(Path.Combine(root,"upload","lab")).FullName;
var connection = $@"Server=(localdb)\{name};Database={name};AttachDbFilename={Path.Combine(root,"Test.mdf")};Integrated Security=true;Encrypt=false;Connect Timeout=30";
var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = root, EnvironmentName = "Development" });
builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Error);
builder.Environment.WebRootPath = Directory.CreateDirectory(Path.Combine(root,"wwwroot")).FullName;
var services = builder.Services;
var config = builder.Configuration;
config["VirtualDirectory:Upload"] = upload;
config["SystemLinks:PublicUrl"] = "https://legacy.invalid";
services.AddLogging();
services.AddLocalization();
services.AddControllersWithViews();
services.AddMemoryCache();
services.AddHttpContextAccessor();
services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
services.AddAutoMapper(o => o.AddProfile<CustomDtoMapper>());
services.Configure<VirtualDirectory>(x => {
    x.Upload = upload;
    x.UploadRoots = new() { ["test"] = Path.GetDirectoryName(upload)! };
    x.FileAllow = new() { MaxSize = 10485760, Ext = ["application/pdf","image/png","image/jpeg"] };
});
services.Configure<SiteCrawlOptions>(x => { x.MaxPages = 30; x.MaxSeconds = 120; x.MaxQueryVariantsPerPath = 10; });
foreach (var t in typeof(LoginUserData).Assembly.GetExportedTypes().Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters))
{
    services.AddScoped(t);
    foreach (var contract in t.GetInterfaces().Where(i => i.Name == "I" + t.Name))
        services.AddScoped(contract, sp => sp.GetRequiredService(t));
}
services.AddScoped<IFileReferenceWriter>(sp => sp.GetRequiredService<FileReferenceIndexingService>());
services.AddScoped<IUploadPathResolver, UploadPathResolver>();
services.AddSingleton<IHttpClientFactory, Legacy>();
services.AddSingleton<ISiteCrawlBrowserFactory, Legacy>();
services.AddSingleton<IWebsiteAiService, Legacy>();
services.AddDbContext<CokerDbContext>((sp, options) => options.UseSqlServer(connection)
    .AddInterceptors(sp.GetRequiredService<SiteImportRecorder>()));
await using var app = builder.Build();
long site, user, otherSite;
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CokerDbContext>();
    _ = scope.ServiceProvider.GetRequiredService<SiteCrawlBackgroundJob>();
    _ = scope.ServiceProvider.GetRequiredService<SiteImportRestoreService>();
    _ = scope.ServiceProvider.GetRequiredService<SiteFullClearService>();
    if (!await db.Database.EnsureCreatedAsync()) throw new Exception("Expected an empty database.");
    var website = new Website { OrgName="lab",Title="測試站",Type="web",Locale="zh-tw",ContactMail="test@example.invalid",DefaultUrl="https://legacy.invalid",Level=WebsiteLevelEnum.購物 };
    var account = new EtheriT.Coker.Web.Core.Models.User { Name="測試",Account="test",Password="unused",Email="test@example.invalid" };
    db.Add(website); db.Add(account);
    await db.SaveChangesAsync();
    site = website.Id; user = account.Id;
    var other = new Website { OrgName="second",Title="隔離站",Type="web",Locale="zh-tw",ContactMail="second@example.invalid",DefaultUrl="https://second.invalid",Level=WebsiteLevelEnum.購物 };
    db.Add(other);
    await db.SaveChangesAsync();
    otherSite = other.Id;
    db.Add(new WebMenu { FK_WebsiteId=otherSite, Title="隔離站首頁", RouterName="Home", Html="<p>Other site</p>", Visible=true,
        PageType=EtheriT.Coker.Application.Shared.Dto.enumType.WebMenu.PageTypeEnum.首頁 });
    var role = new Role { FK_WebsiteId=site,Name="測試",Type=RoleTypeEnum.後台,IsSuperUser=true };
    db.Add(role);
    await db.SaveChangesAsync();
    // 系統維護的列舉值為 0，新增時會被 SQL 預設值取代。
    await db.Roles.Where(x => x.Id == role.Id && x.FK_WebsiteId == site)
        .ExecuteUpdateAsync(set => set.SetProperty(x => x.Type,RoleTypeEnum.系統維護));
    db.Add(new MappingUserAndRole { RoleId=role.Id,UserId=user });
    await db.SaveChangesAsync();
    config["WebConfig:SiteId"] = "0";
    Console.WriteLine("SQL ready");
}
JobStorage.Current = new SqlServerStorage(connection);
async Task Run(Func<IServiceProvider,CokerDbContext,Task> action)
{
    await using var scope = app.Services.CreateAsyncScope();
    var sp = scope.ServiceProvider;
    sp.GetRequiredService<BackgroundOperationContext>().Set(site,user);
    var accessor = sp.GetRequiredService<IHttpContextAccessor>();
    accessor.HttpContext = new DefaultHttpContext { RequestServices = sp };
    try { await action(sp,sp.GetRequiredService<CokerDbContext>()); }
    finally { accessor.HttpContext = null; }
}
long lastTask=0;
async Task Crawl()
{
    await Run(async (sp,db) => {
        var job = sp.GetRequiredService<SiteCrawlBackgroundJob>();
        var login = sp.GetRequiredService<LoginUserData>();
        Console.WriteLine($"site={site} user={user} current={await login.GetUserId()} system={await login.isSystemUser()} allowed={await login.CheckedWebSiteId(user,site)} web={await db.Websites.CountAsync(x=>x.Id==site)} roles={await db.Roles.CountAsync(x=>x.FK_WebsiteId==site)} mapped={await db.MappingUserAndRoles.CountAsync(x=>x.UserId==user)}");
        var task = await sp.GetRequiredService<BackgroundTaskService>().CreateSiteCrawlTaskAsync(site,user);
        lastTask=task.Id;
        await job.Run(task.Id,"https://legacy.invalid/",["legacy.invalid/products.php"],CancellationToken.None);
        var saved = await db.BackgroundTasks.AsNoTracking().SingleAsync(x => x.Id == task.Id);
        Console.WriteLine(saved.Status+" "+saved.Message+" "+saved.Error);
        using var json = JsonDocument.Parse(saved.ResultJson!);
        foreach (var warning in json.RootElement.GetProperty("errors").EnumerateArray()) Console.WriteLine("IMPORT " + warning);
        foreach(var row in await db.SiteOldUrls.AsNoTracking().Where(x => x.FK_WebsiteId == site && !x.IsDeleted).ToListAsync())
            Console.WriteLine($"{row.Kind} {row.OriginalUrl} {row.TargetId}");
        if (saved.Status != BackgroundTaskStatusEnum.Succeeded) throw new Exception("Import failed");
    });
}
await Crawl();

var publicDir = Path.Combine(root,"public");
System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context,id) => {
    string file = Path.Combine(publicDir,id.Name+".dll");
    return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
};
var frontend = Assembly.LoadFrom(Path.Combine(publicDir,"EtheriT.Coker.Web.Public.dll"));
async Task Front(Func<HttpClient,IConfiguration,Task> test)
{
    using var key = RSA.Create(2048);
    var csr = new CertificateRequest("CN=legacy.invalid",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
    using var cert = csr.CreateSelfSigned(DateTimeOffset.Now.AddMinutes(-1), DateTimeOffset.Now.AddHours(1));
    var certPath = Path.Combine(root,"loopback.pfx");
    var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    await File.WriteAllBytesAsync(certPath,cert.Export(X509ContentType.Pfx,password));
    var capture = new Capture();
    using var subscription = System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(capture);
    string[] args = [
        "--applicationName=EtheriT.Coker.Web.Public", "--environment=Integration",
        "--contentRoot="+root, "--urls=https://127.0.0.1:0",
        "--Kestrel:Certificates:Default:Path="+certPath, "--Kestrel:Certificates:Default:Password="+password,
        "--ConnectionStrings:Default="+connection, "--WebConfig:SiteId="+site,
        "--VirtualDirectory:Upload="+upload, "--JwtSettings:SignKey="+Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)),
        "--Logging:LogLevel:Default=Error", "--Diagnostics:RuntimeMetrics:Enabled=false"
    ];
    var running = Task.Run(() => frontend.EntryPoint!.Invoke(null,[args]));
    try
    {
        var ready = capture.Ready.Task;
        if (await Task.WhenAny(ready,running).WaitAsync(TimeSpan.FromSeconds(45)) == running) {
            await running;
            throw new Exception("Front host exited before listening");
        }
        var host = await ready;
        var addresses = host.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!;
        var uri = new Uri(addresses.Addresses.Single());
        if(uri.Host!="127.0.0.1") throw new Exception("Unexpected listener");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseProxy=false, UseCookies=false,
            ServerCertificateCustomValidationCallback=(_,peer,_,_)=>cert.Equals(peer) }) {
            BaseAddress=uri, Timeout=TimeSpan.FromSeconds(45)
        };
        http.DefaultRequestHeaders.Host="legacy.invalid";
        await test(http,host.Services.GetRequiredService<IConfiguration>());
    }
    finally
    {
        capture.Lifetime?.StopApplication();
        await running.WaitAsync(TimeSpan.FromSeconds(20));
        capture.Subscription?.Dispose();
    }
}
var passed = 0;
var failed = 0;
void Check(bool ok,string label)
{
    if(ok) passed++; else failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {label}");
}
async Task Phase(string label, Func<Task> action)
{
    try { await action(); }
    catch(Exception e) { Check(false,$"{label} {e.GetBaseException().Message}"); Console.Error.WriteLine(e); }
}
async Task<Dictionary<string,SiteOldUrl>> Rows()
{
    Dictionary<string,SiteOldUrl> rows = new();
    await Run(async (_,db) => {
        var data = await db.SiteOldUrls.AsNoTracking().Where(x=>x.FK_WebsiteId==site && !x.IsDeleted).ToListAsync();
        rows = data.ToDictionary(x=>new Uri(x.OriginalUrl).PathAndQuery);
    });
    return rows;
}
var first = await Rows();
Check(first.Count==12 && first.Values.All(x=>x.CreatorUserId==user && x.Hash.Length==64) &&
    first.Values.Select(x=>x.Kind).Distinct().Count()==4,"12 audited mappings, four target kinds");
var token = CancellationToken.None;
await Phase("repeat", async () => {
    await Crawl();
    var next = await Rows();
    Check(first.Count==next.Count && first.All(pair=>next.TryGetValue(pair.Key,out var r) &&
        r.Id==pair.Value.Id && r.TargetId==pair.Value.TargetId),"same import keeps row and target IDs");
});
await Phase("manual old URLs survive reimport", async () => {
    const string story = "/story.asp?id=15";
    var article = first[story];
    await Run(async (sp,db) => {
        var editor = ActivatorUtilities.CreateInstance<OldUrlEditor>(sp);
        var listed = await editor.ListAsync(site,OldUrlKind.Article,article.TargetId,token);
        Check(listed?.Any(x=>x.Id==article.Id.ToString() && x.NewUrl!=null)==true,"editor lists imported mapping");
        Check((await editor.SaveAsync(site,OldUrlKind.Article,article.TargetId,"/hand.asp?id=1",null,token)).Error==null &&
            (await editor.SaveAsync(site,OldUrlKind.Article,article.TargetId,"/about.asp?id=3",null,token)).Error!=null &&
            (await editor.DeleteAsync(site,OldUrlKind.Article,article.TargetId,article.Id,token)).Error==null,"manual add, conflict and delete");
    });
    await Crawl();
    var rows = await Rows();
    Check(rows.Count==first.Count && rows.ContainsKey("/hand.asp?id=1") && !rows.ContainsKey(story),"reimport keeps manual changes");
    // 還原成匯入後的狀態，後面的案例以 first 為準。
    await Run(async (_,db) => {
        await db.SiteOldUrls.Where(x=>x.FK_WebsiteId==site && x.OriginalUrl.EndsWith("/hand.asp?id=1")).ExecuteDeleteAsync();
        await db.SiteOldUrls.IgnoreQueryFilters().Where(x=>x.Id==article.Id).ExecuteUpdateAsync(x=>x.SetProperty(r=>r.IsDeleted,false).SetProperty(r=>r.IsManual,false));
    });
});
const string asp = "/about.asp?id=3";
var menuId = first[asp].TargetId;
async Task EditMenu(Action<WebMenu> edit)
{
    await Run(async (_,db) => {
        var menu=await db.WebMenus.IgnoreQueryFilters().SingleAsync(x=>x.FK_WebsiteId==site && x.Id==menuId);
        edit(menu);
        await db.SaveChangesAsync();
    });
}
await Phase("conflict", async () => {
    await EditMenu(x=>x.Html=x.SaveHtml="<p>MANUAL</p>");
    Legacy.Changed=true;
    await Crawl();
    await Run(async (sp,db) => {
        var conflicts = sp.GetRequiredService<SiteCrawlConflictService>();
        var pending=await conflicts.ListAsync(lastTask,token);
        var kept=pending.Count>0 && (await conflicts.ApplyAsync(lastTask,new HashSet<string>(),token)).Any(x=>x.Status=="kept");
        var menu=await db.WebMenus.SingleAsync(x=>x.FK_WebsiteId==site && x.Id==menuId);
        Check(kept && menu.Html?.Contains("MANUAL") == true && (await Rows())[asp].TargetId==menuId,"conflict keeps manual content and mapping");
    });
});
await Front(async (http,settings) => {
    async Task Expect(string path,int status,string? location=null,string method="GET",string? label=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),path);
        using var response=await http.SendAsync(request);
        var actual=response.Headers.Location?.OriginalString;
        var cached=status==301 && response.Headers.CacheControl?.NoCache!=true;
        Check((int)response.StatusCode==status && actual==location && !cached,
            $"{label} {method} {path}: {(int)response.StatusCode} {actual} expected {status} {location}{(cached ? " missing no-cache" : "")}");
    }
    var destinations=new Dictionary<string,string>();
    await Run(async (_,db) => {
        foreach(var (src,row) in first)
        {
            var dest=await OldUrlRedirect.DestinationAsync(db,site,row,token);
            if(dest!=null) destinations[src]=dest;
        }
        Check(destinations.Count==first.Count,"all destinations resolve from SQL");
        Check(await OldUrlRedirect.FindAsync(db,otherSite,new Uri("https://legacy.invalid"+asp),token)==null &&
              await OldUrlRedirect.FindAsync(db,site,new Uri("https://en.legacy.invalid"+asp),token)==null,"website and language isolation");
    });
    var about=destinations[asp];
    await Expect("/",200);
    await Expect("/?utm_source=new",200);
    await Expect("/?page=about",301,destinations["/?page=about"]);
    await Expect("/?page=contact",404);
    await Expect("/not-here.aspx",404);
    await Expect("/about.php?id=3",404,label:"php blocked");
    await Expect("/news.php?page=2",404,label:"php blocked");
    await Expect("/list.asp?page=2",301,destinations["/list.asp"]);
    await Expect("/list.asp?page=about",404);
    await Expect(asp,301,about);
    await Expect(about,200);
    settings["WebConfig:SiteId"]=otherSite.ToString();
    await Expect("/",200,label:"other website home");
    await Expect("/?page=about",404,label:"other website");
    settings["WebConfig:SiteId"]=site.ToString();
    await Expect("/ABOUT.ASP?utm_source=X&ID=3&gclid=Y",301,about+"?utm_source=X&gclid=Y");
    http.DefaultRequestHeaders.Host="www.legacy.invalid";
    await Expect(asp,301,about,"HEAD");
    http.DefaultRequestHeaders.Host="legacy.invalid";
    foreach(var preview in new[]{"lab.coker.ezsale.tw","lab.develop.coker.ezsale.tw"})
    {
        http.DefaultRequestHeaders.Host=preview;
        foreach(var (src,target) in destinations.Where(x=>!x.Key.Contains(".php") && x.Key!="/"))
            await Expect(src,301,target,label:preview);
        await Expect("/",200,label:preview);
        await Expect("/about.asp?id=5",404,label:preview);
        await Expect(about,200,label:preview);
    }
    foreach(var unrelated in new[]{"en.legacy.invalid","coker.ezsale.tw.invalid","labcoker.ezsale.tw"})
    {
        http.DefaultRequestHeaders.Host=unrelated;
        await Expect(asp,404,label:unrelated);
    }
    http.DefaultRequestHeaders.Host="legacy.invalid";
    await Expect("/default.aspx?page=about",301,destinations["/?page=about"]);
    foreach(var (src,row) in first.Where(x=>x.Value.Kind!=OldUrlKind.Menu))
    {
        if(!destinations.TryGetValue(src,out var target)) { Check(false,"unavailable "+src); continue; }
        await Expect(src,301,target);
        if(row.Kind==OldUrlKind.File)
        {
            using var result=await http.GetAsync(target);
            var bytes=await result.Content.ReadAsByteArrayAsync();
            Check((int)result.StatusCode==200 && target.StartsWith("/upload/") && !target.StartsWith("/upload/lab/")
                && (src.EndsWith(".png") ? bytes.AsSpan().StartsWith(new byte[]{137,80,78,71}) : bytes.AsSpan().StartsWith("%PDF"u8)),
                "read destination "+src);
        }
        else
        {
            await Expect(src+"&au_id=999",301,target);
            await Expect(target,200);
        }
    }
    Directory.CreateDirectory(Path.Combine(upload,"_private"));
    await File.WriteAllTextAsync(Path.Combine(upload,"_private","blocked.pdf"),"hidden");
    await Expect("/upload/_private/blocked.pdf",404);
    await File.WriteAllTextAsync(Path.Combine(upload,"catalog.pdf"),"EXISTING");
    Check(await http.GetStringAsync("/upload/catalog.pdf")=="EXISTING","real file wins over mapping");
    foreach(var (method,path) in new[]{("POST",asp),("GET","/api/test"),("GET","/embed/test"),("GET","/robots.txt"),("GET","/sitemap.xml")})
    {
        using var req=new HttpRequestMessage(new HttpMethod(method),path);
        using var res=await http.SendAsync(req);
        Check(res.Headers.Location==null && (int)res.StatusCode<500,$"{method} {path} not redirected ({(int)res.StatusCode})");
    }
    await EditMenu(x=>x.RouterName="renamed");
    await Expect(asp,301,"/lab/renamed",label:"renamed");
    await EditMenu(x=>x.RemovedFromShelves=true);
    await Expect(asp,404,label:"unpublished");
    await EditMenu(x=>{x.RemovedFromShelves=false;x.IsDeleted=true;});
    await Expect(asp,404,label:"deleted");
    await EditMenu(x=>{x.IsDeleted=false;x.RouterName=about.Split('/').Last();});
    await Expect(asp,301,about,label:"recovered");
    await Phase("self redirect guard",async () => {
        await Run(async (sp,db)=>{
            var row=await db.SiteOldUrls.SingleAsync(x=>x.FK_WebsiteId==site && x.Id==first[asp].Id);
            var original=row.OriginalUrl;
            var key=row.MatchKey;
            var hash=row.Hash;
            row.OriginalUrl="https://legacy.invalid"+about;
            row.MatchKey="legacy.invalid"+about.ToLowerInvariant()+"?";
            row.Hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(row.MatchKey)));
            await db.SaveChangesAsync();
            try { await Expect(about,200,label:"self redirect"); }
            finally { row.OriginalUrl=original; row.MatchKey=key; row.Hash=hash; await db.SaveChangesAsync(); }
        });
    });
    await Phase("import clear/restore",async () => {
        long version=0;
        await Run(async (sp,db)=>{
            var service=sp.GetRequiredService<SiteImportRestoreService>();
            var preview=await service.PreviewAsync(site,null,token);
            await service.ApplyAsync(site,null,new HashSet<string>(),token);
            version=await db.SiteImportVersions.Where(x=>x.FK_WebsiteId==site && x.Kind==SiteImportVersionKind.Clear).MaxAsync(x=>x.Id);
            Console.WriteLine($"Clear choices: {preview.Ask.Count}");
        });
        var remaining=await Rows();
        Check(remaining.ContainsKey(asp) && !remaining.ContainsKey("/?page=about"),"clear keeps edited page only where selected");
        await Expect(asp,301,about,label:"kept after clear");
        await Expect("/?page=about",404,label:"clear");
        await Run(async (sp,_)=>{
            var service=sp.GetRequiredService<SiteImportRestoreService>();
            var preview=await service.PreviewAsync(site,version,token);
            await service.ApplyAsync(site,version,preview.Ask.Select(x=>x.Id).ToHashSet(),token);
        });
        Check((await Rows()).Count==first.Count,"import restore row count");
        await Expect("/?page=about",301,destinations["/?page=about"],label:"import restored");
    });
    await Phase("full clear/restore",async () => {
        long version=0;
        Task Progress(int percent,string info)=>Task.CompletedTask;
        await Run(async (sp,db)=>{
            var service=sp.GetRequiredService<SiteFullClearService>();
            var tasks=sp.GetRequiredService<BackgroundTaskService>();
            var task=await tasks.CreateSiteDataClearTaskAsync(site,user,"{}");
            var clear=await service.ClearAsync(site,task.Id,Progress,token);
            await tasks.FinishSiteDataClearAsync(task.Id,true,"done","{}",null);
            version=await db.SiteImportVersions.Where(x=>x.FK_WebsiteId==site && x.Kind==SiteImportVersionKind.FullClear).MaxAsync(x=>x.Id);
            Check(!clear.FilesFailed && (await Rows()).Count==0,"full clear");
        });
        await Expect(asp,404,label:"full clear");
        await Run(async (sp,db)=>{
            var service=sp.GetRequiredService<SiteFullClearService>();
            var tasks=sp.GetRequiredService<BackgroundTaskService>();
            var task=await tasks.CreateSiteDataClearTaskAsync(site,user,"{}");
            var preview=await service.PreviewRestoreAsync(site,version,token);
            var restore=await service.RestoreAsync(site,version,preview.Conflicts.Select(x=>x.Id).ToHashSet(),task.Id,Progress,token);
            await tasks.FinishSiteDataClearAsync(task.Id,true,"done","{}",null);
            Check(restore.FilesMissing==0 && (await Rows()).Count==first.Count,"full restore");
        });
        await Expect(asp,301,about,label:"full restore");
        await Expect("/manual.pdf",301,destinations["/manual.pdf"],label:"file restored");
        await Expect(destinations["/manual.pdf"],200,label:"physical file restored");
    });
    await Phase("cancel, reimport and restore with duplicate URLs",async () => {
        long version=0;
        Task Progress(int percent,string info)=>Task.CompletedTask;
        await Run(async (sp,db)=>{
            var tasks=sp.GetRequiredService<BackgroundTaskService>();
            var task=await tasks.CreateSiteDataClearTaskAsync(site,user,"{}");
            await sp.GetRequiredService<SiteFullClearService>().ClearAsync(site,task.Id,Progress,token);
            await tasks.FinishSiteDataClearAsync(task.Id,true,"done","{}",null);
            version=await db.SiteImportVersions.Where(x=>x.FK_WebsiteId==site && x.Kind==SiteImportVersionKind.FullClear).MaxAsync(x=>x.Id);
        });
        await Run(async (sp,db)=>{
            var tasks=sp.GetRequiredService<BackgroundTaskService>();
            var task=await tasks.CreateSiteCrawlTaskAsync(site,user);
            Legacy.Interrupt=()=>tasks.RequestSiteCrawlCancellationAsync(task);
            try { await sp.GetRequiredService<SiteCrawlBackgroundJob>().Run(task.Id,"https://legacy.invalid/",["legacy.invalid/products.php"],token); }
            finally { Legacy.Interrupt=null; }
            var status=await db.BackgroundTasks.Where(x=>x.Id==task.Id).Select(x=>x.Status).SingleAsync();
            var partial=await Rows();
            var valid=partial.Count>0;
            foreach(var row in partial.Values)
                valid &= await OldUrlRedirect.DestinationAsync(db,site,row,token)!=null;
            Check(status==BackgroundTaskStatusEnum.Canceled && valid,"cancellation keeps valid committed mappings");
        });
        await Crawl();
        var prior=await Rows();
        await Run(async (sp,db)=>{
            var tasks=sp.GetRequiredService<BackgroundTaskService>();
            var task=await tasks.CreateSiteDataClearTaskAsync(site,user,"{}");
            await sp.GetRequiredService<SiteFullClearService>().RestoreAsync(site,version,new HashSet<string>(),task.Id,Progress,token);
            await tasks.FinishSiteDataClearAsync(task.Id,true,"done","{}",null);
        });
        var final=await Rows();
        Check(final.Count==first.Count && prior.Count==first.Count && prior.All(pair=>final[pair.Key].Id==pair.Value.Id),
            "restore keeps newer mappings without duplicate keys");
    });
});
Console.WriteLine($"RESULT {passed} passed, {failed} failed");
Environment.ExitCode = failed==0 ? 0 : 1;

sealed class Capture : IObserver<System.Diagnostics.DiagnosticListener>, IObserver<KeyValuePair<string,object?>>
{
    public TaskCompletionSource<Microsoft.Extensions.Hosting.IHost> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Microsoft.Extensions.Hosting.IHostApplicationLifetime? Lifetime;
    public IDisposable? Subscription;
    public void OnNext(System.Diagnostics.DiagnosticListener listener)
    {
        if (listener.Name == "Microsoft.Extensions.Hosting") Subscription = listener.Subscribe(this);
    }
    public void OnNext(KeyValuePair<string,object?> evt)
    {
        if (evt.Key == "HostBuilding" && evt.Value is Microsoft.Extensions.Hosting.IHostBuilder hb)
            hb.ConfigureServices((_,services) => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
        if(evt.Key != "HostBuilt" || evt.Value is not Microsoft.Extensions.Hosting.IHost host) return;
        Lifetime = host.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>();
        Lifetime.ApplicationStarted.Register(() => Ready.TrySetResult(host));
    }
    public void OnError(Exception error) => Ready.TrySetException(error);
    public void OnCompleted() {}
}


sealed class Legacy : HttpMessageHandler, IHttpClientFactory, ISiteCrawlBrowserFactory, ISiteCrawlBrowser, IWebsiteAiService
{
    public static bool Changed;
    public static Func<Task>? Interrupt;
    public HttpClient CreateClient(string name) => name == SiteCrawlHttp.ClientName ? new(this,false) : throw new Exception("No outbound HTTP");
    public Task<AiChatResult> ChatAsync(AiChatInput input,CancellationToken token) => Task.FromResult(new AiChatResult(503,null,"Offline"));
    public Task<ISiteCrawlBrowser> OpenAsync(string host,CancellationToken token) => Task.FromResult<ISiteCrawlBrowser>(this);
    public ValueTask DisposeAsync() => default;
    public Task<string> RenderAsync(Uri uri,bool scrollToEnd,CancellationToken token) => Task.FromResult(Page(uri));
    static string Page(Uri uri)
    {
        if (uri.Host != "legacy.invalid") throw new Exception("Unexpected host");
        const string nav = "<nav><ul><li><a href='/index.asp'>首頁</a></li><li><a href='/about.php?id=3'>公司簡介</a></li><li><a href='/?page=about'>關於我們</a></li><li><a href='/about.asp?id=3'>測試簡介</a></li><li><a href='/news.php'>最新消息</a></li><li><a href='/list.asp'>活動列表</a></li><li><a href='/products.php'>產品</a></li></ul></nav>";
        var body = uri.PathAndQuery switch {
            "/" or "/index.asp" => "<p>Welcome</p>",
            "/about.php?id=3" => "<p>介紹內容</p><img src='/images/logo.png'><a href='/upload/catalog.pdf'>下載</a><a href='/manual.pdf'>說明</a>",
            "/about.asp?id=3" => Legacy.Changed ? "<p>舊站已修改</p>" : "<p>ASP 控制組</p>",
            "/?page=about" => "<p>About us</p>",
            "/list.asp" => "<p>活動清單</p>",
            "/news.php" => "<a class='newsItem' href='/story.asp?id=15'><span class='menu_title'>活動新聞</span></a>",
            "/products.php" => "<a class='prod_link' href='/product.asp?prod_id=20'><span class='menu_title'>測試產品</span></a>",
            "/story.asp?id=15" => "<div id='list_ctrl'></div><h1 class='menu_title'>活動新聞</h1><p>新聞內容</p>",
            "/product.asp?prod_id=20" => "<div id='list_ctrl'></div><h1 class='menu_title'>測試產品</h1><p>產品內容</p>",
            _ => ""
        };
        var attr = uri.AbsolutePath switch { "/story.asp" => "menu_id='15'", "/product.asp" => "prod_id='20'", _ => "" };
        return body == "" ? "" : $"<html><head><title>Lab</title></head><body>{nav}<main id='center'><div id='cont' {attr}>{body}</div></main></body></html>";
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        var uri = request.RequestUri!;
        if (uri.AbsolutePath=="/images/logo.png" && Interrupt is { } interrupt)
        {
            Interrupt=null;
            await interrupt();
        }
        var html = Page(uri);
        var response = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage=request };
        if (uri.AbsolutePath is "/images/logo.png" or "/upload/catalog.pdf" or "/manual.pdf")
        {
            bool image = uri.AbsolutePath.EndsWith(".png");
            response.Content = new ByteArrayContent(image ? Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAIAAAD8GO2jAAAAK0lEQVR4nGNQCO2gKWIYtWDUglELRi0YtWDUglELRi0YtWDUglELQoeIBQATmfQuHvvCiAAAAABJRU5ErkJggg==") : "%PDF-1.4\n%%EOF"u8.ToArray());
            response.Content.Headers.ContentType = new(image ? "image/png" : "application/pdf");
        }
        else if (html == "") response.StatusCode = HttpStatusCode.NotFound;
        else response.Content = new StringContent(html,Encoding.UTF8,"text/html");
        return response;
    }
}
