/*
 * 左右分割入口（.split_doors）
 * - 畫布只顯示初始比例；拖曳把手由前台 Shared/js/SplitDoors.js 產生，畫布裡不啟用
 * - 初始比例存成根元素的 class：split-ratio-34 ～ split-ratio-66（每 2% 一段），不寫 inline style
 * - 樣式在前台 Shared/css/SplitDoors.css（畫布透過 /Shared/shared.min.css 載入）
 */
export const splitDoorsComponentType = '左右分割入口';

const rootClass = 'split_doors';
const ratioTraitName = 'split-ratio';
const ratioClassPrefix = 'split-ratio-';
const ratioMin = 34;
const ratioMax = 66;
const ratioStep = 2;
const ratioDefault = '50';

const ratioOptions = Array.from(
    { length: (ratioMax - ratioMin) / ratioStep + 1 },
    (_, index) => {
        const left = ratioMin + index * ratioStep;
        return { id: String(left), label: `${left} ／ ${100 - left}` };
    }
);

function getRatioClasses(component) {
    return (component.getClasses?.() || [])
        .filter(name => name.startsWith(ratioClassPrefix));
}

function readRatio(component) {
    const value = getRatioClasses(component)[0]?.slice(ratioClassPrefix.length);
    return ratioOptions.some(option => option.id === value) ? value : ratioDefault;
}

export function splitDoorsPlugin(editor) {
    editor.DomComponents.addType(splitDoorsComponentType, {
        isComponent(element) {
            return element?.classList?.contains(rootClass)
                ? { type: splitDoorsComponentType, name: splitDoorsComponentType }
                : undefined;
        },
        model: {
            defaults: {
                name: splitDoorsComponentType,
                droppable: false,
                traits: [{
                    type: 'select',
                    name: ratioTraitName,
                    label: '初始比例（左／右）',
                    changeProp: true,
                    options: ratioOptions
                }]
            },
            init() {
                this.set(ratioTraitName, readRatio(this), { silent: true });
                this.on(`change:${ratioTraitName}`, this.applyRatio);
            },
            applyRatio() {
                const value = this.get(ratioTraitName);
                getRatioClasses(this).forEach(name => this.removeClass(name));
                this.addClass(`${ratioClassPrefix}${value}`);
            }
        }
    });
}
