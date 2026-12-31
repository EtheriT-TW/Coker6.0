using DevExtreme.AspNet.Mvc;
using EtheriT.Coker.Application.Dto.AuditLog;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.AuditLog
{
	public interface IAuditLogAppService
	{
		public Task<JsonResult> GetAllList(DataSourceLoadOptions loadOptions);
		public Task<CanvasAuditLogOutputDto> GetCanvasHistory(CanvasAuditLogInputDto input);
		public Task<CanvasAuditLogDetailOutputDto> GetCanvasHistoryDetail(CanvasAuditLogDetailInputDto input);
		/// <summary>這一頁還沒有任何紀錄時，儲存前先留下目前的內容。失敗時不影響儲存。</summary>
		public Task KeepOriginalCanvasAsync(CanvasAuditLogSource source, long id);
	}
}
