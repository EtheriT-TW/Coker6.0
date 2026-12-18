using Microsoft.Playwright;

namespace EtheriT.Coker.Web.MVC.Diagnostics;

public static partial class BackofficeBrowserChecks
{
    private static async Task<BackofficeCheckOutcome> UploadFeedbackAsync(IBrowser browser,
        IWebHostEnvironment environment, ILogger logger, CancellationToken token)
    {
        await using var context = await browser.NewContextAsync(new() { ServiceWorkers = ServiceWorkerPolicy.Block });
        // Every transport is a local fixture. Never upload to the customer site.
        await context.RouteAsync("**/*", route => route.AbortAsync());
        var page = await context.NewPageAsync();
        var errors = CaptureErrors(page);
        using var cancellation = token.Register(() => { _ = ClosePageAsync(page); });
        try
        {
            await page.SetContentAsync("<div id='modal'><input id='file' type='file'><input id='locked' type='file' disabled></div>");
            await page.AddScriptTagAsync(new() { Content = """
                window.requests = []; window.progressPolls = []; window.completions = 0; window.notifications = [];
                window.fixtureNow = 0; Date.now = () => fixtureNow;
                window.waitTimers = new Map(); let timerId = 0;
                window.setInterval = callback => { const id = ++timerId; waitTimers.set(id, callback); return id; };
                window.clearInterval = id => waitTimers.delete(id);
                window.listeners = {}; window.failTransport = false; window.failAssets = false;
                window.co = { sweet: { error: () => {} } };
                window.Coker = { extend: value => Object.assign(co, value) };
                window._c = { Data: { Header: { 'X-Fixture': 'isolated' } } };
                window.$ = window.jQuery = values => ({ each: callback => values.forEach((value, i) => callback.call(value, i)) });
                $.ajaxSettings = { xhr: () => ({ upload: new EventTarget() }) };
                $.ajax = settings => {
                    if (settings.url === '/api/FileUpload/uploadProgress') {
                        const poll = { settings, done(callback) { this.success = callback; return this; },
                            fail(callback) { this.failure = callback; return this; } };
                        progressPolls.push(poll); return poll;
                    }
                    if (window.failTransport) throw new Error('Fixture transport failure');
                    const request = { settings, xhr: settings.xhr?.(), done(callback) { this.success = callback; return this; },
                        fail(callback) { this.failure = callback; return this; } };
                    requests.push(request); return request;
                };
                window.editorFixture = {
                    Modal: { getContentEl: () => document.querySelector('#modal') },
                    AssetManager: { __getBehaviour: () => ({ options: { types: ['coker-image-list-batch-upload'] } }),
                        getAll: () => [], add: () => { if (window.failAssets) throw new Error('Fixture asset failure'); } },
                    getSelected: () => null,
                    on: (event, callback) => (listeners[event] ||= []).push(callback),
                    trigger: (event, data) => { notifications.push({ event, success: data?.success });
                        (listeners[event] || []).forEach(callback => callback(data)); }
                };
                window.EtheriTCokerGrapesJS = { createEditor: config => { window.uploadConfig = config.initOptions ?? config; return editorFixture; } };
                """ });
            var webRoot = string.IsNullOrWhiteSpace(environment.WebRootPath)
                ? Path.Combine(environment.ContentRootPath, "wwwroot") : environment.WebRootPath;
            foreach (var source in new[] { "js/CokerCore/File.js", "js/Grapes/index.js" })
                await page.AddScriptTagAsync(new() { Content = await File.ReadAllTextAsync(Path.Combine(webRoot, source), token) });
            await page.EvaluateAsync("""
                () => {
                    grapesInit({ enableImageEditor: false });
                    window.startUpload = () => uploadConfig.assetManager.uploadFile({ target: {
                        files: [new File(['GIF89a'], 'large.gif', { type: 'image/gif' })] } }, () => completions++);
                    window.respond = response => requests.at(-1).success(response);
                    window.successResponse = { success: true, files: [{ name: 'large.gif', path: '/upload/fixture.avif' }], errorFiles: [] };
                    startUpload();
                }
                """);
            async Task Check(string assertion, string error)
            {
                token.ThrowIfCancellationRequested();
                if (!await page.EvaluateAsync<bool>(assertion)) throw new InvalidOperationException(error);
            }
            await Check("() => document.querySelector('#file').disabled && requests.length === 1 && completions === 0", "Upload did not lock the file input.");
            await page.EvaluateAsync("() => startUpload()");
            await Check("() => requests.length === 1", "A duplicate upload was submitted.");
            await Check("""
                () => {
                    const data = new DataTransfer();
                    data.items.add(new File(['GIF89a'], 'duplicate.gif', {type:'image/gif'}));
                    return !document.querySelector('#modal').dispatchEvent(new DragEvent('drop',
                        { dataTransfer: data, bubbles: true, cancelable: true }));
                }
                """, "A duplicate file drop was not blocked.");
            await page.EvaluateAsync("() => requests[0].xhr.upload.dispatchEvent(new ProgressEvent('progress', {lengthComputable:true, loaded:50,total:100}))");
            await Check("() => document.querySelector('.coker-asset-upload-feedback').textContent.includes('50%')", "Transfer percentage missing.");
            await page.EvaluateAsync("() => requests[0].xhr.upload.dispatchEvent(new ProgressEvent('load'))");
            await Check("() => document.querySelector('.coker-asset-upload-feedback').textContent.includes('處理中') && !document.querySelector('progress').hasAttribute('value') && completions === 0 && document.querySelector('#file').disabled", "Transfer completion was falsely reported as upload success.");
            await page.EvaluateAsync("() => { fixtureNow = 35000; waitTimers.forEach(tick => tick()); requests[0].xhr.upload.dispatchEvent(new ProgressEvent('load')); }");
            await Check("() => document.querySelector('.coker-asset-upload-waiting').textContent.includes('35 秒') && waitTimers.size === 1", "Processing timer was duplicated or reset by repeated transfer events.");
            await Check("() => progressPolls.length === 1 && progressPolls[0].settings.data.id === requests[0].settings.data.get('progressId') && progressPolls[0].settings.headers['X-Fixture'] === 'isolated'", "Server progress was not polled once per pending request with the upload's progressId.");
            await page.EvaluateAsync("() => progressPolls[0].success({ found: true, fileIndex: 0, fileCount: 1, step: '大圖（1/3）', stage: 'AVIF 準備影格', current: 12, total: 48, finished: false })");
            await Check("() => { const text = document.querySelector('.coker-asset-upload-feedback').textContent; const bar = document.querySelector('progress'); return text.includes('大圖（1/3）') && text.includes('AVIF 準備影格 第 12 / 48 張') && bar.max === 48 && bar.value === 12 && completions === 0 && document.querySelector('#file').disabled; }", "Server frame progress was not shown or was reported as completion.");
            await page.EvaluateAsync("() => { fixtureNow = 125000; waitTimers.forEach(tick => tick()); }");
            await Check("() => document.querySelector('.coker-asset-upload-waiting').textContent.includes('尚未確認完成') && completions === 0", "Long wait was incorrectly reported as completed.");
            await page.EvaluateAsync("() => respond(successResponse)");
            await Check("() => completions === 1 && !document.querySelector('#file').disabled && document.querySelector('#locked').disabled && !document.querySelector('.coker-asset-upload-feedback') && waitTimers.size === 0", "Success did not automatically remove feedback and restore inputs.");
            await page.EvaluateAsync("() => { const before = progressPolls.length; waitTimers.forEach(tick => tick()); window.pollsAfterFinish = progressPolls.length - before; }");
            await Check("() => pollsAfterFinish === 0", "Progress polling continued after the upload finished.");
            await Check("() => requests[0].settings.url === '/api/FileUpload/uploadFiles' && requests[0].settings.headers['X-Fixture'] === 'isolated' && requests[0].settings.data.get('gallery') === 'true' && requests[0].settings.data.get('files').name === 'large.gif'", "Progress changed the upload endpoint, headers or original file.");
            foreach (var response in new[] { "{success:false,errorFiles:['Type Error']}", "null" })
            {
                await page.EvaluateAsync("() => startUpload()");
                await page.EvaluateAsync("() => respond(" + response + ")");
                await Check("() => !document.querySelector('#file').disabled && document.querySelector('.coker-asset-upload-feedback').textContent.includes('失敗')", "Rejected or malformed response left the upload locked.");
            }
            await page.GetByRole(AriaRole.Button, new() { Name = "關閉提示" }).ClickAsync();
            await Check("() => !document.querySelector('.coker-asset-upload-feedback')", "Failure feedback cannot be dismissed.");
            await page.EvaluateAsync("() => { startUpload(); requests.at(-1).failure(); }");
            await Check("() => !document.querySelector('#file').disabled && document.querySelector('.coker-asset-upload-feedback').textContent.includes('失敗')", "Network failure left the upload locked.");
            await page.EvaluateAsync("() => { window.failTransport=true; startUpload(); window.failTransport=false; }");
            await Check("() => !document.querySelector('#file').disabled", "Synchronous transport failure left the upload locked.");
            await page.EvaluateAsync("() => { startUpload(); window.failAssets=true; respond(successResponse); window.failAssets=false; }");
            await Check("() => !document.querySelector('#file').disabled && notifications.at(-1).event === 'coker:image-editor:upload:complete' && notifications.at(-1).success === false", "Asset callback failure did not release the image editor.");
            await page.EvaluateAsync("() => { startUpload(); respond({...successResponse,errorFiles:['fixture failure']}); }");
            await Check("() => document.querySelector('.coker-asset-upload-feedback').textContent.includes('另有 1 個失敗')", "Partial upload failure was hidden.");
            await page.EvaluateAsync("() => { startUpload(); requests.at(-1).xhr.upload.dispatchEvent(new ProgressEvent('progress', {lengthComputable:false})); }");
            await Check("() => !document.querySelector('progress').hasAttribute('value')", "Unknown transfer length displayed a fabricated percentage.");
            await page.EvaluateAsync("() => editorFixture.trigger('destroy')");
            await Check("() => !document.querySelector('.coker-asset-upload-feedback') && !document.querySelector('#file').disabled", "Destroy left upload UI or input locks behind.");
            if (!errors.IsEmpty) throw new InvalidOperationException(string.Join(" | ", errors));
            return new(BackofficeTestStatus.Passed, "已在隔離瀏覽器確認上傳進度、伺服器影格處理進度、處理提示、重複提交保護及失敗恢復；未傳送實際檔案。");
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Isolated upload feedback check failed");
            return new(BackofficeTestStatus.Failed, "上傳提示或錯誤恢復未符合預期，請聯絡系統維護人員。");
        }
        finally { token.ThrowIfCancellationRequested(); }
    }
}
