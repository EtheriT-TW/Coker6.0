// 圖片編輯的「打碼」工具：在圖片上框選區塊，放開滑鼠就直接寫進圖片，不留下可移動的物件。
// 套件內建的馬賽克填滿會沿用先前開啟的圖片，且長圖會超過繪圖上限，因此改由本檔案繪製。
const MENU_NAME = 'mosaic';
const PREVIEW_TYPE = 'mosaic';
const HISTORY_NAME = 'Mosaic';
const NORMAL_MODE = 'NORMAL';
const MIN_REGION_SIZE = 6;
const MIN_BLOCK_SIZE = 8;

const ICON_PATHS = {
    menu: 'M3 3h6v6H3zM15 3h6v6h-6zM9 9h6v6H9zM3 15h6v6H3zM15 15h6v6h-6z',
    rect: 'M4 6h24v20H4z',
    circle: 'M16 5a11 11 0 1 0 0 22a11 11 0 1 0 0-22z'
};

export function getMosaicBlockRange(width, height) {
    const shortSide = Math.max(1, Math.min(width, height));
    const min = Math.max(MIN_BLOCK_SIZE, Math.round(shortSide / 100));
    const max = Math.max(min * 5, Math.round(shortSide / 8));
    const value = Math.min(max, Math.max(min + 4, Math.round(shortSide / 40)));

    return { min, max, value };
}

function tracePath(ctx, shape, width, height) {
    ctx.beginPath();
    if (shape === 'circle') {
        ctx.ellipse(0, 0, width / 2, height / 2, 0, 0, Math.PI * 2);
    } else {
        ctx.rect(-width / 2, -height / 2, width, height);
    }
}

function createCanvas(width, height) {
    const element = document.createElement('canvas');
    element.width = Math.max(1, Math.ceil(width));
    element.height = Math.max(1, Math.ceil(height));

    return element;
}

// 縮成一格一個像素再放大，就是馬賽克；source 需已裁成要打碼的範圍。
function createSample(source, width, height, block) {
    const sample = createCanvas(Math.round(width / block), Math.round(height / block));
    const context = sample.getContext('2d');
    context.imageSmoothingEnabled = true;
    context.imageSmoothingQuality = 'high';
    context.drawImage(source, 0, 0, source.width, source.height, 0, 0, sample.width, sample.height);

    return sample;
}

// 拖曳時的預覽：用畫布上已經畫好的內容打格子，並加上外框。
function renderPreview(ctx) {
    const { width, height, cokerMosaicShape: shape, cokerMosaicBlock: block } = this;
    const { e: x, f: y } = ctx.getTransform();
    const left = Math.max(0, Math.floor(x - width / 2));
    const top = Math.max(0, Math.floor(y - height / 2));
    const areaWidth = Math.min(ctx.canvas.width, Math.ceil(x + width / 2)) - left;
    const areaHeight = Math.min(ctx.canvas.height, Math.ceil(y + height / 2)) - top;

    if (areaWidth <= 0 || areaHeight <= 0) {
        return;
    }

    const area = createCanvas(areaWidth, areaHeight);
    area.getContext('2d').drawImage(ctx.canvas, left, top, areaWidth, areaHeight, 0, 0, areaWidth, areaHeight);
    const sample = createSample(area, areaWidth, areaHeight, block);

    ctx.save();
    tracePath(ctx, shape, width, height);
    ctx.clip();
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.imageSmoothingEnabled = false;
    ctx.clearRect(left, top, areaWidth, areaHeight);
    ctx.drawImage(sample, left, top, areaWidth, areaHeight);
    ctx.restore();

    ctx.save();
    const lineWidth = Math.max(1, ctx.canvas.width / (ctx.canvas.getBoundingClientRect().width || ctx.canvas.width));
    tracePath(ctx, shape, width, height);
    ctx.lineWidth = lineWidth * 3;
    ctx.strokeStyle = 'rgba(0, 0, 0, .6)';
    ctx.stroke();
    ctx.lineWidth = lineWidth;
    ctx.strokeStyle = '#fff';
    ctx.stroke();
    ctx.restore();
}

// 畫布座標轉成圖片像素座標；圖片可能已旋轉、翻轉或調整尺寸。
function getImageMatrix(image) {
    return new DOMMatrix()
        .translate(image.width / 2, image.height / 2)
        .multiply(new DOMMatrix(image.calcTransformMatrix()).inverse());
}

function getPixelBounds(matrix, region, element) {
    const points = [
        [region.left, region.top],
        [region.left + region.width, region.top],
        [region.left + region.width, region.top + region.height],
        [region.left, region.top + region.height]
    ].map(([x, y]) => matrix.transformPoint({ x, y }));
    const left = Math.max(0, Math.floor(Math.min(...points.map(point => point.x))) - 1);
    const top = Math.max(0, Math.floor(Math.min(...points.map(point => point.y))) - 1);
    const right = Math.min(element.width, Math.ceil(Math.max(...points.map(point => point.x))) + 1);
    const bottom = Math.min(element.height, Math.ceil(Math.max(...points.map(point => point.y))) + 1);

    return { left, top, width: right - left, height: bottom - top };
}

function copyPixels(element, { left, top, width, height }) {
    const copy = createCanvas(width, height);
    copy.getContext('2d').drawImage(element, left, top, width, height, 0, 0, width, height);

    return copy;
}

function drawMosaic(element, matrix, region) {
    const { left, top, width, height, shape, block } = region;
    const area = createCanvas(width, height);
    const areaContext = area.getContext('2d');
    areaContext.setTransform(new DOMMatrix().translate(-left, -top).multiply(matrix.inverse()));
    areaContext.drawImage(element, 0, 0);
    const sample = createSample(area, width, height, block);

    const context = element.getContext('2d');
    context.save();
    context.setTransform(matrix);
    context.translate(region.centerX, region.centerY);
    tracePath(context, shape, region.shapeWidth, region.shapeHeight);
    context.clip();
    context.translate(-region.centerX, -region.centerY);
    context.imageSmoothingEnabled = false;
    // 透明圖片先清空，避免原本的內容從半透明的格子下透出來。
    context.clearRect(left, top, width, height);
    context.drawImage(sample, left, top, width, height);
    context.restore();
}

function createSubmenuElement() {
    const element = document.createElement('div');
    element.className = `tui-image-editor-menu-${MENU_NAME}`;
    element.innerHTML = `
        <ul class="tui-image-editor-submenu-item">
            <li class="coker-mosaic-shapes">
                <button type="button" class="coker-mosaic-shape" data-shape="rect" aria-pressed="true">
                    <svg viewBox="0 0 32 32" aria-hidden="true"><path d="${ICON_PATHS.rect}"></path></svg>
                    <span>矩形</span>
                </button>
                <button type="button" class="coker-mosaic-shape" data-shape="circle" aria-pressed="false">
                    <svg viewBox="0 0 32 32" aria-hidden="true"><path d="${ICON_PATHS.circle}"></path></svg>
                    <span>圓形</span>
                </button>
            </li>
            <li class="coker-mosaic-strength">
                <label>
                    <span>格子大小</span>
                    <span>小</span>
                    <input type="range" step="1">
                    <span>大</span>
                </label>
            </li>
        </ul>
        <p class="coker-mosaic-hint">拖曳框選就會打碼，同一處可重複打；不滿意請按復原。</p>`;

    return element;
}

export function attachMosaicTool(imageEditor) {
    const { ui, _graphics: graphics } = imageEditor;
    const canvas = graphics.getCanvas();
    const shapeComponent = graphics.getComponent('SHAPE');
    const submenu = createSubmenuElement();
    const shapeButtons = Array.from(submenu.querySelectorAll('.coker-mosaic-shape'));
    const range = submenu.querySelector('input[type="range"]');
    let active = false;
    let shape = 'rect';
    let block = 0;
    let rangeImage = null;
    let drawing = null;
    let mosaicCount = 0;
    const editableElements = new WeakSet();

    // 第一次打碼時把底圖換成可以直接改寫的畫布。
    function getEditableElement(image) {
        const source = image._originalElement;
        if (editableElements.has(source)) {
            return source;
        }

        const element = createCanvas(source.naturalWidth || source.width, source.naturalHeight || source.height);
        element.getContext('2d').drawImage(source, 0, 0);
        editableElements.add(element);

        return element;
    }

    // 與區塊重疊的文字、圖形會疊在底圖上方，必須一起併入圖片才遮得住。
    function getCoveredObjects(region) {
        return canvas.getObjects().filter(object => {
            const bounds = object.getBoundingRect(true, true);
            return bounds.left < region.left + region.width && bounds.left + bounds.width > region.left &&
                bounds.top < region.top + region.height && bounds.top + bounds.height > region.top;
        });
    }

    function mergeObjects(element, matrix, objects) {
        const context = element.getContext('2d');
        objects.forEach(object => {
            context.save();
            context.setTransform(matrix);
            object.render(context);
            context.restore();
        });
    }

    function createMosaicCommand(region) {
        return {
            name: HISTORY_NAME,
            args: [],
            undoData: {},
            execute() {
                const image = graphics.getCanvasImage();
                const element = getEditableElement(image);
                const matrix = getImageMatrix(image);
                const objects = getCoveredObjects(region);
                const bounds = objects.length
                    ? { left: 0, top: 0, width: element.width, height: element.height }
                    : getPixelBounds(matrix, region, element);

                if (bounds.width > 0 && bounds.height > 0) {
                    this.undoData = { image, bounds, pixels: copyPixels(element, bounds), objects };
                    mergeObjects(element, matrix, objects);
                    drawMosaic(element, matrix, region);
                    objects.forEach(object => graphics.remove(object));
                    image.setElement(element);
                }
                mosaicCount += 1;
                canvas.renderAll();

                return Promise.resolve();
            },
            undo() {
                const { image, bounds, pixels, objects } = this.undoData;
                if (image) {
                    const element = getEditableElement(image);
                    const context = element.getContext('2d');
                    context.clearRect(bounds.left, bounds.top, bounds.width, bounds.height);
                    context.drawImage(pixels, bounds.left, bounds.top);
                    image.setElement(element);
                    objects.forEach(object => graphics.add(object));
                }
                mosaicCount -= 1;
                canvas.renderAll();

                return Promise.resolve();
            }
        };
    }

    function createPreview() {
        const object = shapeComponent._createInstance('rect', {
            originX: 'center',
            originY: 'center',
            strokeWidth: 0,
            evented: false,
            cokerMosaicShape: shape,
            cokerMosaicBlock: block
        });
        object.set({ type: PREVIEW_TYPE, objectCaching: false, _render: renderPreview });

        return object;
    }

    function syncControls() {
        const image = graphics.getCanvasImage();
        if (image && image !== rangeImage) {
            const limits = getMosaicBlockRange(image.width, image.height);
            rangeImage = image;
            range.min = limits.min;
            range.max = limits.max;
            block = limits.value;
        }

        range.value = block;
        shapeButtons.forEach(button => {
            const selected = button.dataset.shape === shape;
            button.classList.toggle('active', selected);
            button.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });
    }

    const isDrawable = () => active && imageEditor.getDrawingMode() === NORMAL_MODE;

    function onMouseDown({ e }) {
        if (!isDrawable()) {
            return;
        }

        drawing = { start: canvas.getPointer(e), object: null };
    }

    function onMouseMove({ e }) {
        if (!drawing) {
            return;
        }

        const { start } = drawing;
        const pointer = canvas.getPointer(e);
        const width = Math.abs(pointer.x - start.x);
        const height = Math.abs(pointer.y - start.y);

        if (!drawing.object) {
            drawing.object = createPreview();
            graphics.add(drawing.object);
        }

        drawing.object.set({
            left: (pointer.x + start.x) / 2,
            top: (pointer.y + start.y) / 2,
            width,
            height
        });
        canvas.renderAll();
    }

    function onMouseUp() {
        const object = drawing?.object;
        drawing = null;

        if (!object) {
            return;
        }

        graphics.remove(object);
        const { left: centerX, top: centerY, width: shapeWidth, height: shapeHeight } = object;
        const left = Math.max(0, Math.round(centerX - shapeWidth / 2));
        const top = Math.max(0, Math.round(centerY - shapeHeight / 2));
        const width = Math.min(canvas.width, Math.round(centerX + shapeWidth / 2)) - left;
        const height = Math.min(canvas.height, Math.round(centerY + shapeHeight / 2)) - top;
        if (width < MIN_REGION_SIZE || height < MIN_REGION_SIZE) {
            canvas.renderAll();
            return;
        }

        imageEditor._invoker.execute(createMosaicCommand({
            left, top, width, height, shape, block, centerX, centerY, shapeWidth, shapeHeight
        })).catch(() => canvas.renderAll());
    }

    submenu.addEventListener('click', event => {
        const button = event.target.closest('.coker-mosaic-shape');
        if (!button) {
            return;
        }

        shape = button.dataset.shape;
        syncControls();
    });

    range.addEventListener('input', () => {
        block = Number(range.value);
    });

    canvas.on({
        'mouse:down': onMouseDown,
        'mouse:move': onMouseMove,
        'mouse:up': onMouseUp
    });

    const menuButton = document.createElement('li');
    menuButton.className = `tie-btn-${MENU_NAME} tui-image-editor-item normal`;
    menuButton.setAttribute('tooltip-content', '打碼');
    menuButton.innerHTML =
        `<svg class="svg_ic-menu coker-mosaic-icon" viewBox="0 0 24 24" aria-hidden="true"><path d="${ICON_PATHS.menu}"></path></svg>`;
    ui._menuBarElement.appendChild(menuButton);
    ui._subMenuElement.appendChild(submenu);
    ui._buttonElements[MENU_NAME] = menuButton;
    // 圖片載入後，套件會依 menu 清單替每個選單接上事件，關閉時也依此清除。
    ui.options.menu = ui.options.menu.concat(MENU_NAME);
    ui[MENU_NAME] = {
        addEvent() {},
        on() {},
        off() {},
        changeStartMode() {
            imageEditor.stopDrawingMode();
            active = true;
            // 打碼時不選取圖上的文字或圖形，避免誤移動。
            canvas.discardActiveObject();
            canvas.skipTargetFind = true;
            canvas.selection = false;
            canvas.defaultCursor = 'crosshair';
            syncControls();
            canvas.renderAll();
        },
        changeStandbyMode() {
            active = false;
            canvas.skipTargetFind = false;
            canvas.selection = true;
            canvas.defaultCursor = 'default';
        },
        destroy() {
            active = false;
            drawing = null;
        }
    };

    // 重設圖片會清空復原紀錄，先前的打碼也不存在了。
    const clearUndoStack = imageEditor.clearUndoStack.bind(imageEditor);
    imageEditor.clearUndoStack = function () {
        mosaicCount = 0;
        return clearUndoStack();
    };

    imageEditor.hasCokerMosaic = () => mosaicCount > 0;
}
