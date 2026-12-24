Coker.extend({
    File: {
        Upload: function (formData, callbacks) {
            // 從媒體庫選的檔案不重新上傳，直接綁定既有檔案；回傳格式相同。
            const libraryFileId = co.MediaLibrary?.findReference(formData);
            if (libraryFileId) return co.MediaLibrary.bind(libraryFileId, formData);
            if (callbacks && typeof formData?.append === 'function') {
                // 讓後端回報動畫影格處理進度（GET /api/FileUpload/uploadProgress?id=...）。
                const progressId = (window.crypto?.randomUUID?.() ||
                    `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`).replace(/[^A-Za-z0-9_-]/g, '');
                formData.append('progressId', progressId);
                callbacks.started?.(progressId);
            }
            const settings = {
                url: '/api/FileUpload/uploadFiles',
                type: 'POST',
                data: formData,
                headers: _c.Data.Header,
                contentType: false,
                crossDomain: false,
                //dataType: 'json',
                //mimeType: "multipart/form-data",
                processData: false
            };
            if (callbacks) settings.xhr = function () {
                const xhr = $.ajaxSettings.xhr();
                if (xhr.upload) {
                    xhr.upload.addEventListener('progress', function (event) { callbacks.progress?.(event); });
                    xhr.upload.addEventListener('load', function () { callbacks.transferred?.(); });
                }
                return xhr;
            };
            return $.ajax(settings);
        },
        CreateUploadFeedback: function (editor) {
            let busy = false;
            let progressId = null;
            let pollPending = false;
            let processing = false;
            let disposed = false;
            let hasImages = false;
            let processingStartedAt = 0;
            let waitingTimer = null;
            let waiting;
            let panel;
            let message;
            let progress;
            let close;
            let lockedInputs = [];
            let uploadRoot;
            function stopPolling() {
                pollPending = false;
                progressId = null;
            }
            function showServerProgress(state) {
                if (!busy || !processing || !state?.found || state.finished) return;
                const parts = [];
                if (state.fileCount > 1) parts.push(`第 ${state.fileIndex + 1} / ${state.fileCount} 個檔案`);
                if (state.step) parts.push(state.step);
                let text = state.stage || '處理中';
                if (state.total > 0) text += ` 第 ${state.current} / ${state.total} 張`;
                parts.push(text);
                message.textContent = `圖片處理中：${parts.join('，')}`;
                if (state.total > 0) {
                    progress.max = state.total;
                    progress.value = state.current;
                } else {
                    progress.removeAttribute('value');
                }
            }
            function pollServerProgress() {
                if (!progressId || pollPending) return;
                const requestedId = progressId;
                pollPending = true;
                $.ajax({
                    url: '/api/FileUpload/uploadProgress',
                    type: 'GET',
                    data: { id: requestedId },
                    headers: _c.Data.Header,
                    cache: false,
                    dataType: 'json'
                })
                    .done(function (state) {
                        if (requestedId !== progressId) return;
                        pollPending = false;
                        showServerProgress(state);
                    })
                    .fail(function () { if (requestedId === progressId) pollPending = false; });
            }
            function updateWaiting() {
                pollServerProgress(); // 與等待秒數共用同一個每秒計時器。
                const seconds = Math.max(0, Math.floor((Date.now() - processingStartedAt) / 1000));
                waiting.textContent = `已等待 ${seconds} 秒。${seconds >= 120
                    ? '處理時間較長，目前仍在等待伺服器回覆，尚未確認完成，請勿重複上傳。'
                    : seconds >= 30 ? '較大的檔案或動畫處理可能需要較長時間，請稍候。' : '正在等待伺服器回覆。'}`;
            }
            function blockDrop(event) {
                if (busy && event.dataTransfer?.files?.length) {
                    event.preventDefault();
                    event.stopImmediatePropagation();
                }
            }
            function unlock() {
                if (waitingTimer !== null) clearInterval(waitingTimer);
                waitingTimer = null;
                stopPolling();
                lockedInputs.forEach(input => {
                    input.element.disabled = input.disabled;
                    if (!input.disabled) input.element.value = ''; // Selecting the same file can retry after failure.
                });
                lockedInputs = [];
                uploadRoot?.removeEventListener('drop', blockDrop, true);
                uploadRoot?.removeAttribute('aria-busy');
                uploadRoot = null;
                busy = false;
            }
            function createPanel() {
                if (panel?.isConnected) return;
                panel = document.createElement('div');
                panel.className = 'coker-asset-upload-feedback';
                panel.style.cssText = 'position:fixed;bottom:20px;right:20px;z-index:2147483646;max-width:calc(100vw - 40px);width:360px;padding:16px;background:#fff;color:#222;border:1px solid #bbb;border-radius:6px;box-shadow:0 4px 16px #0004;';
                message = document.createElement('div');
                message.setAttribute('role', 'status');
                message.setAttribute('aria-live', 'polite');
                message.style.marginBottom = '8px';
                progress = document.createElement('progress');
                progress.max = 100;
                progress.setAttribute('aria-label', '檔案上傳進度');
                progress.style.width = '100%';
                waiting = document.createElement('div');
                waiting.className = 'coker-asset-upload-waiting';
                waiting.style.cssText = 'font-size:13px;margin-top:8px;';
                waiting.hidden = true;
                close = document.createElement('button');
                close.type = 'button';
                close.textContent = '關閉提示';
                close.style.cssText = 'margin-top:8px;';
                close.onclick = function () { if (!busy) panel.remove(); };
                panel.append(message, progress, waiting, close);
                document.body.append(panel);
            }
            const feedback = {
                get busy() { return busy; },
                get disposed() { return disposed; },
                start: function (files) {
                    if (busy || disposed) return false;
                    createPanel();
                    busy = true;
                    processing = false;
                    waiting.hidden = true;
                    hasImages = files.some(file => /^image\//i.test(file.type || ''));
                    message.textContent = `正在上傳 ${files.length} 個檔案，請稍候…`;
                    progress.hidden = false;
                    progress.max = 100;
                    progress.removeAttribute('value');
                    close.hidden = true;
                    uploadRoot = editor.Modal?.getContentEl?.();
                    if (uploadRoot) {
                        uploadRoot.setAttribute('aria-busy', 'true');
                        lockedInputs = Array.from(uploadRoot.querySelectorAll('input[type="file"]'))
                            .map(element => ({ element, disabled: element.disabled }));
                        lockedInputs.forEach(input => { input.element.disabled = true; });
                        uploadRoot.addEventListener('drop', blockDrop, true);
                    }
                    return true;
                },
                track: function (id) {
                    if (busy) progressId = id || null;
                },
                progress: function (event) {
                    if (!busy || processing) return;
                    if (!event.lengthComputable || !event.total) return;
                    if (event.loaded >= event.total) { feedback.processing(); return; }
                    const percent = Math.min(99, Math.floor(event.loaded * 100 / event.total));
                    progress.value = percent;
                    message.textContent = `檔案上傳中 ${percent}%`;
                },
                processing: function () {
                    if (!busy || processing) return;
                    processing = true;
                    processingStartedAt = Date.now();
                    waiting.hidden = false;
                    updateWaiting();
                    waitingTimer = setInterval(updateWaiting, 1000);
                    progress.removeAttribute('value');
                    message.textContent = hasImages ? '檔案已傳送，圖片處理中，請稍候…' : '檔案已傳送，處理中，請稍候…';
                },
                finish: function (success, count, failedCount) {
                    if (!busy) return;
                    unlock();
                    if (success && !failedCount) {
                        panel.remove();
                        return;
                    }
                    progress.hidden = true;
                    waiting.hidden = true;
                    close.hidden = false;
                    message.textContent = success
                        ? `已完成上傳 ${count} 個檔案${failedCount ? `，另有 ${failedCount} 個失敗，請重新上傳失敗的檔案` : '。'}`
                        : '上傳失敗，請稍後重試。';
                },
                dispose: function () { disposed = true; unlock(); panel?.remove(); }
            };
            editor.on('destroy', feedback.dispose);
            return feedback;
        },
        Upload360: function (formData) {
            return $.ajax({
                url: '/api/FileUpload/upload360Files',
                type: 'POST',
                data: formData,
                headers: _c.Data.Header,
                contentType: false,
                crossDomain: false,
                dataType: 'json',
                mimeType: "multipart/form-data",
                processData: false
            });
        },
        UploadYTLink: function (data) {
            return $.ajax({
                url: "/api/FileUpload/uploadYTLink",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        UploadExternalVideo: function (formData) {
            return $.ajax({
                url: "/api/FileUpload/uploadExternalVideo",
                type: "POST",
                data: formData,
                headers: _c.Data.Header,
                contentType: false,
                crossDomain: false,
                processData: false
            });
        },
        getFileList: function (obj) {
            return $.ajax({
                url: "/api/FileUpload/getFileList",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify({ type: obj.type, id: obj.id }),
                dataType: "json"
            });
        },
        getImgFile: function (data) {
            return $.ajax({
                url: "/api/FileUpload/getImgFiles",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        getAdFile: function (Aid, type) {
            return $.ajax({
                url: "/api/FileUpload/getAdvertiseFiles/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { Aid: Aid, type: type }
            });
        },
        fileSortChange: function (data) {
            return $.ajax({
                url: "/api/FileUpload/fileSortChange",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        fileDataChange: function (data) {
            return $.ajax({
                url: "/api/FileUpload/fileDataChange",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        Delete: function (guid) {
            return $.ajax({
                url: "/api/FileUpload/DeleteFile",
                type: "Delete",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify({ key: guid }),
                dataType: "json"
            });
        },
        // 查詢哪些圖片沒有任何使用處；recycle 為 true 時移到資源回收桶。
        UnusedImages: function (keys, recycle, paths) {
            return $.ajax({
                url: "/api/FileUpload/UnusedImages",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify({ keys: keys, paths: paths || [], recycle: recycle === true }),
                dataType: "json"
            });
        },
        DeleteFileById: function (data) {
            return $.ajax({
                url: "/api/FileUpload/DeleteFileById",
                type: "Post",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        UploadImageInit: function (elementId, label_text) {
            const upload = new FileUploadWithPreview.FileUploadWithPreview(elementId, Option = {
                accept: "image/*",
                multiple: true,
                text: {
                    browse: "　瀏 覽　",
                    chooseFile: "選擇圖片...",
                    label: "圖片上傳",
                },
            });
            return upload;
        },
        UploadFileInit: function (elementId, label_text) {
            const upload = new FileUploadWithPreview.FileUploadWithPreview(elementId, Option = {
                accept: ".pdf,.dwg,.csv,.doc,.docx,.xls,.xlsx",
                multiple: true,
                text: {
                    browse: "　瀏 覽　",
                    chooseFile: "選擇圖片...",
                    label: "圖片上傳",
                },
            });
            return upload;
        },
        Upload360Init: function (elementId, label_text) {
            const upload = new FileUploadWithPreview.FileUploadWithPreview(elementId, Option = {
                accept: "image/*",
                multiple: true,
                text: {
                    browse: "　瀏 覽　",
                    chooseFile: "選擇多張圖片...",
                    label: "360圖片上傳(檔名請按編號排序 ex: image-1.jpg、image-2.jpg...)",
                    selectedCount: "張圖片已選擇",
                },
            });
            return upload;
        },
        UploadVideoInit: function (elementId, label_text) {
            const upload = new FileUploadWithPreview.FileUploadWithPreview(elementId, Option = {
                accept: "video/*",
                multiple: true,
                text: {
                    browse: "　瀏 覽　",
                    chooseFile: "選擇檔案...",
                    label: "影片上傳",
                },
            });
            return upload;
        },
        UploadVideoPreviewInit: function (elementId, label_text) {
            const upload = new FileUploadWithPreview.FileUploadWithPreview(elementId, Option = {
                accept: "video/*",
                text: {
                    browse: "　瀏 覽　",
                    chooseFile: "選擇檔案...",
                    label: "影片上傳",
                },
            });
            return upload;
        }
    }
});
