import { createEditorAdapter } from './core/createEditorAdapter.js';
import { AlertManager, attachAlertManager } from './core/createAlertManager.js';
import { registerCokerPlugins } from './plugins/registerCokerPlugins.js';
import { registerBasePlugins } from './core/registerBasePlugins.js';
import { createCokerGrapesEditor, grapesjs } from './core/createCokerGrapesEditor.js';
import { createOfficialPlugins, officialPluginIds } from './plugins/officialPlugins.js';
import {
    fileComponentPlugin,
    openFileAssetManager,
    fileAssetAccept,
    fileAssetType,
    ebookComponentType,
    fileDownloadComponentType,
    fileDownloadSelectCommandId,
    getDownloadFileExtension,
    getDownloadIconClass,
    normalizeFileDownloadComponent
} from './plugins/file/fileComponentPlugin.js';
import {
    imageListPlugin,
    imageListComponentType,
    imageListEditorCommandId,
    imageListUploadCommandId,
    openImageListEditor,
    openImageListBatchUpload
} from './plugins/imageList/imageListPlugin.js';
import 'grapesjs/dist/css/grapes.min.css';
import './styles/imageListEditor.css';
import './styles/swiperEditor.css';
import './styles/tableEditor.css';
import './styles/componentInsert/Modal.css';
import './styles/richText/Index.css';
import './styles/aiAssistant.css';
import './styles/sourceSearch.css';

export { createEditorAdapter };
export { aiAssistantPlugin } from './plugins/aiAssistant/aiAssistantPlugin.js';
export { AlertManager, attachAlertManager };
export { registerCokerPlugins };
export { registerBasePlugins };
export { createCokerGrapesEditor };
export { createOfficialPlugins, officialPluginIds };
export {
    fileComponentPlugin,
    openFileAssetManager,
    fileAssetAccept,
    fileAssetType,
    ebookComponentType,
    fileDownloadComponentType,
    fileDownloadSelectCommandId,
    getDownloadFileExtension,
    getDownloadIconClass,
    normalizeFileDownloadComponent
};
export {
    imageListPlugin,
    imageListComponentType,
    imageListEditorCommandId,
    imageListUploadCommandId,
    openImageListEditor,
    openImageListBatchUpload
};
export { grapesjs };


export function createCokerGrapesLibrary(options = {}) {
    const adapter = options.adapter || createEditorAdapter(options);

    return {
        name: 'EtheriT.Coker.GrapesJS',
        version: '0.0.0',
        adapter,

        registerPlugins(grapesjs, pluginOptions = {}) {
            return registerCokerPlugins(grapesjs, {
                ...pluginOptions,
                adapter
            });
        }
    };
}
