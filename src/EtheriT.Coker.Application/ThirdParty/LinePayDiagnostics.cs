using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EtheriT.Coker.Application.Shared.Dto.ThirdParty.LinePayDto;
using AuditLogEntity = EtheriT.Coker.Core.Models.AuditLog;
using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EtheriT.Coker.Application.ThirdParty;

// One context per entry point; nested cancellation/check/refund calls share the trace.
public sealed class LinePayOperation
{
    public string TraceId { get; } = Guid.NewGuid().ToString("N");
    public string Operation { get; init; } = "";
    public long SiteId { get; set; }
    public long? OrderId { get; set; }
    public string? TransactionId { get; set; }
    public string? MerchantOrderId { get; set; }
    public string Phase { get; set; } = "Preparing";
    public string? ApiOutcome { get; set; }
    public string? PaymentProvider { get; set; }
    public string? FailureReason { get; set; }
}

public sealed class LinePayDiagnostics(DbContextOptions<CokerDbContext> options, ILogger logger)
{
    // Messages are diagnostic text, never raw request/response bodies, headers or exception messages.
    public static string? SafeText(string? value)
    {
        if (value == null) return null;
        value = value.Length > 1000 ? value[..1000] : value;
        value = Regex.Replace(value, @"https?://[^\s]+", "[url]", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"[\w.+-]+@[\w.-]+", "[email]");
        value = Regex.Replace(value, @"(?i)(secret|authorization|token|regkey|password)\s*[:=]\s*[^\s,;]+", "$1=[redacted]");
        value = Regex.Replace(value, @"\b\d{8,}\b", "[number]");
        return new string(value.Where(c => !char.IsControl(c)).Take(500).ToArray());
    }

    private static string? SafeIdentifier(string? value, int maxLength) =>
        value == null ? null : value.Length <= maxLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')
            ? value : "[invalid]";

    public async Task WriteAsync(LinePayOperation flow, string eventName, object? details = null, bool warning = false)
    {
        var parameters = JsonConvert.SerializeObject(new
        {
            flow.TraceId, flow.SiteId, flow.OrderId, TransactionId = SafeIdentifier(flow.TransactionId, 19),
            MerchantOrderId = SafeIdentifier(flow.MerchantOrderId, 100), flow.Operation
        });
        var result = JsonConvert.SerializeObject(new
        {
            Event = eventName, flow.Phase, flow.ApiOutcome, flow.PaymentProvider, flow.FailureReason, Details = details
        });
        // Independent context: logging must not save/rollback tracked order changes.
        try
        {
            await using var logDb = new CokerDbContext(options);
            logDb.AuditLogs.Add(new AuditLogEntity
            {
                ServiceName = "LinePay", MethodName = flow.Operation,
                FK_WebsiteId = flow.SiteId > 0 ? flow.SiteId : null,
                ExecutionTime = DateTime.Now, Parameters = parameters, ReturnValue = result,
                CustomData = flow.TraceId
            });
            await logDb.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Preserve only the safe projection in the host log when the audit store is unavailable.
            logger.LogError("LINE Pay audit persistence failed: {ExceptionType}; {Context}; {Result}",
                ex.GetType().Name, parameters, result);
        }
        if (warning) logger.LogWarning("LINE Pay {Context}; {Result}", parameters, result);
        else logger.LogInformation("LINE Pay {Context}; {Result}", parameters, result);
    }

    public Task ExceptionAsync(LinePayOperation flow, Exception ex) => WriteAsync(flow, "ProcessingException", new
    {
        ExceptionType = ex.GetType().FullName,
        InnerExceptionType = ex.InnerException?.GetType().FullName,
        // Stack frames identify local DB/mail/serialization failures without logging exception data/messages.
        Stack = ex.StackTrace is { } stack ? stack[..Math.Min(stack.Length, 1800)] : null
    }, true);
}

// Shared by every LINE Pay endpoint. No automatic retries for money-moving requests.
public sealed class LinePayApiClient(HttpClient client, Func<LinePayOperation, string, object?, bool, Task> record)
{
    public async Task<T> SendAsync<T>(LinePayOperation flow, HttpMethod method, string apiPath,
        object? body, string queryString, string channelId, string secret) where T : LinePayResponseDto
    {
        var timer = Stopwatch.StartNew();
        int? httpStatus = null;
        var json = body == null ? "" : JsonConvert.SerializeObject(body);
        var nonce = Guid.NewGuid().ToString();
        var signedData = secret + apiPath + (method == HttpMethod.Get ? queryString : json) + nonce;
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(signedData)));
        using var request = new HttpRequestMessage(method, apiPath + (queryString.Length == 0 ? "" : "?" + queryString));
        request.Headers.Add("X-LINE-ChannelId", channelId);
        request.Headers.Add("X-LINE-Authorization-Nonce", nonce);
        request.Headers.Add("X-LINE-Authorization", signature);
        // An empty content object supplies the required Content-Type even for GET and bodyless Void.
        request.Content = new StringContent(method == HttpMethod.Post ? json : "", Encoding.UTF8, "application/json");
        var payload = body == null ? null : JObject.Parse(json);
        flow.Phase = "Sending";
        flow.ApiOutcome = null;
        await record(flow, "ApiRequest", new
        {
            Method = method.Method, ApiPath = apiPath, Host = client.BaseAddress?.Host,
            Amount = payload?["amount"]?.Value<decimal?>(), Currency = payload?["currency"]?.Value<string>(),
            RefundAmount = payload?["refundAmount"]?.Value<decimal?>()
        }, false);
        try
        {
            using var response = await client.SendAsync(request);
            httpStatus = (int)response.StatusCode;
            var responseText = await response.Content.ReadAsStringAsync();
            flow.Phase = "ReadingResponse";
            var data = JObject.Parse(responseText);
            var code = data["returnCode"]?.Value<string>();
            var info = data["info"] is JArray list ? list.FirstOrDefault() : data["info"];
            flow.TransactionId = info?["transactionId"]?.Value<string>() ?? flow.TransactionId;
            flow.PaymentProvider = info?["paymentProvider"]?.Value<string>() is "TSP" ? "TSP"
                : info?["paymentProvider"]?.Value<string>() is "EPI" ? "EPI" : null;
            flow.ApiOutcome = !response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(code) ? "Unknown"
                : apiPath.EndsWith("/check", StringComparison.Ordinal) && (code is "0000" or "0110" or "0121" or "0122" or "0123") ? "Status"
                : code == "0000" ? "Success" : "Rejected";
            flow.Phase = "ApiReturned";
            await record(flow, "ApiResponse", new
            {
                Method = method.Method, ApiPath = apiPath, Host = client.BaseAddress?.Host, HttpStatus = httpStatus,
                ElapsedMs = timer.ElapsedMilliseconds, ReturnCode = LinePayDiagnostics.SafeText(code),
                ReturnMessage = LinePayDiagnostics.SafeText(data["returnMessage"]?.Value<string>()),
                RefundTransactionId = info?["refundTransactionId"]?.Value<string>() is { } refundId
                    && refundId.Length <= 19 && refundId.All(char.IsAsciiDigit) ? refundId : null
            }, !response.IsSuccessStatusCode || code != "0000");
            response.EnsureSuccessStatusCode();
            if (string.IsNullOrWhiteSpace(code)) throw new JsonSerializationException("LINE Pay response has no returnCode.");
            var result = JsonConvert.DeserializeObject<T>(responseText)
                ?? throw new JsonSerializationException("Empty LINE Pay response.");
            flow.Phase = "LocalProcessing";
            return result;
        }
        catch (Exception ex)
        {
            // HTTP failures, timeouts and unreadable responses do not prove a payment was rejected.
            if (flow.Phase != "ApiReturned") flow.ApiOutcome = "Unknown";
            await record(flow, "ApiException", new
            {
                Method = method.Method, ApiPath = apiPath, Host = client.BaseAddress?.Host, HttpStatus = httpStatus,
                ElapsedMs = timer.ElapsedMilliseconds, ExceptionType = ex.GetType().FullName,
                ResultUnknown = flow.ApiOutcome == "Unknown"
            }, true);
            throw;
        }
    }
}
