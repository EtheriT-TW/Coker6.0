<script setup lang="ts">
    import { onBeforeUnmount, onMounted, ref, watch } from "vue";
    import { Jodit } from "jodit";
    import "jodit/esm/plugins/all.js";
    import "jodit/es2021/jodit.min.css";

    const props = withDefaults(defineProps<{
        modelValue: string;
        /** true＝HTML 原始碼；false＝可視化 */
        sourceMode?: boolean;
        readOnly?: boolean;
        height?: number;
        /** 編輯區要套用的樣式檔與樣式，讓編輯時的外觀接近實際顯示 */
        stylesheets?: string[];
        contentStyle?: string;
        /** 平板與手機上的內容寬度（px）；有提供才顯示裝置檢視按鈕 */
        deviceWidths?: { tablet: number; phone: number };
        /** 上傳一張圖片並回傳網址；沒有提供就不顯示圖片按鈕 */
        uploadImage?: (file: File) => Promise<string>;
    }>(), {
        sourceMode: false,
        readOnly: false,
        height: 520,
        stylesheets: () => [],
        contentStyle: "",
        deviceWidths: undefined,
        uploadImage: undefined
    });

    const emit = defineEmits<{
        "update:modelValue": [value: string];
        "update:sourceMode": [value: boolean];
    }>();

    const BUTTONS = [
        "source", "|",
        ...(props.deviceWidths ? ["desktop", "tablet", "phone", "|"] : []),
        "undo", "redo", "|",
        "paragraph", "bold", "italic", "underline", "strikethrough", "|",
        "brush", "fontsize", "|",
        "ul", "ol", "|",
        "left", "center", "right", "|",
        "link", ...(props.uploadImage ? ["uploadImage"] : []), "table", "hr", "|",
        "eraser", "fullsize"
    ];
    const FONT_SIZES = ["0.75rem", "0.875rem", "1rem", "1.125rem", "1.25rem", "1.5rem", "1.75rem", "2rem", "2.5rem", "3rem"];
    const IMAGE_ACCEPT = "image/jpeg,image/png,image/gif,image/webp,image/avif";

    type Device = "desktop" | "tablet" | "phone";
    const DEVICES: Record<Device, { tooltip: string; icon: string }> = {
        desktop: {
            tooltip: "電腦檢視",
            icon: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><g fill="none"><rect x="2" y="4" width="20" height="13" rx="2"/><path d="M8 21h8M12 17v4"/></g></svg>'
        },
        tablet: {
            tooltip: "平板檢視",
            icon: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><g fill="none"><rect x="4" y="2" width="16" height="20" rx="2"/><path d="M11 18h2"/></g></svg>'
        },
        phone: {
            tooltip: "手機檢視",
            icon: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><g fill="none"><rect x="7" y="2" width="10" height="20" rx="2"/><path d="M11.5 18h1"/></g></svg>'
        }
    };

    const device = ref<Device>("desktop");
    const host = ref<HTMLTextAreaElement | null>(null);
    let editor: Jodit | null = null;
    // 編輯器目前的內容；真的改變才回報，載入資料時才不會被標成「尚未儲存」
    let currentValue = "";

    // 編輯區是 iframe，直接改寬度，內容的 @media 就會依裝置寬度套用；只影響檢視，不會改到內容
    function showDevice(value: Device): void {
        if (!editor?.iframe) return;
        device.value = value;
        const width = value === "desktop" ? undefined : props.deviceWidths?.[value];
        editor.iframe.style.maxWidth = width ? `${width}px` : "";
        editor.toolbar.update();
    }

    const deviceControl = (value: Device) => ({
        ...DEVICES[value],
        isActive: () => device.value === value,
        // Jodit 在編輯區還沒有焦點時不會標示目前項目，這裡補上
        update: (_editor: Jodit, button: { state: { activated: boolean } }) => {
            button.state.activated = device.value === value;
        },
        exec: () => showDevice(value)
    });

    const modeOf = (source: boolean) =>
        source ? Jodit.constants.MODE_SOURCE : Jodit.constants.MODE_WYSIWYG;

    function loadValue(value: string): void {
        if (!editor) return;
        editor.value = value;
        currentValue = editor.value;
        // 清掉復原紀錄，否則按「復原」會把剛載入的內容變回空白
        editor.history.clear();
    }

    function handleChange(): void {
        if (!editor || editor.value === currentValue) return;
        currentValue = editor.value;
        emit("update:modelValue", currentValue);
    }

    async function uploadFiles(files: File[]): Promise<string[]> {
        if (!props.uploadImage) throw new Error("這裡不能上傳圖片。");
        const urls: string[] = [];
        for (const file of files) urls.push(await props.uploadImage(file));
        return urls;
    }

    async function uploadFromEditor(data: FormData) {
        const files = [...data.values()].filter((value): value is File => value instanceof File);
        const urls = await uploadFiles(files);
        return { success: true, time: "", data: { baseurl: "", files: urls, isImages: urls.map(() => true) } };
    }

    // 直接開啟選檔視窗；內建視窗的「網址」分頁會放入外部圖片，存檔時不接受
    function pickImages(): void {
        if (!editor) return;
        const target = editor;
        target.s.save();
        const input = document.createElement("input");
        input.type = "file";
        input.accept = IMAGE_ACCEPT;
        input.multiple = true;
        input.addEventListener("cancel", () => target.s.restore());
        input.addEventListener("change", async () => {
            try {
                const urls = await uploadFiles([...input.files ?? []]);
                if (target !== editor) return;
                target.s.restore();
                for (const url of urls) await target.s.insertImage(url);
            }
            catch (error) {
                if (target !== editor) return;
                target.s.restore();
                target.message.error(error instanceof Error ? error.message : "圖片上傳失敗。", 6000);
            }
        });
        input.click();
    }

    // 編輯區是 iframe，裡面的按鍵與點擊不會傳到外層；轉送出去，Ctrl+S 與登入續期才有作用
    function forwardKeydown(event: KeyboardEvent): void {
        const copy = new KeyboardEvent("keydown", {
            key: event.key,
            code: event.code,
            ctrlKey: event.ctrlKey,
            metaKey: event.metaKey,
            shiftKey: event.shiftKey,
            altKey: event.altKey,
            repeat: event.repeat,
            cancelable: true
        });
        if (!window.dispatchEvent(copy)) event.preventDefault();
    }

    function forwardPointerdown(): void {
        window.dispatchEvent(new Event("pointerdown"));
    }

    onMounted(() => {
        if (!host.value) return;

        editor = Jodit.make(host.value, {
            language: "zh_tw",
            height: props.height,
            defaultMode: modeOf(props.sourceMode),
            readonly: props.readOnly,
            buttons: BUTTONS,
            buttonsMD: BUTTONS,
            buttonsSM: BUTTONS,
            buttonsXS: BUTTONS,
            controls: {
                // 顯示按下後會切換到的模式：可視化時是 </>，原始碼時是眼睛
                source: {
                    isActive: () => false,
                    update: (jodit: Jodit, button: { state: { icon: { name: string; iconURL: string; fill: string; scale: string }; tooltip: string } }) => {
                        const inSource = jodit.getRealMode() === Jodit.constants.MODE_SOURCE;
                        const name = inSource ? "eye" : "source";
                        if (button.state.icon.name !== name) button.state.icon = { ...button.state.icon, name };
                        button.state.tooltip = inSource ? "切換為可視化" : "切換為 HTML 原始碼";
                    }
                },
                desktop: deviceControl("desktop"),
                tablet: deviceControl("tablet"),
                phone: deviceControl("phone"),
                uploadImage: { icon: "image", tooltip: "上傳圖片", exec: pickImages },
                fontsize: {
                    // atom：整份取代內建的 px 清單，否則兩份會合併
                    list: Jodit.atom(FONT_SIZES),
                    childTemplate: (_editor: unknown, _key: string, value: string) => value,
                    // 目前文字的大小（瀏覽器回報 px）換成 rem，選單才能標出目前項目
                    value: (jodit: Jodit) => {
                        const current = jodit.s.current();
                        const element = current && (current.nodeType === Node.ELEMENT_NODE ? current as Element : current.parentElement);
                        if (!element) return undefined;
                        return `${parseFloat(jodit.ew.getComputedStyle(element).fontSize) / 16}rem`;
                    }
                }
            },
            // 貼上或拖曳進來的圖片也直接上傳
            uploader: {
                // 有網址才會啟用；實際上傳由 customUploadFunction 處理
                url: "custom",
                customUploadFunction: uploadFromEditor,
                defaultHandlerSuccess: (response: { files: string[] }) => response.files.forEach(url => editor?.s.insertImage(url))
            },
            showCharsCounter: false,
            showWordsCounter: false,
            showXPathInStatusbar: false,
            hidePoweredByJodit: true,
            // 內容放在獨立的 iframe：公告自己的 CSS 不會影響 Platform；不給 allow-scripts，內容裡的 script 不會執行
            iframe: true,
            iframeSandbox: "allow-same-origin",
            iframeCSSLinks: props.stylesheets,
            iframeStyle: props.contentStyle,
            // 內建純文字框；預設的 ace 與排版工具會從外部 CDN 載入
            sourceEditor: "area",
            beautifyHTML: false,
            askBeforePasteHTML: false,
            askBeforePasteFromWord: false,
            // 保留原本的 HTML：不刪空標籤（常用來做裝飾）、不改寫標籤與空白
            cleanHTML: {
                removeEmptyElements: false,
                fillEmptyParagraph: false,
                replaceNBSP: false,
                replaceOldTags: false
            }
        });

        loadValue(props.modelValue);

        editor.e.on("change", handleChange);
        editor.e.on("afterSetMode", () => {
            if (!editor) return;
            emit("update:sourceMode", editor.getMode() === Jodit.constants.MODE_SOURCE);
        });
        editor.editorWindow.addEventListener("keydown", forwardKeydown);
        editor.editorWindow.addEventListener("pointerdown", forwardPointerdown);
    });

    watch(() => props.modelValue, value => {
        if (value !== currentValue) loadValue(value);
    });

    watch(() => props.sourceMode, value => {
        if (editor && editor.getMode() !== modeOf(value)) editor.setMode(modeOf(value));
    });

    watch(() => props.readOnly, value => editor?.setReadOnly(value));

    onBeforeUnmount(() => {
        editor?.destruct();
        editor = null;
    });
</script>

<template>
    <div class="html-editor" :class="{ 'html-editor--device': device !== 'desktop' }">
        <textarea ref="host"></textarea>
    </div>
</template>

<style scoped>
/* 留白放在 iframe 外面，iframe 的寬度才等於內容寬度 */
.html-editor :deep(.jodit-workplace .jodit-wysiwyg_iframe) {
    width: calc(100% - 2rem);
    height: calc(100% - 2rem);
    margin: 1rem auto;
    background: #fff;
    box-shadow: 0 0 0 1rem #fff;
}

.html-editor--device :deep(.jodit-workplace) {
    background: #e9ecef;
}

.html-editor :deep(.jodit-source) {
    overflow: hidden;
    background: #fff;
}

.html-editor :deep(.jodit-source__mirror) {
    /* 高度固定、由文字框自己捲動；Jodit 每次點選或輸入都會重設高度，捲軸會因此跳回最上面 */
    display: block;
    height: 100% !important;
    font-family: Consolas, "Courier New", monospace;
    font-size: .875rem;
    line-height: 1.5;
    color: #212529;
    background: #fff;
}
</style>

<!-- 上傳小窗由 Jodit 放在 body 底下，scoped 樣式套用不到 -->
<style>
.jodit-popup .jodit-file-selector .jodit-tab {
    width: 18rem;
    max-width: calc(100vw - 3rem);
}

.jodit-popup .jodit-file-selector .jodit-tabs__button:only-of-type {
    width: 100%;
}

.jodit-popup .jodit-file-selector .jodit-drag-and-drop__file-box {
    padding: 2.5rem 1rem;
}
</style>
