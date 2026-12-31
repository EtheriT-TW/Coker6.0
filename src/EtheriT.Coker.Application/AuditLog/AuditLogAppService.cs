using AutoMapper;
using DevExpress.ClipboardSource.SpreadsheetML;
using DevExtreme.AspNet.Data;
using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Configuration;
using EtheriT.Coker.Application.Dto.AuditLog;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.AuditLog
{
	public class AuditLogAppService: IAuditLogAppService
	{
		private const int DefaultHistoryDays = 30;
		private const int MaxHistoryDays = 90;
		private const int TodayHistoryLimit = 20;
		private const int PreviousHistoryLimit = 10;
		private const int TotalHistoryLimit = 30;
		private const int HistoryCommandTimeoutSeconds = 120;
		private const int KeepOriginalTimeoutSeconds = 15;
		// AuditLogs.CustomData：儲存前自動留下的原始內容，不是使用者的操作。
		private const string OriginalMark = "CanvasOriginal";

		private readonly CokerDbContext db;
		private readonly LoginUserData loginUserData;
		private readonly IMapper mapper;
		private readonly DatabaseRetentionOptions retention;
		private readonly ILogger<AuditLogAppService> logger;
		public AuditLogAppService(CokerDbContext db, LoginUserData loginUserData, IMapper mapper,
			IOptions<DatabaseRetentionOptions> retention, ILogger<AuditLogAppService> logger) { 
			this.retention = retention.Value;
			this.logger = logger;
			this.db = db;
			this.loginUserData = loginUserData;
			this.mapper = mapper;
		}

		public async Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions)
		{
			long siteId = await loginUserData.GetWebsiteId();
			var baseQuery = db.AuditLogs.AsNoTracking().Where(e => e.FK_WebsiteId == siteId);

            IQueryable<AuditLogListDto> dtoQuery = mapper.ProjectTo<AuditLogListDto>(baseQuery);
            loadOptions.PrimaryKey = new[] { "Id" };
            loadOptions.PaginateViaPrimaryKey = true;

            var output = await DataSourceLoader.LoadAsync(dtoQuery, loadOptions);
            return new JsonResult(output, new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() });
		}

		public async Task<CanvasAuditLogOutputDto> GetCanvasHistory(CanvasAuditLogInputDto input)
		{
			var output = new CanvasAuditLogOutputDto();

			try
			{
				if (input.Id <= 0)
				{
					throw new ArgumentException("畫布資料 Id 不正確");
				}

				var source = GetCanvasAuditLogSource(input.Source);
				var today = DateTime.Today;
				var isInitialLoad = !input.StartDate.HasValue && !input.EndDate.HasValue;
				var endDate = (input.EndDate ?? today).Date;
				var startDate = (input.StartDate ?? endDate.AddDays(-(DefaultHistoryDays - 1))).Date;

				if (endDate > today)
				{
					endDate = today;
				}

				if (startDate > endDate)
				{
					throw new ArgumentException("開始日期不可晚於結束日期");
				}

				if ((endDate - startDate).TotalDays > MaxHistoryDays)
				{
					throw new ArgumentException($"開始與結束日期最多相差 {MaxHistoryDays} 天");
				}

				var siteId = await loginUserData.GetWebsiteId();
				var endExclusive = endDate.AddDays(1);
				var previousHistoryLimit = isInitialLoad ? PreviousHistoryLimit : TotalHistoryLimit;
				var firstMethod = source.SaveMethod ?? source.PublishMethod;
				var secondMethod = source.PublishMethod ?? source.SaveMethod;
				var publishMethod = source.PublishMethod ?? string.Empty;
				var parameterPrefix = $"{{\"Id\":{input.Id},";
				var originalCommandTimeout = db.Database.GetCommandTimeout();

				output.StartDate = startDate;
				output.EndDate = endDate;
				output.RetentionDays = Math.Max(1, retention.AuditLogRetentionDays);
				output.KeepPerPage = Math.Max(0, retention.CanvasHistoryKeepPerPage);
				output.HasPublished = source.HasDraft
					&& await (await CanvasContents(input.Source, input.Id)).AnyAsync(x => x.Html != null && x.Html != "");

				try
				{
					db.Database.SetCommandTimeout(HistoryCommandTimeoutSeconds);
					var rows = await db.Database
						.SqlQuery<CanvasAuditLogRow>(
						$"""
						WITH [Filtered] AS
						(
						    SELECT
						        [log].[Id],
						        [log].[ExecutionTime],
						        COALESCE([user].[Account], [log].[ClientName], N'') AS [ClientName],
						        COALESCE([actorRole].[RoleName], N'未設定角色') AS [RoleName],
						        COALESCE([log].[MethodName], N'') AS [MethodName],
						        CASE
						            WHEN [log].[CustomData] = {OriginalMark} THEN N'original'
						            WHEN [log].[MethodName] = {publishMethod} THEN N'publish'
						            ELSE N'save'
						        END AS [Operation],
						        ROW_NUMBER() OVER
						        (
						            PARTITION BY CONVERT(date, [log].[ExecutionTime]),
						                CASE WHEN [log].[CustomData] = {OriginalMark} THEN 1 ELSE 0 END
						            ORDER BY [log].[ExecutionTime] DESC, [log].[Id] DESC
						        ) AS [DailyRowNumber],
						        MIN([log].[ExecutionTime]) OVER () AS [EarliestTime]
						    FROM [dbo].[AuditLogs] AS [log] WITH (READPAST)
						    LEFT JOIN [dbo].[Users] AS [user] ON [user].[Id] = [log].[UserId]
						    OUTER APPLY
						    (
						        SELECT TOP (1) [role].[Name] AS [RoleName]
						        FROM [dbo].[MappingUserAndRoles] AS [mapping]
						        INNER JOIN [dbo].[Roles] AS [role] ON [role].[Id] = [mapping].[RoleId]
						        WHERE [mapping].[UserId] = [log].[UserId]
						          AND [mapping].[IsDeleted] = CAST(0 AS bit)
						          AND [role].[IsDeleted] = CAST(0 AS bit)
						          AND ([role].[Type] = 0 OR [role].[FK_WebsiteId] = {siteId})
						        ORDER BY
						            CASE
						                WHEN [role].[Type] = 0 THEN 0
						                WHEN [role].[IsSuperUser] = CAST(1 AS bit) THEN 1
						                ELSE 2
						            END,
						            [role].[Ser_No],
						            [role].[Id]
						    ) AS [actorRole]
						    WHERE [log].[FK_WebsiteId] = {siteId}
						      AND [log].[ServiceName] = {source.ServiceName}
						      AND [log].[MethodName] IN ({firstMethod}, {secondMethod})
						      AND ({isInitialLoad} = CAST(1 AS bit) OR [log].[ExecutionTime] >= {startDate})
						      AND [log].[ExecutionTime] < {endExclusive}
						      AND LEFT([log].[Parameters], LEN({parameterPrefix})) = {parameterPrefix}
						      AND TRY_CONVERT
						          (
						              bigint,
						              JSON_VALUE
						              (
						                  CASE WHEN ISJSON([log].[Parameters]) = 1 THEN [log].[Parameters] END,
						                  '$.Id'
						              )
						          ) = {input.Id}
						      AND JSON_VALUE
						          (
						              CASE WHEN ISJSON([log].[ReturnValue]) = 1 THEN [log].[ReturnValue] END,
						              '$.Success'
						          ) = N'true'
						),
						[TodayRows] AS
						(
						    SELECT TOP ({TodayHistoryLimit})
						        [Id], [ExecutionTime], [ClientName], [RoleName], [MethodName], [Operation], [EarliestTime]
						    FROM [Filtered]
						    WHERE [ExecutionTime] >= {today}
						      AND [ExecutionTime] < {today.AddDays(1)}
						      AND [Operation] <> N'original'
						    ORDER BY [ExecutionTime] DESC, [Id] DESC
						),
						[PreviousDailyRows] AS
						(
						    SELECT TOP ({previousHistoryLimit})
						        [Id], [ExecutionTime], [ClientName], [RoleName], [MethodName], [Operation], [EarliestTime]
						    FROM [Filtered]
						    WHERE [ExecutionTime] < {today}
						      AND [DailyRowNumber] = 1
						      AND [Operation] <> N'original'
						    ORDER BY [ExecutionTime] DESC, [Id] DESC
						),
						[OriginalRows] AS
						(
						    SELECT TOP (1)
						        [Id], [ExecutionTime], [ClientName], [RoleName], [MethodName], [Operation], [EarliestTime]
						    FROM [Filtered]
						    WHERE [Operation] = N'original'
						    ORDER BY [ExecutionTime] DESC, [Id] DESC
						),
						[Combined] AS
						(
						    SELECT * FROM [TodayRows]
						    UNION ALL
						    SELECT * FROM [PreviousDailyRows]
						    UNION ALL
						    SELECT * FROM [OriginalRows]
						)
						SELECT TOP ({TotalHistoryLimit + 1})
						    [Id], [ExecutionTime], [ClientName], [RoleName], [MethodName], [Operation], [EarliestTime],
						    CAST(0 AS bit) AS [IsCurrent]
						FROM [Combined]
						ORDER BY [ExecutionTime] DESC, [Id] DESC
						""")
						.ToListAsync();
					output.Items = rows.ToList<CanvasAuditLogItemDto>();
					if (isInitialLoad) output.EarliestTime = rows.FirstOrDefault()?.EarliestTime;
				}
				finally
				{
					db.Database.SetCommandTimeout(originalCommandTimeout);
				}

				if (endDate == today && output.Items.Count > 0)
				{
					output.Items[0].IsCurrent = true;
				}

				output.Success = true;
			}
			catch (Exception ex)
			{
				output.Error = ex.Message;
			}

			return output;
		}

		public async Task<CanvasAuditLogDetailOutputDto> GetCanvasHistoryDetail(CanvasAuditLogDetailInputDto input)
		{
			var output = new CanvasAuditLogDetailOutputDto();

			try
			{
				if ((input.AuditLogId <= 0 && !input.Published) || input.Id <= 0)
				{
					throw new ArgumentException("畫布歷程資料不正確");
				}

				var source = GetCanvasAuditLogSource(input.Source);
				if (input.Published)
				{
					var content = source.HasDraft
						? await (await CanvasContents(input.Source, input.Id)).FirstOrDefaultAsync()
						: null;
					if (string.IsNullOrWhiteSpace(content?.Html))
					{
						throw new InvalidOperationException("這一頁還沒有發布過的內容");
					}

					output.Html = content.Html;
					output.Css = content.Css ?? string.Empty;
					output.Operation = "published";
					output.Success = true;
					return output;
				}
				var siteId = await loginUserData.GetWebsiteId();
				var allowedMethods = new[] { source.SaveMethod, source.PublishMethod }
					.Where(x => !string.IsNullOrWhiteSpace(x))
					.Distinct()
					.ToList();

				var auditLog = await db.AuditLogs
					.AsNoTracking()
					.Where(x => x.Id == input.AuditLogId)
					.Where(x => x.FK_WebsiteId == siteId)
					.Where(x => x.ServiceName == source.ServiceName)
					.Where(x => allowedMethods.Contains(x.MethodName!))
					.Select(x => new
					{
						x.Parameters,
						x.ReturnValue,
						x.ExecutionTime,
						x.ClientName,
						x.MethodName
					})
					.FirstOrDefaultAsync();

				if (auditLog == null)
				{
					throw new InvalidOperationException("找不到畫布歷程紀錄");
				}

				var parameters = ParseJsonObject(auditLog.Parameters, "畫布歷程內容格式不正確");
				var loggedId = GetJsonValue(parameters, "Id")?.Value<long?>();

				if (loggedId != input.Id)
				{
					throw new InvalidOperationException("畫布歷程紀錄與目前資料不符");
				}

				var returnValue = ParseJsonObject(auditLog.ReturnValue, "畫布歷程執行結果格式不正確");
				if (GetJsonValue(returnValue, "Success")?.Value<bool?>() != true)
				{
					throw new InvalidOperationException("失敗的操作紀錄不可還原");
				}

				var htmlToken = GetJsonValue(parameters, "SaveHtml") ?? GetJsonValue(parameters, "Html");
				var cssToken = GetJsonValue(parameters, "SaveCss") ?? GetJsonValue(parameters, "Css");

				if (htmlToken == null)
				{
					throw new InvalidOperationException("此紀錄沒有可還原的畫布內容");
				}

				output.Html = htmlToken.Type == JTokenType.Null ? string.Empty : htmlToken.Value<string>() ?? string.Empty;
				output.Css = cssToken == null || cssToken.Type == JTokenType.Null
					? string.Empty
					: cssToken.Value<string>() ?? string.Empty;
				output.ExecutionTime = auditLog.ExecutionTime;
				output.ClientName = auditLog.ClientName ?? string.Empty;
				output.Operation = source.PublishMethod != null && auditLog.MethodName == source.PublishMethod
					? "publish"
					: "save";
				output.Success = true;
			}
			catch (Exception ex)
			{
				output.Error = ex.Message;
			}

			return output;
		}

		public async Task KeepOriginalCanvasAsync(CanvasAuditLogSource canvas, long id)
		{
			if (id <= 0) return;
			var originalCommandTimeout = db.Database.GetCommandTimeout();
			Core.Models.AuditLog? log = null;
			try
			{
				db.Database.SetCommandTimeout(KeepOriginalTimeoutSeconds);
				var source = GetCanvasAuditLogSource(canvas);
				var siteId = await loginUserData.GetWebsiteId();
				var methods = new[] { source.SaveMethod, source.PublishMethod }.OfType<string>().ToList();
				var parameterPrefix = $"{{\"Id\":{id},";
				var hasHistory = await db.AuditLogs.AsNoTracking().AnyAsync(x =>
					x.FK_WebsiteId == siteId
					&& x.ServiceName == source.ServiceName
					&& methods.Contains(x.MethodName!)
					&& x.Parameters!.StartsWith(parameterPrefix)
					&& x.ReturnValue!.Contains("\"Success\":true"));
				if (hasHistory) return;

				var content = await (await CanvasContents(canvas, id)).FirstOrDefaultAsync();
				if (content == null) return;
				// 沒有草稿的舊資料，編輯器開啟的是發布過的內容。
				var useDraft = !string.IsNullOrWhiteSpace(content.SaveHtml);
				var html = useDraft ? content.SaveHtml : content.Html;
				if (string.IsNullOrWhiteSpace(html)) return;

				var user = await loginUserData.GetUser();
				log = new Core.Models.AuditLog
				{
					FK_WebsiteId = siteId,
					UserId = user.Id,
					ClientName = user.UserName,
					BrowserInfo = "儲存前自動保留的內容",
					CustomData = OriginalMark,
					ExecutionTime = DateTime.Now,
					ServiceName = source.ServiceName,
					MethodName = methods[0],
					Parameters = JsonConvert.SerializeObject(new { Id = id, SaveHtml = html, SaveCss = useDraft ? content.SaveCss : content.Css }),
					ReturnValue = "{\"Success\":true}"
				};
				db.AuditLogs.Add(log);
				await db.SaveChangesAsync();
			}
			catch (Exception ex)
			{
				// 沒寫成功的紀錄不能留在 DbContext，否則接著的儲存會再寫一次。
				if (log != null) db.Entry(log).State = EntityState.Detached;
				logger.LogWarning(ex, "Canvas original content was not kept. Source={Source}, Id={Id}", canvas, id);
			}
			finally
			{
				db.Database.SetCommandTimeout(originalCommandTimeout);
			}
		}

		// 各種畫布目前的草稿與發布內容，網站範圍和各自的儲存功能相同。
		private async Task<IQueryable<CanvasContent>> CanvasContents(CanvasAuditLogSource source, long id)
		{
			if (source == CanvasAuditLogSource.TemplateFooter)
			{
				var commonSiteId = await loginUserData.GetCommonWebsiteId();
				return db.FooterTemplates.AsNoTracking()
					.Where(x => x.Id == id && x.templateSections.template.FK_WebsiteID == commonSiteId)
					.Select(x => new CanvasContent { SaveHtml = x.saveHtml, SaveCss = x.saveCss, Html = x.html, Css = x.css });
			}

			var siteId = await loginUserData.GetWebsiteId();
			return source switch
			{
				CanvasAuditLogSource.Advertise => db.Advertise.AsNoTracking()
					.Where(x => x.Id == id && x.FK_WebsiteId == siteId && !x.IsDeleted)
					.Select(x => new CanvasContent { SaveHtml = x.SaveHtml, SaveCss = x.SaveCss, Html = x.Html, Css = x.Css }),
				CanvasAuditLogSource.Article => db.Article.AsNoTracking()
					.Where(x => x.Id == id && x.FK_WebsiteId == siteId && !x.IsDeleted)
					.Select(x => new CanvasContent { SaveHtml = x.SaveHtml, SaveCss = x.SaveCss, Html = x.Html, Css = x.Css }),
				// 元件沒有草稿，儲存就是目前的內容；共用元件不限目前的網站。
				CanvasAuditLogSource.ObjectType => db.Html_Contents.AsNoTracking()
					.Where(x => x.Id == id && !x.IsDeleted)
					.Select(x => new CanvasContent { Html = x.Html, Css = x.Css }),
				CanvasAuditLogSource.WebMenu => db.WebMenus.AsNoTracking()
					.Where(x => x.Id == id && x.FK_WebsiteId == siteId && !x.IsDeleted)
					.Select(x => new CanvasContent { SaveHtml = x.SaveHtml, SaveCss = x.SaveCss, Html = x.Html, Css = x.Css }),
				CanvasAuditLogSource.Product => db.Prods.AsNoTracking()
					.Where(x => x.Id == id && x.FK_WebsiteId == siteId && !x.IsDeleted)
					.Select(x => new CanvasContent { SaveHtml = x.SaveHtml, SaveCss = x.SaveCss, Html = x.Html, Css = x.Css }),
				CanvasAuditLogSource.TechnicalCertificate => db.TechnicalCertificates.AsNoTracking()
					.Where(x => x.Id == id && x.FK_WebsiteId == siteId && !x.IsDeleted)
					.Select(x => new CanvasContent { SaveHtml = x.SaveHtml, SaveCss = x.SaveCss, Html = x.Html, Css = x.Css }),
				_ => throw new ArgumentException("不支援的畫布歷程來源")
			};
		}

		private static JObject ParseJsonObject(string? json, string errorMessage)
		{
			if (string.IsNullOrWhiteSpace(json))
			{
				throw new InvalidOperationException(errorMessage);
			}

			try
			{
				return JObject.Parse(json);
			}
			catch (JsonException ex)
			{
				throw new InvalidOperationException(errorMessage, ex);
			}
		}

		private static JToken? GetJsonValue(JObject json, string propertyName)
		{
			return json.GetValue(propertyName, StringComparison.OrdinalIgnoreCase);
		}

		private static CanvasAuditLogSourceSetting GetCanvasAuditLogSource(CanvasAuditLogSource source)
		{
			return source switch
			{
				CanvasAuditLogSource.Advertise => new("Advertise", "SaveConten", "ImportConten"),
				CanvasAuditLogSource.Article => new("Article", "SaveConten", "ImportConten"),
				CanvasAuditLogSource.ObjectType => new("ObjectType", null, "SaveConten"),
				CanvasAuditLogSource.WebMenu => new("WebMenu", "saveConten", "importConten"),
				CanvasAuditLogSource.Product => new("Product", "SaveConten", "ImportConten"),
				CanvasAuditLogSource.TechnicalCertificate => new("TechnicalCertificate", "SaveConten", "ImportConten"),
				CanvasAuditLogSource.TemplateFooter => new("Template", "saveDefaultFooter", "importDefaultFooter"),
				_ => throw new ArgumentException("不支援的畫布歷程來源")
			};
		}

		private sealed record CanvasAuditLogSourceSetting(
			string ServiceName,
			string? SaveMethod,
			string? PublishMethod)
		{
			// 只有發布、沒有草稿的來源，歷程不另外列出目前網站上的版本。
			public bool HasDraft => SaveMethod != null;
		}

		private sealed class CanvasContent
		{
			public string? SaveHtml { get; init; }
			public string? SaveCss { get; init; }
			public string? Html { get; init; }
			public string? Css { get; init; }
		}

		private sealed class CanvasAuditLogRow : CanvasAuditLogItemDto
		{
			public DateTime? EarliestTime { get; set; }
		}
	}
}
