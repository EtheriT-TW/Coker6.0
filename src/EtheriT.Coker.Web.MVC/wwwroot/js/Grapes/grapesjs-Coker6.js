function coker6Plugin(editor, options = {}) {
    let settings = {
        save: function () { return false; },
        import: function () { return false; },
        restoreHistory: null,
        getComponer: function () { return false; },
        asset: [],
        iconPickerOpt: { cols: 4, rows: 4, footer: false, iconset: "GoogleMaterialSymbolsOutlined" }
    };
    $.extend(true, settings, options);
    editor.settings = settings;
    const AssetManager = editor.AssetManager;
    const categories = editor.BlockManager.getCategories();
    const BlockManager = editor.BlockManager;
    const panelManager = editor.Panels;
    let $gjs_select = null;

    /*檔案管理*/
    AssetManager.addType('image', {
        view: {
            attributes: { 'Guid': 'custom-value' }
        }
    });

    editor.on('asset:add', (option) => {
        //console.log("asset:add");
    });

    // 目前開啟的圖片視窗要選什麼：批次建立相簿或輪播時可以一次選多個。
    function assetPickerMode() {
        const options = AssetManager.__getBehaviour?.().options || {};
        const types = Array.isArray(options.types) ? options.types : [];
        const multiple = types.some(type => type.endsWith('-batch-upload'));
        if (options.cokerFileAsset === true) return { kind: 'file', label: '檔案', multiple };
        if (types.includes('coker-swiper-batch-upload')) return { kind: 'media', label: '圖片或影片', multiple };
        if (types.includes('video')) return { kind: 'video', label: '影片', multiple };
        return { kind: 'image', label: '圖片', multiple };
    }

    // 選好的檔案比照剛上傳完成的檔案加入清單；單選時等同在清單中雙擊該圖片，直接套用。
    async function pickSiteAssets() {
        const { kind, multiple } = assetPickerMode();
        const items = await co.MediaLibrary.open({
            kind,
            multiple,
            // 電子報沿用收信軟體能顯示的格式。
            formats: settings.enableNewsletter && kind === 'image' ? 'image/jpeg,image/png,image/gif' : ''
        });
        if (!items.length || !AssetManager.isOpen()) return;
        // 不帶 guid：圖片可能屬於站內其他地方，按「×」時先確認沒有使用才詢問是否刪除。
        const assets = items.map(item => ({
            src: item.path,
            name: item.name,
            type: item.contentType.startsWith('image/') ? 'image' : item.contentType.startsWith('video/') ? 'video' : 'file',
            mimeType: item.contentType
        }));
        AssetManager.add(assets);
        editor.trigger('coker:asset-upload:complete', { success: true, assets });
        if (!multiple) AssetManager.get(assets[0].src)?.view?.onDblClick?.();
    }

    editor.on('asset:open', () => {
        const modal = editor.Modal;
        const modalBody = modal.getContentEl();
        const uploader = modalBody.querySelector('.gjs-am-file-uploader');
        const assetsHeader = modalBody.querySelector('.gjs-am-assets-header');
        const assetsBody = modalBody.querySelector('.gjs-am-assets-cont');
        const assetsFilter = modalBody.querySelector('.gjs-am-assets-filter');
        if (!!!assetsFilter) {
            const filter = $(`
                <div class="input-group mb-3 gjs-am-assets-filter">
                    <input type="text" class="form-control" placeholder="搜尋檔案名稱" aria-label="搜尋檔案名稱" aria-describedby="button-addon2">
                    <button class="btn btn-outline-secondary" type="button" id="button-addon2">
                        <span class="material-symbols-outlined">search</span>
                    </button>
                </div>
            `);
            filter.find(".btn").on("click", () => {
                const search = filter.children('[type="text"]').val();
                if (search == "") $(".gjs-am-asset-image").removeClass("d-none");
                else {
                    $(".gjs-am-asset-image").each(function () {
                        const $image = $(this);
                        const imageName = $image.find(".gjs-am-name").text();
                        if (imageName.indexOf(search) < 0) $image.addClass("d-none");
                        else $image.removeClass("d-none");
                    });
                }
            });
            assetsHeader.style.display = 'none'
            assetsBody.insertBefore(filter[0], assetsHeader);
            const picker = $('<button type="button" class="btn btn-primary w-100 mb-3 gjs-am-site-assets"></button>');
            picker.on("click", pickSiteAssets);
            assetsBody.insertBefore(picker[0], filter[0]);
            // 套件按「×」會先移出清單；改由我們確認能刪除後才移出。
            assetsBody.addEventListener('click', event => {
                const card = event.target.closest('[data-toggle="asset-remove"]')?.closest('.gjs-am-asset');
                const asset = card && AssetManager.getAll().find(item => item.view?.el === card);
                if (!asset) return;
                event.preventDefault();
                event.stopImmediatePropagation();
                requestAssetRemoval(asset);
            }, true);
        }
        modalBody.querySelector('.gjs-am-site-assets').textContent = `選擇站內其他${assetPickerMode().label}`;
        AssetManager.onSelect((result) => {
            if (!$gjs_select || !$gjs_select.is("image")) return;

            const name = result.attributes.name || "";
            const extensionIndex = name.lastIndexOf(".");
            $gjs_select.addAttributes({
                alt: extensionIndex > 0 ? name.substring(0, extensionIndex) : name
            });
        });
    });

    // 伺服器只看得到已儲存的內容，尚未儲存的畫面要在這裡檢查。
    function isAssetInCanvas(asset) {
        const canvas = `${editor.getHtml() || ""}${editor.getCss() || ""}`;
        return ['src', 'fullSrc', 'mediumSrc', 'thumbnailSrc'].some(key => asset.get(key) && canvas.includes(asset.get(key)));
    }

    // 圖片編輯每次儲存都會產生新圖片，記下被換掉的版本，頁面存檔後詢問是否移除。
    // 同時記在瀏覽器：沒有存檔就離開，或只存草稿、之後才發布時，下次開啟同一筆資料仍會詢問。
    // 電子報寄出後收件人仍會讀取舊圖，不列入。
    const replacedImagesMaxAge = 30 * 24 * 60 * 60 * 1000;

    // 代號對應圖片路徑與時間；每次開啟資料只從瀏覽器讀取一次。
    function getReplacedImages(session) {
        if (session.replacedImages) return session.replacedImages;
        const id = Number($(settings.container || "#gjs").data("id") || 0);
        let saved = [];
        if (id > 0) {
            session.replacedImagesKey = `coker-replaced-images:${location.pathname.toLowerCase()}:${id}`;
            try { saved = JSON.parse(localStorage.getItem(session.replacedImagesKey) || "[]"); }
            catch (_) { saved = []; }
        }
        return session.replacedImages = new Map((Array.isArray(saved) ? saved : [])
            .filter(item => item?.guid && item.src && Date.now() - item.time < replacedImagesMaxAge)
            .map(item => [item.guid, item]));
    }

    function storeReplacedImages(session) {
        if (!session.replacedImagesKey) return;
        const items = [...session.replacedImages.values()].slice(-200);
        try {
            if (items.length) localStorage.setItem(session.replacedImagesKey, JSON.stringify(items));
            else localStorage.removeItem(session.replacedImagesKey);
        } catch (_) { /* 瀏覽器不允許儲存時，只在這次開啟期間詢問。 */ }
    }

    function findAssetByGuid(guid) {
        return AssetManager.getAll().find(item => item.get('guid') === guid);
    }

    function isReplacedImageInCanvas(item) {
        const asset = findAssetByGuid(item.guid);
        return asset ? isAssetInCanvas(asset) : `${editor.getHtml() || ""}${editor.getCss() || ""}`.includes(item.src);
    }

    editor.on('coker:image-editor:image-replaced', ({ from, to }) => {
        if (settings.enableNewsletter) return;
        const session = editor.cokerAssetSession || (editor.cokerAssetSession = {});
        const replaced = getReplacedImages(session);
        [from, to].forEach(src => {
            const path = co.Grapes.pathOf(src);
            const asset = AssetManager.getAll().find(item => item.get('guid') && co.Grapes.pathOf(item.get('src')) === path);
            if (asset) replaced.set(asset.get('guid'), { guid: asset.get('guid'), src: asset.get('src'), name: asset.get('name') || '', time: Date.now() });
        });
        storeReplacedImages(session);
    });

    editor.cokerReplacedImages = {
        // 已儲存的內容、其他頁面與目前畫面都沒有使用的舊版本。
        findUnused: async function (includeKept = false) {
            const session = editor.cokerAssetSession;
            if (!session || settings.enableNewsletter) return [];
            const keys = [...getReplacedImages(session).values()]
                .filter(item => (includeKept || !item.kept) && !isReplacedImageInCanvas(item)).map(item => item.guid);
            if (!keys.length) return [];
            const result = await co.File.UnusedImages(keys);
            return result?.success && editor.cokerAssetSession === session ? result.object || [] : [];
        },
        // 選擇保留後不再詢問同一批圖片，但仍留在本頁圖片清單供挑選。
        keep: function (keys) {
            const session = editor.cokerAssetSession;
            if (!session?.replacedImages) return;
            keys.forEach(key => {
                const item = session.replacedImages.get(key);
                if (item) item.kept = true;
            });
            storeReplacedImages(session);
        },
        recycle: async function (keys) {
            const session = editor.cokerAssetSession;
            const items = keys.map(key => session?.replacedImages?.get(key)).filter(item => item && !isReplacedImageInCanvas(item));
            if (!items.length) return 0;
            const result = await co.File.UnusedImages(items.map(item => item.guid), true);
            if (!result?.success) throw new Error(result?.error || '');
            items.forEach(item => session.replacedImages.delete(item.guid));
            storeReplacedImages(session);
            // 等待期間已換到另一筆資料時，圖片清單不是同一份，不再處理。
            if (editor.cokerAssetSession !== session) return Number(result.object) || 0;
            items.forEach(item => {
                const asset = findAssetByGuid(item.guid);
                if (!asset) return;
                AssetManager.remove(asset);
            });
            return Number(result.object) || 0;
        }
    };

    async function offerReplacedImageCleanup(title) {
        let keys = [];
        try { keys = await editor.cokerReplacedImages.findUnused(); }
        catch (_) { console.warn('無法確認編輯圖片時留下的舊版本，已保留圖片。'); }
        await askReplacedImageCleanup(keys, title, `有 ${keys.length} 張舊圖片已不再使用，是否移到回收桶？`);
    }

    // 上次編輯後沒有用到的圖片：放回本頁圖片清單，並詢問是否移除。
    editor.on('coker:page-assets:ready', async function () {
        const session = editor.cokerAssetSession;
        let keys = [];
        try { keys = await editor.cokerReplacedImages.findUnused(true); }
        catch (_) { console.warn('無法確認上次編輯留下的圖片，已保留圖片。'); }
        if (!keys.length || editor.cokerAssetSession !== session) return;

        const items = keys.map(key => session.replacedImages.get(key)).filter(Boolean);
        AssetManager.add(items.filter(item => !findAssetByGuid(item.guid)).map(item => ({
            type: 'image', src: item.src, guid: item.guid, name: item.name || co.Grapes.pathOf(item.src).split('/').pop()
        })));
        const pending = items.filter(item => !item.kept).map(item => item.guid);
        await askReplacedImageCleanup(pending, '上次編輯的圖片', `有 ${pending.length} 張沒有用到，是否移到回收桶？`);
    });

    async function askReplacedImageCleanup(keys, title, question) {
        if (!keys.length) return;
        const session = editor.cokerAssetSession;
        const preview = $('<div class="d-flex flex-wrap justify-content-center gap-2 mt-3"></div>');
        keys.slice(0, 6).forEach(key => {
            const item = session.replacedImages.get(key);
            if (item) $('<img alt="" style="width:80px;height:80px;object-fit:contain">').attr('src', item.src).appendTo(preview);
        });
        const confirmed = await co.sweet.confirmAsync(title, question + preview.prop('outerHTML'), '移到回收桶', '保留圖片');
        if (editor.cokerAssetSession !== session) return;
        if (!confirmed) {
            editor.cokerReplacedImages.keep(keys);
            return;
        }
        try {
            const count = await editor.cokerReplacedImages.recycle(keys);
            co.sweet.success(count > 0 ? `已將 ${count} 張舊圖片移到回收桶` : '圖片仍在使用，已全部保留');
        } catch (_) {
            co.sweet.warn('內容已儲存', '舊圖片清理未完成，請稍後到檔案管理確認。');
        }
    }

    function showSaved(result, title) {
        if (result?.handledFeedback === true) return;
        co.sweet.success(title);
        offerReplacedImageCleanup(title);
    }

    // 清單按「×」代表刪除檔案：刪除成功才移出清單，使用中或未刪除時留在清單。
    async function requestAssetRemoval(asset) {
        const src = asset.get('src') || '';
        const guid = asset.get('guid');
        const isImage = asset.get('type') === 'image';
        const inUse = `${isImage ? '圖片' : '檔案'}使用中，無法刪除`;
        if (isAssetInCanvas(asset)) {
            co.sweet.warn(inUse, '');
            return;
        }
        // 沒有代號的檔案只有站內圖片能確認使用處；電子報寄出後收件人仍會讀取。這些只移出清單。
        if (!guid && (settings.enableNewsletter || !isImage || !/\/upload\//i.test(src))) {
            AssetManager.remove(asset);
            return;
        }
        if (asset.cokerRemoving) return;
        asset.cokerRemoving = true;
        try {
            if (guid) {
                const result = await co.File.Delete(guid);
                if (!result?.success) {
                    co.sweet.error('檔案未刪除', $('<div>').text(result?.error || '刪除失敗，請稍後再試。').html(), null, false);
                    return;
                }
            } else {
                // 從媒體庫選入或由內容列出的圖片可能屬於其他地方，沒有任何使用處時才詢問。
                const result = await co.File.UnusedImages([], false, [src]);
                if (!result?.success) throw new Error(result?.error || '');
                if (!result.object?.length) {
                    co.sweet.warn(inUse, '其他頁面或已儲存的內容可能還在使用。');
                    return;
                }
                if (!await co.sweet.confirmAsync('是否移到回收桶？', '這張圖片目前沒有使用。', '移到回收桶', '保留圖片')) return;
                const recycled = await co.File.UnusedImages(result.object, true);
                if (!recycled?.success) throw new Error(recycled?.error || '');
                if (!(Number(recycled.object) > 0)) {
                    co.sweet.warn(inUse, '');
                    return;
                }
                co.sweet.success('已移到回收桶');
            }
            AssetManager.remove(asset);
        } catch (_) {
            co.sweet.error('檔案未刪除', '刪除失敗，請稍後再試。', null, false);
        } finally {
            asset.cokerRemoving = false;
        }
    }

    //元件參數設定
    /***********************************************************************
     * 注意事項
     * 元件名稱需為小寫，否則欄位會無法對應
     * ********************************************************************* */
    /*元件浮動控制項*/
    const commands = editor.Commands;
    commands.add('tlb-settime', editor => {
        myModal.show();
    });

    editor.on('component:selected', (component) => {
        const el = component.getEl();
        //console.log("component:selected")
        // whenever a component is selected in the editor

        // set your command and icon here
        const commandToAdd = 'tlb-settime';
        const commandIcon = 'fa fa-star';

        // get the selected componnet and its default toolbar
        const selectedComponent = editor.getSelected();
        $gjs_select = editor.getSelected();
        const defaultToolbar = selectedComponent.get('toolbar');

        // check if this command already exists on this component toolbar
        const commandExists = defaultToolbar.some(item => item.command === commandToAdd);

        // if it doesn't already exist, add it
        if (!commandExists) {
            selectedComponent.set({
                toolbar: [...defaultToolbar, { attributes: { class: commandIcon }, command: commandToAdd }]
            });
        }
        //Double click event for component
        if (!el) return;
        if (el.__hasDblclickHandler) return;
        el.__hasDblclickHandler = true;

        el.addEventListener('dblclick', () => {
            handleComponentDblclick(editor, component);
        });
    });

    editor.DomComponents.addType('image', {
        isComponent: el => el.tagName == 'IMG',
        model: {
            defaults: {
                traits: [
                    { name: 'alt', type: 'text', label: '圖片名稱(Alt)', placeholder: '請輸入圖片名稱' }
                ]
            },
            init() { }
        }
    });

    editor.DomComponents.addType('計時器', {
        isComponent: el => el.classList?.contains('flipdown') && el.hasAttribute('data-timer'),
        model: {
            defaults: {
                tagName: 'div',
                classes: ['flipdown'],
                attributes: {
                    'data-timer': '2026-01-01T00:00:00',
                    'data-theme': 'dark'
                },
                traits: [
                    {
                        name: 'data-timer',
                        type: 'datetime-local',
                        label: '倒數結束時間'
                    },
                    {
                        name: 'data-theme',
                        type: 'select',
                        label: '主題',
                        options: [
                            { id: 'dark', name: '深色 (dark)' },
                            { id: 'light', name: '亮色 (light)' }
                        ]
                    }
                ],
                script: function () {
                    if (typeof FlipTimer === 'function') {
                        FlipTimer();
                    }
                },
                content: '倒數計時器區塊'
            },
            init() {
                this.on('change:attributes:data-timer', this.reInitTimer);
                this.on('change:attributes:data-theme', this.reInitTimer);
            },
            reInitTimer() {
                const iframeWin = this.view?.canvas?.getFrameEl()?.contentWindow;
                if (iframeWin?.FlipTimer) {
                    iframeWin.FlipTimer();
                }
            }
        },
    });

    editor.TraitManager.addType('datetime-local', {
        createInput({ trait }) {
            const el = document.createElement('input');
            el.type = 'datetime-local';
            el.value = this.target.getAttributes()[trait.name] || '';
            el.addEventListener('change', () => {
                this.target.addAttributes({ [trait.name]: el.value });
            });
            return el;
        },
        onEvent({ elInput, component, event }) {
            component.addAttributes({ [this.model.get('name')]: elInput.value });
        }
    });

    // 「電子書」與「檔案下載」已移至 Vite 的 fileComponentPlugin。

    //名片
    editor.DomComponents.addType('名片介紹', {
        isComponent: el => el.classList?.contains('frame_type_2'),
        model: {
            defaults: {
                droppable: false,
                copyable: false
            },
            init() {

            }
        },
    });
    //名片介紹
    editor.DomComponents.addType('名片介紹', {
        isComponent: el => el.classList?.contains('frame_type_2'),
        model: {
            defaults: {
                droppable: false,
                copyable: false
            },
            init() {

            }
        },
    });
    //活動
    editor.DomComponents.addType('活動列表', {
        isComponent: el => el.classList?.contains('articletype'),
        model: {
            defaults: {
                droppable: false,
                copyable: false,
                traits: [
                    { name: 'data-daterange', type: 'date-range', label: '起訖日期' },
                    { name: 'data-location', type: 'text', label: '地點', placeholder: '請輸入地點' },
                    { name: 'data-addr', type: 'text', label: '地址', placeholder: '請輸入地址' },
                    { name: 'data-link', type: 'text', label: '連結', placeholder: '請輸入連結' },
                    { name: 'data-organizer', type: 'text', label: '主辦單位', placeholder: '請輸入主辦單位' },
                    { name: 'data-a-organizer', type: 'text', label: '協辦單位', placeholder: '請輸入協辦單位' },
                    { name: 'data-r-organizer', type: 'text', label: '執行單位', placeholder: '請輸入執行單位' },
                    { name: 'data-tel', type: 'text', label: '電話', placeholder: '請輸入電話' }
                ]
            },
            init() {
                const self = this;
                const setting = function () {
                    setTimeout(() => {
                        var content = $(".gjs-frame")[0].contentWindow.date_input_change;
                        if (typeof (content) == "undefined") setting();
                        else {
                            const html = content(self.getId());
                            self.components(html);
                        }
                    }, 200);
                }
                self.on(`change:attributes`, setting);
                setting();
            }
        }
    });
    //日期區間型態
    editor.TraitManager.addType("date-range", {

        createInput({ trait }) {
            const self = this;
            const el = document.createElement('div');
            el.innerHTML = `
              <div class="date-range-inputs">
                <input type="text" class="date-range" pattern="[1-9]\d{3}/\d{2}/\d{2} \d{2}:\d{2} ~ [1-9]\d{3}/\d{2}/\d{2} \d{2}:\d{2}" />
              </div>
            `;
            const $d = $(el).find(".date-range");
            const timeStr = self.model.getValue();
            co.Picker.Init($d);
            try {
                const array = timeStr.split(" ~ ");
                $d.data('daterangepicker').setStartDate(array[0]);
                $d.data('daterangepicker').setEndDate(array[1]);
            } catch {
                $d.data('daterangepicker').setStartDate(Date.now);
            }
            $d.on("change", function () {
                editor.getSelected().addAttributes({ "data-daterange": this.value })
            });
            return el;
        }
    });
    //子頁內容區
    editor.DomComponents.addType('子頁內容', {
        isComponent: el => el.classList?.contains('subpage_content'),
        model: {
            defaults: {
                droppable: false,
                editable: false,
                copyable: false,
            }
        },
    });

    // 麵包屑：畫布只存空殼，實際內容由前台伺服器端填入
    editor.DomComponents.addType('麵包屑', {
        isComponent: el => el.dataset?.cokerBlock === 'breadcrumb',
        model: {
            defaults: {
                name: '麵包屑',
                droppable: false,
                editable: false,
                copyable: false,
                traits: [
                    { name: 'id', type: 'text', label: 'ID', placeholder: '元件ID名稱' },
                ],
            }
        },
    });

    BlockManager.add('coker-breadcrumb', {
        label: '麵包屑',
        category: '系統元件',
        media: '<i class="material-symbols-outlined fa-5x">route</i>',
        content: '<div class="coker-breadcrumb-block" data-coker-block="breadcrumb" data-gjs-type="麵包屑"></div>',
    });

    var PopupDirectory = null;
    let directorySettingsClosed = null;
    editor.Commands.add('coker-settings-directory', {
        run(currentEditor, sender, { component, onClose, onOpened } = {}) {
            if (!component?.parent() || component.get('type') !== '目錄') return false;
            const command = component.getTrait('data-dirid')?.get('command');
            if (typeof command !== 'function') return false;
            currentEditor.select(component);
            directorySettingsClosed = onClose;
            try { command(currentEditor); onOpened?.(); return true; }
            catch (error) { directorySettingsClosed = null; throw error; }
        }
    });
    //目錄
    editor.DomComponents.addType('目錄', {
        isComponent: el => el.classList?.contains('menu_directory') || el.classList?.contains('catalog_frame') || el.classList?.contains('advertise_directory'),
        model: {
            defaults: {
                droppable: false,
                editable: false,
                copyable: false,
                traits: [
                    { name: 'id', type: 'text', label: 'ID', placeholder: '元件ID名稱' },
                    { name: 'data-diridname', type: 'text', label: '目錄名稱', placeholder: '尚未關聯目錄' },
                    { name: 'data-dirpath', type: 'text', label: '路徑', placeholder: '設定連結路徑' },
                    {
                        name: 'data-dirid', type: 'button',
                        text: "設置目錄",
                        command: editor => {
                            const component = editor.getSelected();
                            if (!component) return;
                            const attributes = component.getAttributes();
                            const supportsAll = component.getClasses().includes('catalog_frame');
                            const source = supportsAll && ['all-products', 'all-articles'].includes(attributes['data-content-source'])
                                ? attributes['data-content-source'] : 'directory';
                            const dirids = String(attributes['data-dirid'] || '').split(',')
                                .map(Number).filter(id => Number.isSafeInteger(id) && id > 0);

                            if (!PopupDirectory) {
                                PopupDirectory = $('#PopupDirectory').dxPopup('instance');
                                PopupDirectory.option('contentTemplate', $('#PopupDirectory-template'));
                                PopupDirectory.option('title', '設定目錄');
                            }
                            PopupDirectory.option('onShown', function () {
                                const content = $(PopupDirectory.content());
                                const gridElement = content.find('#DirectoryList2');
                                const previousGrid = DevExpress.ui.dxDataGrid.getInstance(gridElement[0]);
                                if (previousGrid) previousGrid.dispose();
                                gridElement.empty();
                                const confirmButton = content.find('.Sure').prop('disabled', true);
                                const summary = content.find('.directory-selection-summary');
                                const filters = content.find('.directory-type-filters input');
                                filters.prop('checked', true);
                                let active = true;
                                let rows = [];
                                let selectedKeys = [];
                                let syncing = false;
                                let ready = false;
                                let missingSelection = false;
                                let grid;
                                const rowByKey = new Map();
                                const selectedRows = () => selectedKeys.map(key => rowByKey.get(key)).filter(Boolean);
                                const canSelect = row => {
                                    if (selectedKeys.includes(row.Key)) return true;
                                    const selection = selectedRows();
                                    if (missingSelection) return false;
                                    if (!selection.length) return true;
                                    if (row.Source || selection.some(item => item.Source)) return false;
                                    return selection.every(item => item.Type === row.Type);
                                };
                                const updateSummary = () => {
                                    const selection = selectedRows();
                                    const visibleTypes = filters.filter(':checked').map(function () { return this.value; }).get();
                                    const hiddenCount = selection.filter(item => !visibleTypes.includes(item.Type)).length;
                                    const mixed = new Set(selection.map(item => item.Type)).size > 1;
                                    if (missingSelection) {
                                        summary.text('原選取目錄已不存在或無權限，請清除選取後重新選擇');
                                        return;
                                    }
                                    summary.text(selection.length
                                        ? (selection[0].Source ? '已選取：' + selection[0].Title :
                                            '已選取 ' + selection.length + ' 個目錄' + (mixed ? '（分類不同，請取消不需要的項目）' : '（' + selection[0].Type + '）')) +
                                            (hiddenCount ? '；其中 ' + hiddenCount + ' 項被分類篩選隱藏' : '')
                                        : '尚未選取');
                                };
                                const refreshSelection = () => {
                                    syncing = true;
                                    grid.option('selectedRowKeys', selectedKeys.slice());
                                    syncing = false;
                                    grid.repaint();
                                    updateSummary();
                                };
                                gridElement.dxDataGrid({
                                    keyExpr: 'Key', dataSource: [], remoteOperations: false,
                                    showBorders: true, columnHidingEnabled: false,
                                    selection: { mode: 'multiple', showCheckBoxesMode: 'always', allowSelectAll: false },
                                    paging: { pageSize: 10 },
                                    searchPanel: { visible: false },
                                    filterRow: { visible: true, applyFilter: 'auto' },
                                    columns: [
                                        { dataField: 'Title', caption: '標題', minWidth: 180 },
                                        { dataField: 'Type', caption: '分類', width: 90 },
                                        { dataField: 'Description', caption: '描述', minWidth: 180 }
                                    ],
                                    onEditorPreparing: function (e) {
                                        if (e.type === 'selection' && e.parentType === 'dataRow') {
                                            e.editorOptions.disabled = !ready || !canSelect(e.row.data);
                                        }
                                    },
                                    onRowPrepared: function (e) {
                                        if (e.rowType !== 'data') return;
                                        const disabled = !canSelect(e.data);
                                        $(e.rowElement).toggleClass('text-muted', disabled)
                                            .css('opacity', disabled ? 0.45 : '')
                                            .attr('aria-disabled', disabled ? 'true' : 'false');
                                    },
                                    onSelectionChanged: function (e) {
                                        if (syncing || !ready) return;
                                        selectedKeys = selectedKeys.filter(key => !(e.currentDeselectedRowKeys || []).includes(key));
                                        for (const key of e.currentSelectedRowKeys || []) {
                                            const row = rowByKey.get(key);
                                            if (row && canSelect(row)) selectedKeys.push(key);
                                        }
                                        selectedKeys = [...new Set(selectedKeys)];
                                        refreshSelection();
                                    }
                                });
                                grid = gridElement.dxDataGrid('instance');
                                content.find('.directory-search').val('').off('input.directorySearch')
                                    .on('input.directorySearch', function () {
                                        grid.searchByText(this.value);
                                    });
                                const applyFilters = () => {
                                    const types = filters.filter(':checked').map(function () { return this.value; }).get();
                                    const expression = [];
                                    types.forEach(type => {
                                        if (expression.length) expression.push('or');
                                        expression.push(['Type', '=', type]);
                                    });
                                    // Change only the component filter; retain search text, column filters and selected keys.
                                    grid.filter(expression.length ? expression : ['Key', '=', '__no_category__']);
                                    grid.pageIndex(0);
                                    updateSummary();
                                };
                                filters.off('change.directorySource').on('change.directorySource', applyFilters);
                                content.find('.directory-clear').off('click.directorySource').on('click.directorySource', function () {
                                    selectedKeys = [];
                                    missingSelection = false;
                                    refreshSelection();
                                });
                                content.find('.cancel').off('click.directorySource').on('click.directorySource', function () {
                                    PopupDirectory.hide();
                                });
                                PopupDirectory.option('onHidden', function () {
                                    active = false;
                                    const closed = directorySettingsClosed;
                                    directorySettingsClosed = null;
                                    closed?.();
                                });
                                confirmButton.off('click.directorySource').on('click.directorySource', function () {
                                    if (!active || !ready) return;
                                    if (missingSelection) {
                                        co.sweet.warn('提示', '原選取目錄已不存在或無權限，請清除選取後重新選擇');
                                        return;
                                    }
                                    const selection = selectedRows();
                                    if (!selection.length) {
                                        co.sweet.warn('提示', '請至少選擇一個項目');
                                        return;
                                    }
                                    if (new Set(selection.map(item => item.Type)).size !== 1 ||
                                        (selection.some(item => item.Source) && selection.length !== 1)) {
                                        co.sweet.warn('提示', '請選擇同一分類的目錄，或單獨選擇所有商品／所有文章');
                                        return;
                                    }
                                    const selectedSource = selection[0].Source || 'directory';
                                    component.addAttributes({
                                        'data-content-source': selectedSource,
                                        'data-dirid': selectedSource === 'directory' ? selection.map(item => item.Id).join(',') : '',
                                        'data-diridname': selection.map(item => item.Title).join(',')
                                    });
                                    PopupDirectory.hide();
                                });
                                // Fetch only directory metadata through the existing authenticated, site-scoped API.
                                // Local paging keeps the two source choices and cross-page selection in the same list.
                                summary.text('載入目錄中…');
                                $.getJSON('/api/Directory/GetAllList', { includeAdvertise: true }).done(function (result) {
                                    if (!active) return;
                                    if (!result || !Array.isArray(result.data)) {
                                        summary.text('目錄資料格式不正確，請關閉後重試');
                                        return;
                                    }
                                    rows = result.data.map(item => ({ ...item, Key: String(item.Id) }));
                                    content.find('.directory-ad-filter').toggle(rows.some(item => item.Type === '廣告'));
                                    if (supportsAll) rows.unshift(
                                        { Key: 'all-products', Source: 'all-products', Title: '所有商品', Type: '商品', Description: '本站所有符合公開條件的商品' },
                                        { Key: 'all-articles', Source: 'all-articles', Title: '所有文章', Type: '文章', Description: '本站所有符合公開條件的文章' }
                                    );
                                    rows.forEach(row => rowByKey.set(row.Key, row));
                                    selectedKeys = source !== 'directory' ? [source] : dirids.map(String);
                                    if (selectedKeys.some(key => !rowByKey.has(key))) {
                                        missingSelection = true;
                                        selectedKeys = selectedKeys.filter(key => rowByKey.has(key));
                                    }
                                    syncing = true;
                                    grid.option('dataSource', rows);
                                    grid.option('selectedRowKeys', selectedKeys);
                                    syncing = false;
                                    ready = true;
                                    grid.repaint();
                                    updateSummary();
                                    confirmButton.prop('disabled', false);
                                }).fail(function () {
                                    if (active) summary.text('目錄載入失敗，請關閉後重試');
                                });
                            });
                            PopupDirectory.show();
                        }
                    },
                    { name: 'data-shownum', type: 'text', label: '單頁筆數', placeholder: '一個分頁要抓幾筆資料' },
                    { name: 'data-maxlen', type: 'text', label: '最大筆數', placeholder: '該目錄僅抓幾筆資料' },
                    { name: 'data-hasbuybtn', type: 'checkbox', label: '購物按鈕(僅作用於商品目錄)', valueTrue: "true", valueFalse: "false" }
                ],
            },
            init() {
                var self = this;
                self.on(`change:attributes:data-shownum`, component => {
                    setTimeout(() => {
                        const fWindow = $(".gjs-frame")[0].contentWindow;
                        let attr = component.getAttributes();
                        fWindow.$(`#${component.getId()}`).data({
                            "prevdirid": attr["data-prevdirid"],
                            "shownum": attr["data-shownum"],
                            "hasbuybtn": attr["data-hasbuybtn"]
                        });
                        fWindow.DirectoryGetDataInit();
                    }, 200);
                });
                self.on(`change:attributes:data-maxlen`, component => {
                    setTimeout(() => {
                        const fWindow = $(".gjs-frame")[0].contentWindow;
                        let attr = component.getAttributes();
                        fWindow.$(`#${component.getId()}`).data({
                            "prevdirid": attr["data-prevdirid"],
                            "maxlen": attr["data-maxlen"],
                            "hasbuybtn": attr["data-hasbuybtn"]
                        });
                        fWindow.DirectoryGetDataInit();
                    }, 200);
                });
                self.on(`change:attributes:data-dirid change:attributes:data-content-source`, component => {
                    setTimeout(() => {
                        const fWindow = $(".gjs-frame")[0].contentWindow;
                        let attr = component.getAttributes();
                        if (typeof (attr["data-dirid"]) != "undefined") {
                            fWindow.$(`#${component.getId()}`).data({
                                "dirid": attr["data-dirid"].toString(),
                            });
                            fWindow.DirectoryGetDataInit();
                        }
                    }, 200);
                });
                self.on(`change:attributes:data-hasbuybtn`, component => {
                    setTimeout(() => {
                        const fWindow = $(".gjs-frame")[0].contentWindow;
                        let attr = component.getAttributes();
                        fWindow.$(`#${component.getId()}`).data({
                            "prevdirid": attr["data-prevdirid"],
                            "maxlen": attr["data-maxlen"],
                            "hasbuybtn": attr["data-hasbuybtn"]
                        });
                        fWindow.DirectoryGetDataInit();
                    }, 200);
                });
            }
        },
    });
    //目錄切換控制
    editor.DomComponents.addType('格列切換控制', {
        isComponent: el => el.classList?.contains('switch_control'),
        model: {
            defaults: {
                droppable: false,
                copyable: false,
                traits: [
                    {
                        type: 'checkbox',
                        label: '文字',
                        name: 'btn_text',
                        valueTrue: "1",
                        valueFalse: "0"
                    }, {
                        type: 'checkbox',
                        label: '圖片',
                        name: 'btn_grid',
                        valueTrue: "1",
                        valueFalse: "0"
                    }, {
                        type: 'checkbox',
                        label: '圖文',
                        name: 'btn_list',
                        valueTrue: "1",
                        valueFalse: "0"
                    }
                ]
            },
            init() {

                var self = this;

                var list = ["btn_text", "btn_grid", "btn_list"];
                for (var i = 0; i < list.length; i++) {
                    const myClass = list[i];

                    self.on(`change:attributes:${myClass}`, () => {
                        self.components().models.forEach(function (item) {
                            if (item.getClasses().indexOf(myClass) >= 0) {

                                if (item.getClasses().indexOf('d-none') >= 0) {
                                    item.removeClass("d-none");
                                    setTimeout(() => {
                                        var content = $(".gjs-frame")[0].contentWindow.namecontrol;
                                        content(self.getId());
                                    }, 200);
                                }
                                else {
                                    item.addClass("d-none");
                                    setTimeout(() => {
                                        var content = $(".gjs-frame")[0].contentWindow.namecontrol;
                                        content(self.getId());
                                    }, 200);
                                }
                            }
                        });

                    });
                }
            }
        },
    });
    const textType = editor.DomComponents.getType("text");
    //文字
    editor.DomComponents.addType('span', {
        // Define the Model
        model: textType.model.extend({},
            {
                isComponent(el) {
                    if (el.tagName === 'SPAN') {
                        return {
                            type: 'span',
                            tagName: el.tagName.toLowerCase(),
                            editable: true
                        };
                    }
                }
            }),
        view: textType.view
    });
    //BGCanvas 動畫
    editor.DomComponents.addType('動畫背景', {
        isComponent: el => el.classList?.contains('.BGCanvas'),
        model: {
            defaults: {
                droppable: false,
                copyable: false
            },
            init() {
                const self = this;
                const ccid = self.ccid;
                const c = $(".gjs-frame")[0].contentWindow.$;

                window.setTimeout(function () {
                    console.log("in");
                    c(`#${ccid}`).BGCanvas();
                }, 200)
            }
        },
    });
    //關閉所有元件分類夾，僅開啟一個
    var blockControl = function () {
        $(categories.models).each(function (index, category) {
            category.set('open', index == 0).on('change:open', function (opened) {
                opened.get('open') && categories.each(category => {
                    if (category !== opened) {
                        category.set('open', false)
                    }
                })
            });
        });
    }
    //檢驗元件是否已載入，若載入成功則設定關閉控制
    editor.on('load', () => {
        blockControl();
    })

    const addBlockMetadata = function (html, name) {
        const template = document.createElement('template');
        template.innerHTML = html;

        const rootElement = template.content.firstElementChild;
        if (!rootElement) {
            return html;
        }

        const blockName = String(name || "");
        rootElement.setAttribute('data-block-name', blockName);
        rootElement.setAttribute('data-gjs-name', blockName);

        return template.innerHTML;
    };

    //載入儲存的元件
    settings.getComponer().done(function (result) {
        $(result).each(function () {
            const html = co.Data.HtmlDecode(this.html);
            const htmlWithAttr = addBlockMetadata(html, this.title);
            const elementHtmlCss = `${htmlWithAttr}<style>${this.css}</style>`;
            let blockId = 'customBlockTemplate_' + this.id;
            let iconText = (this.icon || "").replace("material-symbols-outlined", "").trim();
            let media = "";
            if (this.img) {
                const image = document.createElement("img");
                image.src = this.img;
                image.alt = this.title || "";
                image.loading = "lazy";
                image.style.cssText = "display:block;width:48px;height:48px;margin:auto;object-fit:cover;border-radius:4px;";
                media = image.outerHTML;
            } else if (/^fa/.test(this.icon)) {
                media = `<i class="${this.icon} fa-5x"></i>`;
            } else if (/material-symbols-outlined/.test(this.icon)) {
                media = `<i class="material-symbols-outlined fa-5x">${iconText}</i>`;
            }
            appendBlock(blockId, {
                category: this.typeName,
                attributes: { custom_block_template: true },
                label: `${this.title}`,
                media: media,
                content: elementHtmlCss,
                purposeCodes: this.purposeCodes || [],
            });
        });
    });

    //產生元件
    const getCssRules = (selected, myRule, top) => {
        const id = selected.getId();
        const itemClass = selected.getClasses();
        const tagName = selected.get('tagName');
        const cssComposer = editor.CssComposer;
        const rules = cssComposer.getAll();
        const relatedIdRules = rules.filter(rule => {
            const ruleStr = rule.toCSS();
            const hasIdOrTagName =
                (itemClass.some(cls => ruleStr.includes(`.${cls}`)) && top.map(e => ruleStr.includes(e))) ||
                ruleStr.includes(`#${id}`) ||
                (ruleStr.includes(tagName) && top.map(e => ruleStr.includes(e)));
            return hasIdOrTagName;
        });
        co.Array.merge(myRule, relatedIdRules);
    }

    const findComponentStyles = function (selected, myRule, top) {
        if (selected) {
            const childModel = selected.components().models
            if (typeof (top) == "undefined") top = [];
            if (childModel) {
                top.push(...selected.get('tagName'));
                for (const model of childModel) {
                    findComponentStyles(model, myRule, top)
                }
            }
            getCssRules(selected, myRule, top);
        }
    }
    const createBlockTemplate = function (selected, name_blockId) {
        const blockId = name_blockId.blockId;
        const name = name_blockId.name;
        const relatedRules = [];
        let elementHTML = $(selected.toHTML()).removeClass("gjs-selected")[0].outerHTML;
        let first_partHtml = elementHTML.substring(0, elementHTML.indexOf(' '));
        let second_partHtml = elementHTML.substring(elementHTML.indexOf(' ') + 1);
        first_partHtml += ` custom_block_template=true block_id="${blockId}" `;
        let finalHtml = first_partHtml + second_partHtml;
        let icon = $('#NewBlockicon').val();
        findComponentStyles(selected, relatedRules);
        let blockCss = "";
        relatedRules.forEach(rule => {
            blockCss += rule.toCSS();
        });
        const css = `<style>${blockCss}</style>`;
        const elementHtmlCss = addBlockMetadata(finalHtml, name) + css;
        const category = $('#ComponerTypeList>option:selected').text();
        const object = {
            id: name_blockId.id,
            Title: name,
            icon: icon,
            type: $('#ComponerTypeList>option:selected').val(),
            Html: $('<div/>').text(finalHtml).html(),
            css: blockCss,
            disp_opt: true
        }
        co.HtmlContent.AddUp(object).done(function (result) {
            if (result.success) {
                let iconText = "";
                if (/material-symbols-outlined/.test(icon)) iconText = icon.replace("material-symbols-outlined", "").trim();
                appendBlock(blockId, {
                    category: category,
                    attributes: { custom_block_template: true },
                    label: `${name}`,
                    media: `<i class="${icon} fa-5x">${iconText}</i>`,
                    content: elementHtmlCss,
                })
            } else co.sweet.error(result.error);
        });

    }
    let actionBlockId = null;
    const ContextMenu = function (options) {
        // 唯一实例
        let instance;

        // 创建实例方法
        function createMenu() {
            // todo
            const ul = document.createElement("ul");
            ul.classList.add("custom-context-menu");
            const { menus } = options;
            if (menus && menus.length > 0) {
                for (let menu of menus) {
                    const li = document.createElement("li");
                    li.textContent = menu.name;
                    li.onclick = menu.onClick;
                    ul.appendChild(li);
                }
            }
            const body = document.querySelector("body");
            body.appendChild(ul);
            return ul;
        }

        return {
            // 获取实例的唯一方式
            getInstance: function () {
                if (!instance) {
                    instance = createMenu();
                }
                return instance;
            },
        };
    };
    const menuSinglton = ContextMenu({
        menus: [
            {
                name: "加入至頁面",
                onClick: function (e) {
                    const block = BlockManager.get(actionBlockId);
                    editor.addComponents(block.attributes.content);
                },
            },
            {
                name: "刪除元件",
                onClick: function (e) {
                    removeBlock();
                },
            }
        ],
    });
    function showMenu(e) {
        const menus = menuSinglton.getInstance();
        menus.style.top = `${e.clientY}px`;
        menus.style.left = `${e.clientX}px`;
        menus.style.display = "block";
    }
    function hideMenu(e) {
        const menus = menuSinglton.getInstance();
        menus.style.display = "none";
    }
    function removeBlock() {
        const l = actionBlockId.split("_");
        const id = l[l.length - 1];
        co.HtmlContent.Delete(id).done(function (result) {
            if (result.success) {
                BlockManager.remove(actionBlockId);
                co.sweet.success("成功", null, true);
            } else co.sweet.error(result.error);
        });
    }

    document.addEventListener("click", hideMenu);
    const appendBlock = function (id, obj) {
        const blockId = `customBlockTemplate_${id}`;
        var mySetting = {
            type: "default",
            render: ({ model, el }) => {
                el.addEventListener('dblclick', () => {
                    co.sweet.confirm('即將刪除', co.sweet.TitleHilight(`是否要確認將{0}刪除?`, obj.label), '確認', "取消", function () {
                        actionBlockId = blockId;
                        removeBlock();
                    });
                }), el.addEventListener('contextmenu', (e) => {
                    e.preventDefault();
                    actionBlockId = blockId;
                    showMenu(e);
                })
            }
        }
        $.extend(true, mySetting, obj);
        BlockManager.add(blockId, mySetting);
    }
    const createBlockTemplateConfirmation = function () {
        const selected = editor.getSelected();
        const self = this;
        let name = $("#NewBlockName").val() || "新增";

        co.HtmlContent.AddUp({
            Title: name,
            Type: $('#ComponerTypeList>option:selected').val()
        }).done(function (result) {
            if (result.success) {
                let blockId = 'customBlockTemplate_' + result.message.split(' ').join('_')
                let name_blockId = {
                    'id': result.message,
                    'name': name,
                    'blockId': blockId
                }
                createBlockTemplate(selected, name_blockId);
                document.getElementById("ComFrm").reset();
            } else co.sweet.error(result.error);
        });
    }
    $(`<div id="setComponents" class="modal" tabindex="-1">
      <div class="modal-dialog">
        <div class="modal-content">
          <div class="modal-header">
            <h5 class="modal-title">Modal title</h5>
            <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>
          </div>
          <div class="modal-body">
            <form id="ComFrm" class="form-horizontal needs-validation" novalidate>
                <div class="form-floating mb-3 input-group">
                    <input type="hidden" name="icon">
                    <input type="text" class="form-control" id="NewBlockName" placeholder="請輸入新元件的名稱">
                    <label for="floatingInput">元件名稱</label>
                    <div class="input-group-append">
                        <button type="button" id="NewBlockicon" class="btn btn-outline-secondary"></button>
                    </div>
                </div>
                <div class="d-none">
                    <select name="ComponerTypeList" id="ComponerTypeList" class="form-select item-menu" aria-label="類別">
                        <option value="" disabled="disabled">類別</option>
                    </select>
                    <div class="invalid-feedback">類別必填</div>
                </div>
            </form>
          </div>
          <div class="modal-footer">
            <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">Close</button>
            <button type="button" class="btn btn-primary btn-save">Save changes</button>
          </div>
        </div>
      </div>
    </div>`).appendTo("body");
    const myModal = new bootstrap.Modal('#setComponents');
    const iconPicker = $('#NewBlockicon').iconpicker(settings.iconPickerOpt);
    co.HtmlContent.GetTypeList().done(function (result) {
        if (result.success) {
            var $s = $("#ComponerTypeList");
            $(result.type).each(function () {
                $s.append(`<option value="${this.value}">${this.key}</option>`);
            });
            if (result.type.length > 1) $s.parents(".d-none").removeClass("d-none");
        }
    });
    $('#setComponents').find(".btn-save").on("click", function () {
        createBlockTemplateConfirmation();
        myModal.hide();
        co.sweet.success("加入我的最愛");
    });
    iconPicker.on('change', function (e) {
        $('#NewBlockicon').val(e.icon);
    });


    // 頁面用到「我的表格」時，先一起儲存或發布表格，再儲存頁面。
    let isSavingTables = false;
    const withSharedTables = function (publish, next) {
        const tables = editor.cokerSharedTables;
        if (!tables || !tables.hasAny()) {
            next();
            return;
        }
        if (isSavingTables) return;

        const title = publish ? "發布中" : "儲存中";
        isSavingTables = true;
        tables.save({
            publish: publish,
            onProgress: function (step) {
                if (step) co.sweet.progress(title, step);
                else co.sweet.closeLoading();
            }
        }).then(function (canContinue) {
            if (!canContinue) return;
            co.sweet.progress(title, publish ? "發布頁面內容" : "儲存頁面內容");
            // 儲存頁面的程式沒有顯示結果時，等待視窗不能留在畫面上。
            next().done(function (result) {
                if (result?.handledFeedback === true) co.sweet.closeLoading();
            }).fail(function () {
                if (Swal.isLoading()) co.sweet.error(publish ? "頁面沒有發布" : "頁面沒有儲存", "請稍後再試一次");
            });
        }).catch(function (error) {
            co.sweet.error("表格沒有儲存", error && error.message ? error.message : "請再試一次");
        }).finally(function () {
            isSavingTables = false;
        });
    };

    // 讓「我的表格」認出目前編輯的頁面。
    editor.cokerCanvasPage = function () {
        return {
            source: settings.restoreHistory ? settings.restoreHistory.source : "",
            id: getCanvasHistoryId()
        };
    };

    //畫布內容儲存及發布
    const addSaveButton = function () {
        if (settings.save == null) return;
        if (panelManager.getButton('options', 'panelSave')) return;

        panelManager.addButton('options', {
            id: 'panelSave',
            className: 'someClass',
            label: '<i title="儲存" class="fa fa-download"></i>',
            command: function (editor) {
                if (typeof settings.canSave === "function" && settings.canSave() !== true) {
                    if (typeof settings.readonlyMessage === "function") settings.readonlyMessage();
                    return;
                }

                withSharedTables(false, function () {
                    return settings.save(editor.getHtml(), editor.getCss()).done(function (result) {
                        showSaved(result, "已儲存草稿");
                    });
                });
            },
            attributes: { title: 'save' },
            active: false,
        });
    };

    const addImportButton = function () {
        if (settings.import == null) return;
        if (panelManager.getButton('options', 'panelImport')) return;

        panelManager.addButton('options', {
            id: 'panelImport',
            className: 'someClass',
            label: '<i title="發布" class="fa fa-cloud-arrow-up"></i>',
            command: function (editor) {
                if (typeof settings.canSave === "function" && settings.canSave() !== true) {
                    if (typeof settings.readonlyMessage === "function") settings.readonlyMessage();
                    return;
                }

                withSharedTables(true, function () {
                    let t = editor.getHtml();
                    const $html = $("<div>").append(t);
                    t = `<body>${$html.html()}</body>`;

                    return settings.import(t, editor.getCss()).done(function (result) {
                        showSaved(result, "已儲存並發布");
                    });
                });
            },
            attributes: { title: 'import' },
            active: false,
        });
    };

    const getCanvasHistoryId = function () {
        if (typeof settings.getPageId === "function") {
            return Number(settings.getPageId() || 0);
        }

        return Number($(settings.container || "#gjs").data("id") || 0);
    };

    const formatHistoryDate = function (value, includeTime) {
        if (!value) return "";

        const date = new Date(value);
        if (Number.isNaN(date.getTime())) return String(value);

        const pad = function (number) {
            return String(number).padStart(2, "0");
        };
        const dateText = `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;

        return includeTime
            ? `${dateText} ${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
            : dateText;
    };

    const decodeCanvasHistoryHtml = function (html) {
        const value = String(html || "");

        // AuditLog 內大多是經後端 HtmlEncode 後的內容；避免對已是原始 HTML 的舊紀錄
        // 再跑 HtmlDecode，否則瀏覽器會把標籤當成節點並只留下文字。
        if (/&(?:amp;)*(?:lt|#0*60|#x0*3c);/i.test(value) &&
            co.Data && typeof co.Data.HtmlDecode === "function") {
            return co.Data.HtmlDecode(value);
        }

        return value;
    };

    const requestCanvasHistory = function (url, data) {
        return $.ajax({
            url: url,
            type: "GET",
            contentType: "application/json; charset=utf-8",
            headers: co.Data.Header,
            data: data,
            dataType: "json"
        });
    };

    const showCanvasHistory = function (currentEditor) {
        const historySettings = settings.restoreHistory;
        const pageId = getCanvasHistoryId();

        if (!historySettings || historySettings.enabled === false || !historySettings.source) return;
        if (!pageId) {
            co.sweet.error("錯誤", "找不到目前畫布資料", null, true);
            return;
        }

        const $content = $(`
            <div class="coker-canvas-history px-2 pb-2">
                <div class="row g-2 align-items-end mb-3">
                    <div class="col-sm-5">
                        <label class="form-label mb-1 text-white">開始日期</label>
                        <input type="date" class="form-control" data-role="start-date">
                    </div>
                    <div class="col-sm-5">
                        <label class="form-label mb-1 text-white">結束日期</label>
                        <input type="date" class="form-control" data-role="end-date">
                    </div>
                    <div class="col-sm-2 d-grid">
                        <button type="button" class="btn btn-primary" data-role="search">搜尋</button>
                    </div>
                </div>
                <div class="small text-white mb-2" data-role="history-hint">
                    今天列出最近 20 筆，之前每天列最後一筆。
                </div>
                <div class="alert alert-light border py-2 d-none" data-role="message"></div>
                <div class="table-responsive" style="max-height: 55vh; overflow-y: auto;">
                    <table class="table table-sm table-hover align-middle mb-0 bg-white text-dark"
                           style="--bs-table-color: #212529; --bs-table-bg: #fff; color: #212529;">
                        <thead class="table-light sticky-top">
                            <tr>
                                <th>紀錄時間</th>
                                <th>角色</th>
                                <th>帳號</th>
                                <th>類型</th>
                                <th class="text-end">操作</th>
                            </tr>
                        </thead>
                        <tbody data-role="rows"></tbody>
                    </table>
                </div>
            </div>
        `);
        const $rows = $content.find('[data-role="rows"]');
        const $message = $content.find('[data-role="message"]');
        const $search = $content.find('[data-role="search"]');
        const $startDate = $content.find('[data-role="start-date"]');
        const $endDate = $content.find('[data-role="end-date"]');
        const $historyHint = $content.find('[data-role="history-hint"]');
        const modal = currentEditor.Modal;
        // 首次載入時取得，搜尋不到時告訴使用者最早到哪一天。
        let earliestText = "";

        const todayText = formatHistoryDate(new Date(), false);
        $startDate.attr("max", todayText);
        $endDate.attr("max", todayText);

        const updateEndDateFromStart = function () {
            const startValue = $startDate.val();
            if (!startValue) {
                $endDate.removeAttr("min");
                return;
            }

            const suggestedEnd = new Date(`${startValue}T00:00:00`);
            suggestedEnd.setDate(suggestedEnd.getDate() + 90);
            const suggestedEndText = formatHistoryDate(suggestedEnd, false);

            $endDate
                .attr("min", startValue)
                .val(suggestedEndText > todayText ? todayText : suggestedEndText);
        };

        $startDate.on("change", updateEndDateFromStart);

        const setMessage = function (message, isError) {
            $message
                .toggleClass("d-none", !message)
                .toggleClass("alert-danger", isError === true)
                .toggleClass("alert-light", isError !== true)
                .text(message || "");
        };

        const restoreHistory = function (item, $button) {
            $button.prop("disabled", true);
            setMessage("正在讀取畫布內容…", false);

            requestCanvasHistory("/api/AuditLog/GetCanvasHistoryDetail", {
                AuditLogId: item.id || 0,
                Published: item.published === true,
                Id: pageId,
                Source: historySettings.source
            }).done(function (result) {
                if (!result || result.success !== true) {
                    setMessage((result && result.error) || "讀取畫布歷程失敗", true);
                    return;
                }

                co.Grapes.setEditor(
                    currentEditor,
                    decodeCanvasHistoryHtml(result.html),
                    result.css || ""
                );
                modal.close();
                co.sweet.success("歷程已載入畫布，請確認後再儲存或發布");
            }).fail(function (xhr) {
                const response = xhr && xhr.responseJSON;
                setMessage((response && (response.error || response.message)) || "讀取畫布歷程失敗", true);
            }).always(function () {
                $button.prop("disabled", false);
            });
        };

        const confirmRestore = function (item, $button) {
            const message = "這會取代目前尚未儲存的畫布內容，但不會自動儲存或發布。是否繼續？";
            const run = function () {
                restoreHistory(item, $button);
            };

            if (co.sweet && typeof co.sweet.confirm === "function") {
                co.sweet.confirm("還原畫布", message, "確定還原", "取消", run);
            } else if (window.confirm(message)) {
                run();
            }
        };

        const operationTexts = { publish: "發布", original: "修改前的內容" };

        const renderPublishedRow = function () {
            const $button = $('<button type="button" class="btn btn-sm btn-outline-primary">還原</button>');
            $button.on("click", function () {
                confirmRestore({ published: true }, $button);
            });
            $("<tr>")
                .append($("<td>").attr("colspan", 4).text("目前網站上的版本"))
                .append($("<td>").addClass("text-end").append($button))
                .appendTo($rows);
        };

        // 沒有更早的紀錄時直接說明，不必一直換日期找。
        const getHistoryMessage = function (result, isSearch, count) {
            if (isSearch) {
                if (count > 0) return "";
                return earliestText
                    ? `這段期間沒有紀錄，最早的紀錄是 ${earliestText}。`
                    : "這一頁還沒有紀錄。";
            }

            const years = Math.round((result.retentionDays || 0) / 365);
            const period = years >= 1 ? `約 ${years} 年` : `${result.retentionDays} 天`;
            const keep = result.keepPerPage > 0 ? `，每頁至少留最後 ${result.keepPerPage} 筆` : "";
            if (count === 0) return `這一頁沒有紀錄。紀錄保留${period}${keep}。`;

            const previousDays = (result.items || []).filter(function (item) {
                return item.operation !== "original" && formatHistoryDate(item.executionTime, false) < todayText;
            }).length;
            // 之前的紀錄已全部列出，表示沒有更早的了。
            return previousDays < 10 ? `沒有更早的紀錄。紀錄保留${period}${keep}。` : "";
        };

        const renderRows = function (result, isSearch) {
            const items = result.items || [];
            $rows.empty();
            if (result.hasPublished) renderPublishedRow();
            setMessage(getHistoryMessage(result, isSearch, items.length), false);

            items.forEach(function (item) {
                const $row = $("<tr>");
                const operationText = operationTexts[item.operation] || "儲存";
                const $action = item.isCurrent
                    ? $('<span class="badge text-bg-success">目前版本</span>')
                    : $('<button type="button" class="btn btn-sm btn-outline-primary">還原</button>');

                if (item.isCurrent) {
                    $row.addClass("table-success");
                }

                $("<td>").text(formatHistoryDate(item.executionTime, true)).appendTo($row);
                $("<td>").text(item.roleName || "未設定角色").appendTo($row);
                $("<td>").text(item.clientName || "-").appendTo($row);
                $("<td>").text(operationText).appendTo($row);
                $("<td>").addClass("text-end").append($action).appendTo($row);

                if (!item.isCurrent) {
                    $action.on("click", function () {
                        confirmRestore(item, $action);
                    });
                }
                $rows.append($row);
            });
        };

        const loadHistory = function () {
            const request = {
                Id: pageId,
                Source: historySettings.source
            };
            const startDate = $startDate.val();
            const endDate = $endDate.val();

            if (startDate) request.StartDate = startDate;
            if (endDate) request.EndDate = endDate;

            $search.prop("disabled", true);
            $rows.empty();
            setMessage("正在讀取歷程…", false);

            requestCanvasHistory("/api/AuditLog/GetCanvasHistory", request)
                .done(function (result) {
                    if (!result || result.success !== true) {
                        setMessage((result && result.error) || "讀取畫布歷程失敗", true);
                        return;
                    }

                    if (!startDate) {
                        $startDate.val(formatHistoryDate(result.startDate, false));
                    }
                    if (!endDate) {
                        $endDate.val(formatHistoryDate(result.endDate, false));
                    }
                    $endDate.attr("min", $startDate.val());
                    const isSearch = !!(startDate || endDate);
                    if (!isSearch) earliestText = formatHistoryDate(result.earliestTime, false);
                    $historyHint.text(isSearch
                        ? "每天列最後一筆，今天列出最近 20 筆，最多 30 筆。"
                        : "今天列出最近 20 筆，之前每天列最後一筆。");
                    renderRows(result, isSearch);
                })
                .fail(function (xhr) {
                    const response = xhr && xhr.responseJSON;
                    setMessage((response && (response.error || response.message)) || "讀取畫布歷程失敗", true);
                })
                .always(function () {
                    $search.prop("disabled", false);
                });
        };

        $search.on("click", loadHistory);
        modal.setTitle('<span class="text-white">還原畫布歷程</span>');
        modal.setContent($content.get(0));
        modal.open();
        loadHistory();
    };

    const addHistoryButton = function () {
        if (!settings.restoreHistory || settings.restoreHistory.enabled === false) return;
        if (panelManager.getButton('options', 'panelRestoreHistory')) return;

        const button = {
            id: 'panelRestoreHistory',
            className: 'someClass',
            label: '<i title="還原歷程" class="fa fa-clock-rotate-left"></i>',
            command: function (currentEditor) {
                if (typeof settings.canSave === "function" && settings.canSave() !== true) {
                    if (typeof settings.readonlyMessage === "function") settings.readonlyMessage();
                    return;
                }

                showCanvasHistory(currentEditor);
            },
            attributes: { title: 'restore history' },
            active: false,
        };
        const optionsPanel = panelManager.getPanel('options');
        const redoButton = panelManager.getButton('options', 'redo');

        if (optionsPanel && optionsPanel.buttons && redoButton) {
            optionsPanel.buttons.add(button, {
                at: optionsPanel.buttons.indexOf(redoButton) + 1
            });
        } else {
            panelManager.addButton('options', button);
        }
    };

    editor.setSavePanelVisible = function (visible) {
        if (visible === true) {
            addSaveButton();
            addImportButton();
            addHistoryButton();
        } else {
            if (panelManager.getButton('options', 'panelSave')) {
                panelManager.removeButton('options', 'panelSave');
            }

            if (panelManager.getButton('options', 'panelImport')) {
                panelManager.removeButton('options', 'panelImport');
            }

            if (panelManager.getButton('options', 'panelRestoreHistory')) {
                panelManager.removeButton('options', 'panelRestoreHistory');
            }
        }
    };

    editor.setSavePanelVisible(
        typeof settings.canSave === "function"
            ? settings.canSave() === true
            : true
    );
    // 後台 canvas 元件新增後，補跑需要依 DOM 初始化的前台功能。
    // 注意：不要用 component.find(".class")，避免進到 cash-dom 後產生 getElementsByClassName 錯誤。
    let reInitCanvasComponentTimer = null;

    function reInitCanvasComponent(retryCount) {
        retryCount = retryCount || 0;

        clearTimeout(reInitCanvasComponentTimer);

        reInitCanvasComponentTimer = setTimeout(function () {
            const iframeEl = document.getElementsByClassName("gjs-frame")[0];

            if (!iframeEl || !iframeEl.contentWindow) {
                if (retryCount < 10) reInitCanvasComponent(retryCount + 1);
                return;
            }

            const iframe = iframeEl.contentWindow;
            const iframeDoc = iframe.document;

            if (!iframeDoc || iframeDoc.readyState === "loading") {
                if (retryCount < 10) reInitCanvasComponent(retryCount + 1);
                return;
            }

            const shareBlocks = iframeDoc.querySelectorAll(".shareBlock");
            const hasShareBlock = Array.prototype.some.call(shareBlocks, function (el) {
                return !el.closest(".templatecontent");
            });

            const hasArticleTags = iframeDoc.querySelector(".article-tags") != null;

            const needShareInit =
                hasShareBlock &&
                typeof iframe.ShareBlockInit !== "function";

            const needArticleTagsInit =
                hasArticleTags &&
                typeof iframe.ArticleTagsInit !== "function";

            if ((needShareInit || needArticleTagsInit) && retryCount < 10) {
                reInitCanvasComponent(retryCount + 1);
                return;
            }

            if (hasShareBlock && typeof iframe.ShareBlockInit === "function") {
                iframe.ShareBlockInit();
            }

            if (hasArticleTags && typeof iframe.ArticleTagsInit === "function") {
                iframe.ArticleTagsInit({
                    pageId: typeof settings.getPageId === "function"
                        ? Number(settings.getPageId() || 0)
                        : Number($("#gjs").data("id") || 0)
                });
            }
        }, 300);
    }
    // 新增元件事件監聽：拖拉 block 進 canvas 時會走這裡
    editor.on('component:add', () => {
        reInitCanvasComponent();
    });

    // 複製事件監聽
    editor.on('component:clone', (obj) => {
        const iframe = document.getElementsByClassName("gjs-frame")[0].contentWindow;
        const classList = obj.getClasses();
        obj.setAttributes({ id: 'id', 'data-key': '' });

        if (classList.indexOf("anchor_title") > -1) {
            var cont = iframe.document.getElementsByClassName("anchor_title").length;
            const timmer = function () {
                if (iframe.document.getElementsByClassName("anchor_title").length != cont) iframe.AnchorPointInit();
                else setTimeout(timmer, 100);
            }
            setTimeout(timmer, 100);
        } else if (classList.indexOf("link_with_icon") > -1) {
            obj.set("attributes", {
                "href": "",
                "download": "未命名"
            });
        }

        reInitCanvasComponent();
    });

    // GrapesJS emits component:remove after removing the model from its
    // collection. Keep this handler canvas-only and do not mutate `obj`.
    editor.on('component:remove', (obj) => {
        if (obj.getClasses().indexOf("anchor_title") === -1) return;

        setTimeout(function () {
            const iframe = editor.Canvas.getWindow();
            if (iframe && typeof iframe.AnchorPointInit === "function") {
                iframe.AnchorPointInit();
            }
        }, 100);
    });

    // 挪動事件監聽

    editor.on('component:drag:end', (obj) => {
        const classList = obj.target.getClasses();
        const iframe = document.getElementsByClassName("gjs-frame")[0].contentWindow;
        if (classList.indexOf("anchor_title") > -1) iframe.AnchorPointInit();
    });

    //dbClick 事件監聽
    function openTraitPanel(editor) {
        const traitBtn = editor.Panels.getButton('views', 'open-tm');
        if (traitBtn) {
            traitBtn.set('active', true);
            return true;
        }
        return false;
    }
    function handleComponentDblclick(editor, component) {
        const action = component.get('dblclickAction');

        switch (action) {
            case 'traits':
                openTraitPanel(editor);
                break;

            case 'none':
            default:
                break;
        }
    }
    /*editor.on('selector:add', selector => {
        selector.set({
            // Can't be seen by the style manager, therefore even by the user
            private: true,
        })
    });*/
    /**************
     * 指令參考
     * ***********/
    //editor.addComponents('<div id="yui" class="cls">New component</div>');
}

if (window.grapesjs && window.grapesjs.plugins) {
    window.grapesjs.plugins.add('grapesjs-Coker6', coker6Plugin);
}

window.CokerGrapesLegacyPlugins = window.CokerGrapesLegacyPlugins || {};
window.CokerGrapesLegacyPlugins.coker6Plugin = coker6Plugin;
