import grapesjs from 'grapesjs';
import { createEditorAdapter } from './createEditorAdapter.js';
import { baseBlocksPlugin } from '../plugins/baseBlocksPlugin.js';
import { cokerCorePlugin } from '../plugins/cokerCorePlugin.js';
import { swiperPlugin } from '../plugins/swiper/swiperPlugin.js';
import { componentInsertPlugin } from '../plugins/componentInsert/Index.js';
import { faqComponentPlugin } from '../plugins/faq/faqComponentPlugin.js';
import { linkComponentPlugin } from '../plugins/link/linkComponentPlugin.js';
import { blockLinkPlugin } from '../plugins/link/blockLinkPlugin.js';
import { fileComponentPlugin } from '../plugins/file/fileComponentPlugin.js';
import { imageListPlugin } from '../plugins/imageList/imageListPlugin.js';
import { splitDoorsPlugin } from '../plugins/splitDoors/splitDoorsPlugin.js';
import { tablePlugin } from '../plugins/table/tablePlugin.js';
import { frontUploadPathPlugin } from '../plugins/frontPaths/frontUploadPathPlugin.js';
import { externalAssetImportPlugin } from '../plugins/externalAssets/externalAssetImportPlugin.js';
import { sourceSearchPlugin } from '../plugins/sourceSearch/sourceSearchPlugin.js';
import { richTextProviderPlugin } from '../plugins/richText/Index.js';
import { createOfficialPlugins, officialPluginIds } from '../plugins/officialPlugins.js';
import { grapesZhTw } from '../locales/zhTw.js';
import { aiAssistantPlugin } from '../plugins/aiAssistant/aiAssistantPlugin.js';

export function createCokerGrapesEditor(options = {}) {
    const adapter = options.adapter || createEditorAdapter(options);
    const initOptions = options.initOptions || {};
    const i18nOptions = initOptions.i18n || {};

    const externalPlugins = options.externalPlugins || [];
    const externalPluginFunctions = options.externalPluginFunctions || [];
    const officialPluginsOptions = options.officialPluginsOptions ||
        options.externalPluginsOpts ||
        {};
    const container = options.container || '#gjs';
    // 電子報不會載入前台的表格樣式，維持原本的表格元件；其他畫布改用表格編輯視窗
    const useTableEditor = options.enableTableEditor !== false;
    const officialPlugins = createOfficialPlugins(grapesjs, {
        container,
        exclude: useTableEditor ? [officialPluginIds.blocksTable] : [],
        pluginOptions: officialPluginsOptions
    });

    const editor = grapesjs.init({
        ...initOptions,

        container,
        height: options.height || '100vh',
        fromElement: options.fromElement ?? true,
        // Frontend output must not depend on style attributes. GrapesJS stores
        // component styles as #id CSS rules and getHtml() omits inline styles.
        avoidInlineStyle: true,

        storageManager: options.storageManager || {
            autoload: false,
            autosave: false
        },

        i18n: {
            locale: 'tw',
            localeFallback: 'tw',
            ...i18nOptions,
            messages: {
                tw: grapesZhTw,
                ...(i18nOptions.messages || {})
            }
        },

        plugins: [
            grapesjs.usePlugin(baseBlocksPlugin, {
                flexGrid: true,
                ...(options.baseBlocksOptions || {})
            }),
            ...officialPlugins,
            grapesjs.usePlugin(cokerCorePlugin, {
                adapter,
                componentOutlinesOnLoad: true,
                ...(options.cokerCoreOptions || {})
            }),
            grapesjs.usePlugin(sourceSearchPlugin),
            grapesjs.usePlugin(faqComponentPlugin),
            grapesjs.usePlugin(linkComponentPlugin, {
                            locale: options.siteLocale
                        }),
            // 電子報不會載入前台樣式，整塊連結在信件裡無法使用
            ...(useTableEditor ? [grapesjs.usePlugin(blockLinkPlugin)] : []),
            grapesjs.usePlugin(richTextProviderPlugin, {
                ...(options.richTextOptions || {}),
                jodit: {
                    ...(options.joditRteOptions || {}),
                    ...(options.richTextOptions?.jodit || {})
                },
                tinymce: {
                    ...(options.tinyMceRteOptions || {}),
                    ...(options.richTextOptions?.tinymce || {})
                }
            }),
            ...externalPlugins,
            ...externalPluginFunctions,
            // Register after legacy plugins while the migration is in progress,
            // so Vite owns the generic file components even with an old Coker6
            // bundle still present on the page.
            grapesjs.usePlugin(fileComponentPlugin),
            grapesjs.usePlugin(imageListPlugin),
            grapesjs.usePlugin(splitDoorsPlugin),
            ...(useTableEditor ? [grapesjs.usePlugin(tablePlugin, {
                // 前台不會填入「我的表格」的內容（元件庫、技術證照）只能複製
                canLinkSharedTables: options.canLinkSharedTables !== false
            })] : []),
            grapesjs.usePlugin(swiperPlugin, {
                adapter
            }),
            grapesjs.usePlugin(componentInsertPlugin, {
                adapter
            }),
            grapesjs.usePlugin(aiAssistantPlugin, {
                ...(options.aiAssistant || {}),
                adapter
            }),
            ...(options.convertFrontUploadPaths === false
                ? []
                : [grapesjs.usePlugin(frontUploadPathPlugin)]),
            grapesjs.usePlugin(externalAssetImportPlugin, {
                adapter,
                ...(options.externalAssetOptions || {})
            })
        ]
    });

    return editor;
}

export { grapesjs };
