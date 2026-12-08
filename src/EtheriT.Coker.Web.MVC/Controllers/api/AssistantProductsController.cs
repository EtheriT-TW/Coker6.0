using System.Net;
using EtheriT.Coker.Application;
using EtheriT.Coker.Web.MVC.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EtheriT.Coker.Web.MVC.Controllers.api;

[ApiController, Authorize, Route("api/AssistantProducts"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantProductsController(LoginUserData user, AssistantProductWorkflow workflow) : ControllerBase
{
    [HttpGet("Preview/{id:guid}")]
    public async Task<IActionResult> Preview(Guid id, Guid revision, CancellationToken token)
    {
        try
        {
            var value = await workflow.ReadPreview(id, revision, await user.GetWebsiteId(), await user.GetUserId(), token);
            var data = AssistantProductWorkflow.Data(value.Row);
            string Image(int index) => Url.Action(nameof(ImageFile), "AssistantProducts", new { id, index, revision, _site = value.Row.WebsiteId })!;
            string E(string? text) => WebUtility.HtmlEncode(text ?? "");
            var content = AssistantProductDraft.Canvas(data, Image, id.ToString("N"));
            var specs = string.Join("", data.Variants.Select(v => "<li>" + E(v.Spec1Type + " " + v.Spec1Value + " " + v.Spec2Type + " " + v.Spec2Value) +
                "；售價：" + E(value.Row.Currency) + " " + E(v.Price?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "不設定") + "；庫存：" + E(data.NoStockManagement == true ? "無須管理" : v.Stock?.ToString()) + "</li>"));
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Content("<!doctype html><html lang=\"zh-Hant\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>商品建立預覽</title><style>body{font:16px/1.6 sans-serif;margin:24px auto;padding:0 20px;max-width:1050px;color:#243746}img{max-width:100%;height:auto}figure{margin:16px 0}.row{display:flex;flex-wrap:wrap;gap:24px}.col-12{flex:1 1 100%}.col-md-6{flex:1 1 42%}table{border-collapse:collapse;width:100%}td,th{border:1px solid #ddd;padding:10px}.notice{padding:16px;background:#eef4fa}pre{white-space:pre-wrap}</style><body><h1>商品建立預覽</h1><p class=\"notice\">請核對資料，回聊天室確認後才會建立商品。</p><p>型號：" + E(data.ItemNo) + "；建立後：" + (data.Publish == true ? "立即上架" : "未上架") + "；進階版面：" + (data.Canvas ? "儲存以下版面" : "不儲存版面") + "</p><ul>" + specs + "</ul>" + content + "</body></html>", "text/html; charset=utf-8");
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }
    [HttpGet("Image/{id:guid}/{index:int}")]
    public async Task<IActionResult> ImageFile(Guid id, int index, Guid revision, CancellationToken token)
    {
        try
        {
            var preview = await workflow.ReadPreview(id, revision, await user.GetWebsiteId(), await user.GetUserId(), token);
            if (index < 0 || index >= preview.Photos.Length || !AssistantProductWorkflow.Data(preview.Row).ImageIndexes.Contains(index)) return NotFound();
            var photo = preview.Photos[index]; Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(Convert.FromBase64String(photo.Base64Data), photo.MediaType);
        }
        catch (AssistantHistoryException ex) { return StatusCode(ex.Status, new { message = ex.Message }); }
    }
}
