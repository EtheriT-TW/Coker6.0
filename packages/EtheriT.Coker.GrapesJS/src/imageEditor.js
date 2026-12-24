import * as tuiImageEditorPluginModule from 'grapesjs-tui-image-editor';
import * as tuiImageEditorModule from 'tui-image-editor';
import { tuiImageEditorZhTw } from './locales/zhTw.js';
import { attachMosaicTool } from './imageEditorMosaic.js';
import { attachDisplayZoom } from './imageEditorZoom.js';

function resolveDefault(moduleValue, moduleName) {
    if (typeof moduleValue === 'function') {
        return moduleValue;
    }

    if (typeof moduleValue.default === 'function') {
        return moduleValue.default;
    }

    if (moduleValue.default && typeof moduleValue.default.default === 'function') {
        return moduleValue.default.default;
    }

    throw new Error(`[EtheriT.Coker.GrapesJS] ${moduleName} export is not a function.`);
}

const tuiImageEditorPlugin = resolveDefault(
    tuiImageEditorPluginModule,
    'grapesjs-tui-image-editor'
);
const TuiImageEditor = resolveDefault(tuiImageEditorModule, 'tui-image-editor');
const imageUploadCompleteEvent = 'coker:image-editor:upload:complete';
const mosaicSavedEvent = 'coker:image-editor:mosaic-saved';
const imageReplacedEvent = 'coker:image-editor:image-replaced';

function setApplyButtonBusy(button, busy) {
    button.disabled = busy;
    button.classList.toggle('is-uploading', busy);
    button.setAttribute('aria-busy', busy ? 'true' : 'false');
    button.title = busy ? '圖片上傳中，請稍候' : '儲存編輯結果並上傳';
    button.setAttribute('aria-label', button.title);
    button.innerHTML = busy
        ? '<span class="material-symbols-outlined" aria-hidden="true">progress_activity</span>'
        : '<span class="material-symbols-outlined" aria-hidden="true">save</span>';
}

// 在圖片上拖曳到視窗外才放開時，瀏覽器會視為點擊視窗外側而關閉編輯視窗，編輯結果會全部消失。
function keepOpenWhileDragging(container) {
    container.addEventListener('mousedown', () => {
        const stopOutsideClick = event => {
            if (!container.contains(event.target)) {
                event.stopImmediatePropagation();
            }
        };
        document.addEventListener('click', stopOutsideClick, { capture: true, once: true });
        document.addEventListener('mousedown', () => {
            document.removeEventListener('click', stopOutsideClick, true);
        }, { capture: true, once: true });
    });
}

export function createTuiImageEditorPlugin(options = {}) {
    const customConfig = options.config || {};
    const customIncludeUI = customConfig.includeUI || {};
    const customApplyButton = options.onApplyButton;

    return function cokerTuiImageEditorPlugin(editor) {
        let activeImageEditor = null;

        function CokerImageEditor(element, config) {
            activeImageEditor = new TuiImageEditor(element, config);
            attachMosaicTool(activeImageEditor);
            attachDisplayZoom(activeImageEditor);
            keepOpenWhileDragging(activeImageEditor.ui._editorElementWrap);

            return activeImageEditor;
        }

        tuiImageEditorPlugin(editor, {
            labelImageEditor: '圖片編輯',
            labelApply: '儲存並上傳',
            ...options,
            config: {
                ...customConfig,
                includeUI: {
                    ...customIncludeUI,
                    locale: {
                        ...tuiImageEditorZhTw,
                        ...(customIncludeUI.locale || {})
                    }
                }
            },
            constructor: CokerImageEditor,
            upload: true,
            addToAssets: true,
            script: [],
            style: [],
            onApplyButton(button) {
                const applyChanges = button.onclick;

                button.removeAttribute('style');
                button.className = 'tui-image-editor__apply-btn coker-image-editor-save';
                button.type = 'button';
                setApplyButtonBusy(button, false);

                button.onclick = function onSaveImage(event) {
                    if (button.disabled) {
                        return;
                    }

                    setApplyButtonBusy(button, true);

                    const hasMosaic = activeImageEditor.hasCokerMosaic();
                    const target = editor.getSelected();
                    const originalSrc = target?.get('src');
                    const unlockButton = function (result) {
                        setApplyButtonBusy(button, false);
                        if (!result?.success) {
                            return;
                        }

                        const newSrc = target?.get('src');
                        if (originalSrc && newSrc && newSrc !== originalSrc) {
                            editor.trigger(imageReplacedEvent, { from: originalSrc, to: newSrc });
                        }
                        if (hasMosaic) {
                            editor.trigger(mosaicSavedEvent);
                        }
                    };

                    editor.once(imageUploadCompleteEvent, unlockButton);

                    try {
                        // 拖曳畫布時先結束，輸出一律是完整圖片。
                        if (activeImageEditor.getDrawingMode() === 'ZOOM') {
                            activeImageEditor.stopDrawingMode();
                        }
                        activeImageEditor.resetZoom();
                        applyChanges.call(button, event);
                    } catch (error) {
                        editor.off(imageUploadCompleteEvent, unlockButton);
                        unlockButton();
                        throw error;
                    }
                };

                if (typeof customApplyButton === 'function') {
                    customApplyButton(button);
                }
            }
        });
    };
}
