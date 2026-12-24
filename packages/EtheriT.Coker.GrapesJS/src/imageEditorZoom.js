// 套件的放大只在縮圖大小的範圍內放大，長圖幾乎看不到內容。
// 改為放大整張圖片的顯示尺寸，超出的部分用捲軸或「拖曳畫布」查看；圖片本身的尺寸不變。
const ZOOM_STEP = 1.5;
const MIN_MAX_LEVEL = 4;
const MAX_NATURAL_SCALE = 2;

export function attachDisplayZoom(imageEditor) {
    const { ui, _graphics: graphics } = imageEditor;
    const canvas = graphics.getCanvas();
    const wrap = ui._editorElementWrap;
    let level = 1;
    let maxLevel = MIN_MAX_LEVEL;
    let stopPanning = null;

    const calculateFitSize = graphics._calcMaxDimension.bind(graphics);
    graphics._calcMaxDimension = function (width, height) {
        const fit = calculateFitSize(width, height);
        // 最多放大到原始尺寸的兩倍，長圖因此可以放大較多次。
        maxLevel = Math.max(MIN_MAX_LEVEL, MAX_NATURAL_SCALE * width / Math.max(1, fit.width));
        level = Math.min(level, maxLevel);

        return {
            width: Math.floor(fit.width * level),
            height: Math.floor(fit.height * level)
        };
    };

    // 裁切或重設後是另一張底圖，回到完整顯示。
    const setCanvasImage = graphics.setCanvasImage.bind(graphics);
    graphics.setCanvasImage = function (name, image) {
        level = 1;
        ui.changeHelpButtonEnabled('zoomOut', false);

        return setCanvasImage(name, image);
    };

    function setLevel(nextLevel) {
        const image = graphics.getCanvasImage();
        if (!image) {
            return;
        }

        const element = ui.getEditorArea();
        const before = element.getBoundingClientRect();
        const view = wrap.getBoundingClientRect();
        const centerX = view.left + wrap.clientWidth / 2;
        const centerY = view.top + wrap.clientHeight / 2;
        const ratioX = before.width ? (centerX - before.left) / before.width : 0.5;
        const ratioY = before.height ? (centerY - before.top) / before.height : 0.5;

        level = Math.min(maxLevel, Math.max(1, nextLevel));
        graphics.adjustCanvasDimensionBase();
        ui.resizeEditor();
        canvas.renderAll();

        // 放大前畫面中央的位置，放大後仍留在中央。
        const after = element.getBoundingClientRect();
        wrap.scrollLeft += after.left + after.width * ratioX - centerX;
        wrap.scrollTop += after.top + after.height * ratioY - centerY;
        ui.changeHelpButtonEnabled('zoomIn', level < maxLevel);
        ui.changeHelpButtonEnabled('zoomOut', level > 1);
    }

    ui._actions.main.zoomIn = () => setLevel(level * ZOOM_STEP);
    ui._actions.main.zoomOut = () => setLevel(level / ZOOM_STEP);

    // 「拖曳畫布」（或按住空白鍵）改為捲動放大後的圖片。
    canvas.on('mouse:down', ({ e }) => {
        if (graphics.getZoomMode() !== 'hand') {
            return;
        }

        stopPanning?.();
        let { clientX, clientY } = e;
        const pan = event => {
            wrap.scrollLeft -= event.clientX - clientX;
            wrap.scrollTop -= event.clientY - clientY;
            ({ clientX, clientY } = event);
        };
        stopPanning = () => {
            document.removeEventListener('mousemove', pan);
            document.removeEventListener('mouseup', stopPanning);
            stopPanning = null;
        };
        document.addEventListener('mousemove', pan);
        document.addEventListener('mouseup', stopPanning);
    });
}
