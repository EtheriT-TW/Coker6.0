using System.Net;
using System.Security.Cryptography;
using System.Text;
using EtheriT.Coker.Application.Shared.Dto.Order;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty.LinePayDto;
using EtheriT.Coker.Application.ThirdParty;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeSandboxChecks
{
    private static async Task LinePayV4Contracts(BackofficeSandbox box)
    {
        const string transaction = "2023042201206549310";
        const string secret = "fixture-secret-do-not-log";
        const string accessToken = "fixture-access-token-do-not-log";
        var website = await box.Db.Websites.SingleAsync(x => x.Id == PublicFixtureSite);
        var savedTitle = website.Title;
        website.Title = "unsaved-business-change";
        var options = box.Services.GetRequiredService<DbContextOptions<CokerDbContext>>();
        var diagnostics = new LinePayDiagnostics(options, NullLogger.Instance);
        var handler = new LinePayFixtureHandler(secret);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://linepay.invalid") };
        var api = new LinePayApiClient(http, diagnostics.WriteAsync);
        var mapper = box.Services.GetRequiredService<AutoMapper.IMapper>();
        var order = new PayOrderData { OrderId = "123-2", PayableAmount = 100, Currency = "TWD",
            Items = new() { new() { ItemId = "1", Name = "fixture-product-do-not-log", Quantity = 2, PayUnitPrice = 50 } } };
        var requestBody = mapper.Map<LinePayRequestBodyDto>(order);
        var requestJson = JObject.FromObject(requestBody);
        Require(requestJson["amount"]!.Type == JTokenType.Integer
            && requestJson["packages"]![0]!["amount"]!.Type == JTokenType.Integer
            && requestJson["packages"]![0]!["products"]![0]!["quantity"]!.Type == JTokenType.Integer
            && requestJson["packages"]![0]!["products"]![0]!["price"]!.Type == JTokenType.Integer,
            "Payment amounts, quantities and prices must be JSON numbers.");
        var endpoints = new (HttpMethod Method, string Path, object? Body, string Query)[]
        {
            (HttpMethod.Post, "/v4/payments/request", requestBody, ""),
            (HttpMethod.Post, $"/v4/payments/{transaction}/confirm", new LinePayConfirmRequestDto { amount = 100, currency = "TWD" }, ""),
            (HttpMethod.Post, $"/v4/payments/authorizations/{transaction}/void", null, ""),
            (HttpMethod.Get, $"/v4/payments/requests/{transaction}/check", null, ""),
            (HttpMethod.Post, $"/v4/payments/{transaction}/refund", new { refundAmount = 30 }, ""),
            (HttpMethod.Post, $"/v4/payments/{transaction}/refund", new { }, ""),
            (HttpMethod.Get, "/v4/payments", null, $"transactionId={transaction}")
        };
        foreach (var endpoint in endpoints)
        {
            var flow = new LinePayOperation { SiteId = PublicFixtureSite, OrderId = 123,
                TransactionId = transaction, Operation = "V4Fixture" };
            handler.Response = JsonConvert.SerializeObject(new { returnCode = "0000", returnMessage = "OK",
                info = new { transactionId = transaction, paymentProvider = "EPI", paymentAccessToken = accessToken } });
            var result = await api.SendAsync<LinePayResponseDto>(flow, endpoint.Method, endpoint.Path,
                endpoint.Body, endpoint.Query, "fixture-channel", secret);
            Require(result.ReturnCode == "0000" && flow.TransactionId == transaction && flow.PaymentProvider == "EPI",
                "V4 response/transaction/provider was lost.");
            Require(handler.LastUri == endpoint.Path + (endpoint.Query.Length == 0 ? "" : "?" + endpoint.Query),
                "Incorrect V4 endpoint/query.");
            if (endpoint.Path.EndsWith("/void", StringComparison.Ordinal))
                Require(handler.LastBody == "", "Void must not send product data.");
            if (endpoint.Body?.GetType().GetProperties().Length == 0)
                Require(handler.LastBody == "{}", "Full refund must omit refundAmount, not send null.");
            var records = await box.Db.AuditLogs.AsNoTracking().Where(x => x.CustomData == flow.TraceId).ToListAsync();
            Require(records.Count == 2 && records.All(x => x.FK_WebsiteId == PublicFixtureSite)
                && records.Any(x => x.ReturnValue!.Contains("ApiResponse") && x.ReturnValue.Contains("EPI")),
                "Request/response audit records are missing or have wrong site scope.");
        }
        // Typed response models preserve V4 additions and 19-digit numeric IDs without JavaScript precision loss.
        handler.Response = "{\"returnCode\":\"0000\",\"returnMessage\":\"OK\",\"info\":{\"transactionId\":2023042201206549310,\"paymentProvider\":\"EPI\"}}";
        var typed = await api.SendAsync<LinePayConfirmResponseDto>(NewFlow(), HttpMethod.Post,
            endpoints[1].Path, endpoints[1].Body, "", "fixture-channel", secret);
        Require(typed.Info?.TransactionId == transaction && typed.Info.PaymentProvider == "EPI", "Confirm DTO lost V4 data.");
        handler.Response = "{\"returnCode\":\"0000\",\"info\":[{\"transactionId\":2023042201206549310,\"paymentProvider\":\"TSP\",\"refundList\":[]}]}";
        var details = await api.SendAsync<LinePayRefundCheckResponseDto>(NewFlow(), HttpMethod.Get,
            "/v4/payments", null, $"transactionId={transaction}", "fixture-channel", secret);
        Require(details.info[0].transactionId == transaction && details.info[0].paymentProvider == "TSP"
            && details.info[0].refundList.Count == 0, "Details array/provider/empty refunds were not handled.");
        handler.Response = "{\"returnCode\":\"1283\",\"returnMessage\":\"Risk rejected\"}";
        var rejected = NewFlow();
        await api.SendAsync<LinePayResponseDto>(rejected, HttpMethod.Post, endpoints[1].Path, endpoints[1].Body, "", "fixture-channel", secret);
        Require(rejected.ApiOutcome == "Rejected", "An explicit provider rejection must be distinguished from network uncertainty.");
        foreach (var failure in new[] { "timeout", "http", "json", "missing-code" })
        {
            handler.Failure = failure;
            var flow = NewFlow();
            var previousCalls = handler.Calls;
            var threw = false;
            try { await api.SendAsync<LinePayResponseDto>(flow, HttpMethod.Post, endpoints[1].Path,
                endpoints[1].Body, "", "fixture-channel", secret); }
            catch (Exception) { threw = true; }
            Require(threw && handler.Calls == previousCalls + 1 && flow.ApiOutcome == "Unknown",
                "Transport failures must remain unknown without automatic retries.");
            var entries = await box.Db.AuditLogs.AsNoTracking().Where(x => x.CustomData == flow.TraceId).ToListAsync();
            Require(entries.Any(x => x.ReturnValue!.Contains("ApiException")), "Transport failure audit was lost.");
        }
        handler.Failure = null;
        var localFailure = NewFlow(); localFailure.ApiOutcome = "Success"; localFailure.Phase = "SavingOrder";
        await diagnostics.ExceptionAsync(localFailure, new InvalidOperationException(secret + accessToken));
        var logText = string.Join("\n", await box.Db.AuditLogs.AsNoTracking().Where(x => x.ServiceName == "LinePay")
            .Select(x => x.Parameters + x.ReturnValue).ToListAsync());
        Require(!logText.Contains(secret) && !logText.Contains(accessToken) && !logText.Contains("fixture-product-do-not-log")
            && !logText.Contains("X-LINE-Authorization") && logText.Contains("Risk rejected")
            && logText.Contains("SavingOrder"), "Audit records leak sensitive data or omit useful failure stages.");
        Require(LinePayDiagnostics.SafeText("token=secret123 user@example.invalid https://example.invalid/pay?token=x") is { } safe
            && !safe.Contains("secret123") && !safe.Contains("user@") && !safe.Contains("https://"), "Diagnostic text sanitization failed.");
        Require(await box.Db.Websites.AsNoTracking().Where(x => x.Id == PublicFixtureSite).Select(x => x.Title).SingleAsync() == savedTitle,
            "Audit writes must not save the caller's tracked business changes.");
        // A broken audit destination must not turn a successful provider reply into a failed payment.
        var brokenDiagnostics = new LinePayDiagnostics(new DbContextOptionsBuilder<CokerDbContext>().Options, NullLogger.Instance);
        handler.Response = "{\"returnCode\":\"0000\",\"returnMessage\":\"OK\"}";
        var fallbackApi = new LinePayApiClient(http, brokenDiagnostics.WriteAsync);
        Require((await fallbackApi.SendAsync<LinePayResponseDto>(NewFlow(), HttpMethod.Post, endpoints[1].Path,
            endpoints[1].Body, "", "fixture-channel", secret)).ReturnCode == "0000", "Audit failure changed payment result.");
        LinePayOperation NewFlow() => new() { SiteId = PublicFixtureSite, OrderId = 123,
            TransactionId = transaction, Operation = "V4Fixture" };
    }

    private sealed class LinePayFixtureHandler(string secret) : HttpMessageHandler
    {
        public string Response { get; set; } = "{}";
        public string? Failure { get; set; }
        public string? LastUri { get; private set; }
        public string? LastBody { get; private set; }
        public int Calls { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Require(request.Content?.Headers.ContentType?.MediaType == "application/json", "LINE Pay requires JSON Content-Type.");
            LastUri = request.RequestUri!.PathAndQuery;
            LastBody = request.Content == null ? "" : await request.Content.ReadAsStringAsync(token);
            var nonce = request.Headers.GetValues("X-LINE-Authorization-Nonce").Single();
            Require(Guid.TryParse(nonce, out _), "Nonce must be a UUID.");
            var payload = request.Method == HttpMethod.Get ? request.RequestUri.Query.TrimStart('?') : LastBody;
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(secret + request.RequestUri.AbsolutePath + payload + nonce)));
            Require(request.Headers.GetValues("X-LINE-Authorization").Single() == signature
                && request.Headers.GetValues("X-LINE-ChannelId").Single() == "fixture-channel",
                "Signature must cover exactly the V4 path and actual body/query.");
            if (Failure == "timeout") throw new TaskCanceledException("fixture timeout");
            return new HttpResponseMessage(Failure == "http" ? HttpStatusCode.BadGateway : HttpStatusCode.OK)
            {
                Content = new StringContent(Failure is "http" or "json" ? "not-json" : Failure == "missing-code" ? "{}" : Response,
                    Encoding.UTF8, "application/json")
            };
        }
    }
}
