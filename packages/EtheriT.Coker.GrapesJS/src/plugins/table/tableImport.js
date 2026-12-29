/*
 * 從 Excel 帶入表格：剪貼簿與 .xlsx 檔案。
 * 只帶入文字、連結與合併儲存格，顏色和字型由表格的外觀決定。
 * 檔案只在瀏覽器裡讀取，不會上傳。
 *
 * 回傳 { d 每格的 HTML、m 合併範圍 }，格式與 tableModel 相同。
 */
import { escapeHtml, remove, textToHtml } from './tableModel.js';

export const maxCells = 3000;
const maxFileBytes = 10 * 1024 * 1024;
const maxPartBytes = 60 * 1024 * 1024;

/* 可以直接顯示給客戶看的錯誤 */
export class ImportError extends Error {}

const linkHtml = (href, text) => {
    const label = textToHtml(text);
    return text && /^(https?:|mailto:|tel:)/i.test(href || '') ? `<a href="${escapeHtml(href)}">${label}</a>` : label;
};
// 隱藏的列、欄常是內部資料，不帶進網頁
const dropHidden = (table, rows, columns) => {
    const t = { ...table, opts: table.d[0].map(() => []) };
    [...rows].sort((a, b) => b - a).forEach(i => { if (t.d.length > 1) remove(t, 'r', i); });
    [...columns].sort((a, b) => b - a).forEach(i => { if (t.d[0].length > 1) remove(t, 'c', i); });
    return { d: t.d, m: t.m };
};

/* ---------- 剪貼簿 ---------- */
const blocks = /^(P|DIV|LI|H[1-6])$/;
function cellText(node) {
    if (node.nodeType === 3) return node.data.replace(/\s+/g, ' ');
    if (node.nodeType !== 1 || /^(STYLE|SCRIPT|RT|RP)$/.test(node.tagName)) return '';
    if (node.tagName === 'BR') return '\n';
    const text = [...node.childNodes].map(cellText).join('');
    return blocks.test(node.tagName) ? `${text}\n` : text;
}
const tidy = text => text.replace(/ *\n */g, '\n').replace(/ {2,}/g, ' ').trim();
const isGone = element => /display\s*:\s*none/i.test(element.getAttribute('style') || '');

function readHtml(html) {
    const body = new DOMParser().parseFromString(html, 'text/html').body;
    const tables = body.querySelectorAll('table');
    if (tables.length !== 1) return null;
    const [table] = tables;
    const rest = body.cloneNode(true);
    rest.querySelector('table').remove();
    if (tidy(cellText(rest))) return null;

    // Excel 在最後加一列看不見的欄寬資料；整列隱藏的也不帶入
    const rows = [...table.rows].filter(row => row.cells.length || !isGone(row));
    const d = rows.map(() => []);
    const seen = rows.map(() => []);
    const m = [];
    rows.forEach((row, r) => {
        let c = 0;
        for (const cell of row.cells) {
            while (d[r][c] !== undefined) c++;
            const w = Math.max(1, cell.colSpan || 1);
            const h = Math.min(rows.length - r, Math.max(1, cell.rowSpan || 1));
            const links = cell.querySelectorAll('a[href]');
            const text = tidy(cellText(cell));
            const whole = links.length === 1 && tidy(cellText(links[0])) === text;
            for (let i = 0; i < h; i++) for (let j = 0; j < w; j++) {
                d[r + i][c + j] = '';
                // 橫跨多欄的格子看不出是哪一欄隱藏
                if (w === 1) seen[r + i][c + j] = !isGone(cell);
            }
            d[r][c] = whole ? linkHtml(links[0].getAttribute('href'), text) : textToHtml(text);
            // 文字太長蓋到旁邊的空格時，Excel 也會寫 colspan，但不是真的合併
            const fake = /mso-ignore\s*:\s*colspan/i.test(cell.getAttribute('style') || '');
            if ((w > 1 && !fake) || h > 1) m.push({ r, c, h, w: fake ? 1 : w });
            c += w;
        }
    });
    const C = Math.max(0, ...d.map(row => row.length));
    if (!C) return null;
    d.forEach(row => { for (let c = 0; c < C; c++) row[c] ??= ''; });
    const goneRows = rows.map((row, r) => isGone(row) ? r : -1).filter(r => r >= 0);
    const live = rows.map((_, r) => r).filter(r => !goneRows.includes(r));
    const goneColumns = d[0].map((_, c) => c).filter(c =>
        live.some(r => seen[r][c] === false) && live.every(r => !seen[r][c]));
    return dropHidden({ d, m }, goneRows, goneColumns);
}

function readText(source) {
    const text = source.replace(/\r\n?/g, '\n').replace(/\n$/, '');
    if (!/[\t\n]/.test(text)) return null;
    const rows = [[]];
    for (let i = 0; i <= text.length;) {
        // 格子裡有換行時，Excel 會用引號包起來
        const quoted = text[i] === '"' && /^"((?:[^"]|"")*)"(?=[\t\n]|$)/.exec(text.slice(i));
        let value;
        if (quoted && /[\t\n]/.test(quoted[1])) {
            value = quoted[1].replace(/""/g, '"');
            i += quoted[0].length;
        } else {
            const end = text.slice(i).search(/[\t\n]/);
            value = end < 0 ? text.slice(i) : text.slice(i, i + end);
            i += value.length;
        }
        rows.at(-1).push(textToHtml(value.trim()));
        if (i >= text.length) break;
        if (text[i] === '\n') rows.push([]);
        i++;
    }
    const C = Math.max(...rows.map(row => row.length));
    rows.forEach(row => { while (row.length < C) row.push(''); });
    return { d: rows, m: [] };
}

/* 只有一格時回傳 null，照一般文字貼上 */
export function readClipboard(data) {
    const html = data.getData('text/html');
    const table = (html && /<table/i.test(html) && readHtml(html)) || readText(data.getData('text/plain'));
    if (!table) return null;
    const cells = table.d.length * table.d[0].length;
    const [m] = table.m;
    return cells === 1 || (m && m.h * m.w === cells) ? null : table;
}

/* ---------- 解壓縮 .xlsx ---------- */
async function openZip(file) {
    if (file.size > maxFileBytes) throw new ImportError('檔案超過 10 MB，請只留下要放在網頁的工作表');
    const bytes = new Uint8Array(await file.arrayBuffer());
    const view = new DataView(bytes.buffer);
    if (bytes.length > 8 && view.getUint32(0) === 0xd0cf11e0) {
        throw new ImportError('不支援舊版 .xls 或有密碼的檔案，請在 Excel 另存成沒有密碼的 .xlsx');
    }
    const broken = () => new ImportError('這不是 Excel 檔案，請選擇 .xlsx');
    let end = bytes.length - 22;
    while (end >= 0 && view.getUint32(end, true) !== 0x06054b50) end--;
    if (end < 0) throw broken();
    const parts = new Map();
    let p = view.getUint32(end + 16, true);
    for (let i = view.getUint16(end + 10, true); i > 0; i--) {
        if (p + 46 > bytes.length || view.getUint32(p, true) !== 0x02014b50) throw broken();
        const nameLength = view.getUint16(p + 28, true);
        parts.set(new TextDecoder().decode(bytes.subarray(p + 46, p + 46 + nameLength)).replace(/^\//, '').toLowerCase(), {
            method: view.getUint16(p + 10, true), size: view.getUint32(p + 20, true), start: view.getUint32(p + 42, true)
        });
        p += 46 + nameLength + view.getUint16(p + 30, true) + view.getUint16(p + 32, true);
    }
    return async name => {
        const part = parts.get(name.toLowerCase());
        if (!part) return null;
        const start = part.start + 30 + view.getUint16(part.start + 26, true) + view.getUint16(part.start + 28, true);
        const raw = bytes.subarray(start, start + part.size);
        let text;
        if (part.method === 0) {
            text = new TextDecoder().decode(raw);
        } else if (part.method === 8) {
            const reader = new Blob([raw]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
            const decoder = new TextDecoder();
            let total = 0;
            text = '';
            for (let step = await reader.read(); !step.done; step = await reader.read()) {
                total += step.value.length;
                if (total > maxPartBytes) {
                    reader.cancel();
                    throw new ImportError('檔案內容太大，請只留下要放在網頁的工作表');
                }
                text += decoder.decode(step.value, { stream: true });
            }
            text += decoder.decode();
        } else {
            throw broken();
        }
        const xml = new DOMParser().parseFromString(text, 'application/xml');
        if (xml.getElementsByTagName('parsererror').length) throw broken();
        return xml;
    };
}

/* ---------- 數字與日期格式 ---------- */
const builtInFormats = {
    1: '0', 2: '0.00', 3: '#,##0', 4: '#,##0.00', 9: '0%', 10: '0.00%', 11: '0.00E+00',
    14: 'yyyy/m/d', 15: 'd-mmm-yy', 16: 'd-mmm', 17: 'mmm-yy', 18: 'h:mm AM/PM', 19: 'h:mm:ss AM/PM', 20: 'h:mm',
    21: 'h:mm:ss', 22: 'yyyy/m/d h:mm', 27: '[$-404]e/m/d', 28: '[$-404]e"年"m"月"d"日"', 29: '[$-404]e"年"m"月"d"日"',
    30: 'm/d/yy', 31: 'yyyy"年"m"月"d"日"', 32: 'hh"時"mm"分"', 33: 'hh"時"mm"分"ss"秒"',
    34: '上午/下午hh"時"mm"分"', 35: '上午/下午hh"時"mm"分"ss"秒"', 36: '[$-404]e/m/d',
    37: '#,##0;-#,##0', 38: '#,##0;-#,##0', 39: '#,##0.00;-#,##0.00', 40: '#,##0.00;-#,##0.00',
    45: 'mm:ss', 46: '[h]:mm:ss', 47: 'mm:ss.0', 48: '0.0E+0', 50: '[$-404]e/m/d', 51: '[$-404]e"年"m"月"d"日"',
    52: '上午/下午hh"時"mm"分"', 53: '上午/下午hh"時"mm"分"ss"秒"', 54: '[$-404]e"年"m"月"d"日"',
    55: '上午/下午hh"時"mm"分"', 56: '上午/下午hh"時"mm"分"ss"秒"', 57: '[$-404]e/m/d', 58: '[$-404]e"年"m"月"d"日"'
};
const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const days = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

const general = value => Number.isInteger(value) && Math.abs(value) < 1e15 ? String(value) : String(Number(value.toPrecision(11)));
const round = (value, digits) => {
    const text = String(Number(value.toPrecision(15)));
    return text.includes('e') ? value.toFixed(digits) : Number(`${Math.round(Number(`${text}e${digits}`))}e-${digits}`).toFixed(digits);
};
// 切成「照抄的文字」與「格式符號」
const tokenize = code => [...code.matchAll(/"([^"]*)"|\\(.)|_.|\*.|\[([^\]]*)\]|(AM\/PM|A\/P|上午\/下午)|(General|G\/通用格式)|(e[+-]0+)|(\.0+)(?=[^0#?]|$)|([ymdhsegab]+)|([0#?.,]+)|(.)/gis)]
    .map(([all, quoted, escaped, bracket, ampm, plain, power, fraction, date, digits, other]) => {
        if (quoted !== undefined || escaped !== undefined) return { text: quoted ?? escaped };
        if (bracket !== undefined) {
            const currency = /^\$([^-]*)/.exec(bracket);
            if (currency) return { text: currency[1], taiwan: /-(\w*404)$/i.test(bracket) };
            return /^(h+|m+|s+)$/i.test(bracket) ? { date: bracket.toLowerCase(), total: true } : { text: '' };
        }
        if (all[0] === '_') return { text: ' ' };
        if (all[0] === '*') return { text: '' };
        if (ampm) return { ampm };
        if (plain) return { plain: true };
        if (power) return { power };
        if (fraction) return { digits: fraction };
        if (date) return { date: date.toLowerCase() };
        return digits ? { digits } : { text: other };
    });

function formatDate(serial, tokens, base1904) {
    let value = base1904 ? serial + 1462 : serial;
    if (value < 0) return null;
    // Excel 把 1900 年當成閏年，3 月 1 日以前要多算一天
    if (value < 60) value++;
    const fraction = tokens.some(token => /^\.0+$/.test(token.digits || ''));
    const time = new Date(Math.round((value - 25569) * 86400 * (fraction ? 1000 : 1)) * (fraction ? 1 : 1000));
    const y = time.getUTCFullYear();
    const h = time.getUTCHours();
    const half = tokens.some(token => token.ampm);
    const taiwan = tokens.some(token => token.taiwan);
    const pad = (number, length) => String(number).padStart(length, '0');
    const list = tokens.flatMap(token => token.date && !token.total
        ? token.date.match(/(.)\1*/g).map(date => ({ date })) : [token]);
    const parts = list.filter(token => token.date);
    return list.map(token => {
        if (token.ampm) {
            const [am, pm] = token.ampm.split('/');
            return h < 12 ? am : pm;
        }
        if (!token.date) return /^\.0+$/.test(token.digits || '')
            ? `.${pad(time.getUTCMilliseconds(), 3).slice(0, token.digits.length - 1)}` : token.digits || token.text || '';
        const n = token.date.length;
        if (token.total) {
            const seconds = Math.round(serial * 86400);
            return pad(Math.floor(seconds / { h: 3600, m: 60, s: 1 }[token.date[0]]), n);
        }
        const i = parts.indexOf(token);
        switch (token.date[0]) {
            case 'y': return n > 2 ? pad(y, 4) : pad(y % 100, 2);
            case 'e': return String(taiwan ? y - 1911 : y);
            case 'g': return taiwan ? n > 2 ? '中華民國' : '民國' : '';
            case 'b': return n > 2 ? String(y + 543) : pad((y + 543) % 100, 2);
            case 'd': return n < 3 ? pad(time.getUTCDate(), n) : n === 3
                ? days[time.getUTCDay()].slice(0, 3) : days[time.getUTCDay()];
            case 'a': return n > 2 ? `${n > 3 ? '星期' : ''}${'日一二三四五六'[time.getUTCDay()]}` : token.date;
            case 'h': return pad(half ? h % 12 || 12 : h, Math.min(n, 2));
            case 's': return pad(time.getUTCSeconds(), Math.min(n, 2));
            // m 在時的後面或秒的前面是分，其他是月
            default: return parts[i - 1]?.date[0] === 'h' || parts[i + 1]?.date[0] === 's'
                ? pad(time.getUTCMinutes(), Math.min(n, 2))
                : n < 3 ? pad(time.getUTCMonth() + 1, n) : months[time.getUTCMonth()].slice(0, n === 3 ? 3 : n === 5 ? 1 : undefined);
        }
    }).join('');
}

export function formatNumber(value, code, base1904 = false) {
    if (!code || /^(general|@)$/i.test(code)) return general(value);
    const sections = code.match(/(?:"[^"]*"|\\.|\[[^\]]*\]|[^;])+|(?<=;)(?=;|$)/g) || [code];
    // 用條件分段的格式很少見，直接顯示數字，避免套錯
    if (/\[[<>=]/.test(code)) return general(value);
    const own = value < 0 && sections.length > 1;
    const section = own ? sections[1] : value === 0 && sections.length > 2 ? sections[2] : sections[0];
    const tokens = tokenize(section);
    if (tokens.some(token => token.date)) return formatDate(value, tokens, base1904) ?? general(value);

    const sign = value < 0 && !own ? '-' : '';
    let number = Math.abs(value);
    if (tokens.some(token => token.plain)) {
        return sign + tokens.map(token => token.plain ? general(number) : token.text || '').join('').trim();
    }
    const holders = tokens.filter(token => token.digits);
    if (!holders.length) return (tokens.some(token => token.text) ? sign : '') + tokens.map(token => token.text || '').join('').trim();
    // 分數格式（# ?/?）直接顯示數字
    if (/[?#0]\s*\/\s*[?#0\d]/.test(section)) return general(value);
    const pattern = holders.map(token => token.digits).join('');
    number *= 100 ** tokens.filter(token => token.text === '%').length;
    const thousands = /[0#?],+[0#?]/.test(pattern);
    number /= 1000 ** (/(,+)(?:\.|$)/.exec(pattern)?.[1].length || 0);
    const power = tokens.find(token => token.power);
    let exponent = 0;
    if (power && number) {
        exponent = Math.floor(Math.log10(number));
        number /= 10 ** exponent;
    }
    const [whole, decimals = ''] = pattern.replace(/,/g, '').split('.');
    let [a, b = ''] = round(number, decimals.length).split('.');
    while (b && !/0/.test(decimals[b.length - 1]) && b.endsWith('0')) b = b.slice(0, -1);
    a = a.replace(/^0+/, '').padStart((whole.match(/0/g) || []).length, '0');

    // 數字中間夾文字（如電話 0000-000000）時，由右往左填
    const wholeHolders = [];
    for (const token of holders) {
        wholeHolders.push(token);
        if (token.digits.includes('.')) break;
    }
    const fill = new Map(holders.map(token => [token, '']));
    if (wholeHolders.length > 1 && !thousands) {
        let left = a;
        [...wholeHolders].reverse().forEach((token, i, list) => {
            const size = token.digits.replace(/\..*|,/g, '').length;
            const cut = i === list.length - 1 ? 0 : Math.max(0, left.length - size);
            fill.set(token, left.slice(cut));
            left = left.slice(0, cut);
        });
        if (b) fill.set(wholeHolders.at(-1), `${fill.get(wholeHolders.at(-1))}.${b}`);
    } else {
        if (thousands) a = a.replace(/\B(?=(\d{3})+$)/g, ',');
        fill.set(holders[0], b ? `${a}.${b}` : a);
    }
    const text = tokens.map(token => token.digits ? fill.get(token)
        : token.power ? `E${exponent < 0 ? '-' : token.power[1] === '+' ? '+' : ''}${String(Math.abs(exponent)).padStart(token.power.length - 2, '0')}`
            : token.text || '').join('').trim();
    return /[1-9]/.test(a + b) ? sign + text : text;
}

/* ---------- 讀取活頁簿 ---------- */
const all = (node, name) => node ? [...node.getElementsByTagNameNS('*', name)] : [];
const isOn = value => value === '1' || value === 'true';
const relationId = element => [...element.attributes].find(attribute =>
    attribute.localName === 'id' && attribute.prefix)?.value;
const joinPath = (base, target) => target.startsWith('/') ? target.slice(1)
    : new URL(target, `http://x/${base}`).pathname.slice(1);
const unescapeText = text => text.replace(/_x([0-9a-f]{4})_/gi, (_, code) => String.fromCharCode(parseInt(code, 16)));
// rPh 是注音，不是內容
const stringOf = node => unescapeText(all(node, 't').filter(part => part.parentElement.localName !== 'rPh')
    .map(part => part.textContent).join('')).replace(/\r\n?/g, '\n').trim();
const position = reference => {
    const [, letters, row] = /^\$?([A-Z]+)\$?(\d+)$/i.exec(reference) || [];
    return letters ? [row - 1, [...letters.toUpperCase()].reduce((sum, letter) => sum * 26 + letter.charCodeAt(0) - 64, 0) - 1] : null;
};
const area = reference => {
    const [start, end = start] = reference.split(':');
    const a = position(start);
    const b = position(end);
    return a && b && { r: a[0], c: a[1], h: b[0] - a[0] + 1, w: b[1] - a[1] + 1 };
};
async function relations(part, path) {
    const cut = path.lastIndexOf('/') + 1;
    const xml = await part(`${path.slice(0, cut)}_rels/${path.slice(cut)}.rels`);
    return new Map(all(xml, 'Relationship').map(node => [node.getAttribute('Id'), {
        type: node.getAttribute('Type') || '',
        external: node.getAttribute('TargetMode') === 'External',
        target: node.getAttribute('Target') || ''
    }]));
}

export async function openWorkbook(file) {
    const part = await openZip(file);
    const root = [...(await relations(part, '')).values()].find(item => item.type.endsWith('/officeDocument'));
    const path = joinPath('', root?.target || 'xl/workbook.xml');
    const workbook = await part(path);
    if (!workbook) throw new ImportError('這不是 Excel 檔案，請選擇 .xlsx');
    const links = await relations(part, path);
    const related = async type => {
        const item = [...links.values()].find(link => link.type.endsWith(`/${type}`));
        return item ? part(joinPath(path, item.target)) : null;
    };
    const sheets = all(workbook, 'sheet').map(node => ({
        name: node.getAttribute('name') || '', hidden: /hidden/i.test(node.getAttribute('state') || ''), link: links.get(relationId(node))
    })).filter(sheet => !sheet.hidden && sheet.link?.type.endsWith('/worksheet'));
    if (!sheets.length) throw new ImportError('檔案裡沒有可以匯入的工作表');

    let shared = null;
    let formats = null;
    const prepare = async () => {
        if (shared) return;
        const styles = await related('styles');
        const custom = new Map(all(styles, 'numFmt').map(node => [node.getAttribute('numFmtId'), node.getAttribute('formatCode')]));
        formats = all(all(styles, 'cellXfs')[0], 'xf').map(node => {
            const id = node.getAttribute('numFmtId');
            return custom.get(id) ?? builtInFormats[id] ?? '';
        });
        shared = all(await related('sharedStrings'), 'si').map(stringOf);
    };
    const base1904 = isOn(all(workbook, 'workbookPr')[0]?.getAttribute('date1904'));

    const read = async sheet => {
        await prepare();
        const sheetPath = joinPath(path, sheet.link.target);
        const xml = await part(sheetPath);
        if (!xml) throw new ImportError('讀不到這個工作表');
        const cells = new Map();
        const hiddenRows = new Set();
        let uncalculated = 0;
        let r = -1;
        for (const row of all(xml, 'row')) {
            r = row.hasAttribute('r') ? row.getAttribute('r') - 1 : r + 1;
            if (isOn(row.getAttribute('hidden'))) hiddenRows.add(r);
            let c = -1;
            for (const cell of all(row, 'c')) {
                c = position(cell.getAttribute('r') || '')?.[1] ?? c + 1;
                const type = cell.getAttribute('t') || 'n';
                const raw = all(cell, 'v')[0]?.textContent ?? '';
                let text = '';
                if (type === 'inlineStr') text = stringOf(all(cell, 'is')[0]);
                else if (type === 's') text = shared[+raw] ?? '';
                else if (type === 'str') text = unescapeText(raw).trim();
                else if (type === 'b') text = raw === '1' ? 'TRUE' : 'FALSE';
                else if (type === 'e' || type === 'd') text = raw;
                else if (raw !== '') text = formatNumber(Number(raw), formats[+cell.getAttribute('s')], base1904);
                if (!raw && type !== 'inlineStr' && type !== 'str' && all(cell, 'f').length) uncalculated++;
                if (text) cells.set(`${r},${c}`, text);
            }
        }
        const merges = all(xml, 'mergeCell').map(node => area(node.getAttribute('ref') || '')).filter(Boolean);
        const covered = (row, column) => merges.find(m => row >= m.r && row < m.r + m.h && column >= m.c && column < m.c + m.w);

        // 只取有內容的範圍，四周的空白不帶入
        const used = [...cells.keys()].map(key => key.split(',').map(Number)).map(([row, column]) => {
            const m = covered(row, column);
            return m || { r: row, c: column, h: 1, w: 1 };
        });
        if (!used.length) throw new ImportError(uncalculated ? '公式還沒有計算結果，請用 Excel 開啟並存檔後再匯入' : '這個工作表沒有內容');
        const edge = (list, first, better) => list.reduce((value, item) => better(value, item), first);
        const top = edge(used, Infinity, (value, m) => Math.min(value, m.r));
        const left = edge(used, Infinity, (value, m) => Math.min(value, m.c));
        const R = edge(used, 0, (value, m) => Math.max(value, m.r + m.h)) - top;
        const C = edge(used, 0, (value, m) => Math.max(value, m.c + m.w)) - left;

        const hiddenColumns = new Set();
        for (const node of all(xml, 'col')) {
            if (!isOn(node.getAttribute('hidden'))) continue;
            const last = Math.min(left + C, +node.getAttribute('max'));
            for (let c = Math.max(left + 1, +node.getAttribute('min')); c <= last; c++) hiddenColumns.add(c - 1 - left);
        }
        const goneRows = [...hiddenRows].map(row => row - top).filter(row => row >= 0 && row < R);
        const size = (R - goneRows.length) * (C - hiddenColumns.size);
        if (size > maxCells || R * C > maxCells * 40) {
            throw new ImportError(`這個工作表有 ${R - goneRows.length} 列 ${C - hiddenColumns.size} 欄，超過 ${maxCells} 格。請只複製需要的範圍，再貼到表格`);
        }
        if (!size) throw new ImportError('這個工作表的內容都已隱藏');

        const addresses = await relations(part, sheetPath);
        const hyperlinks = new Map();
        for (const node of all(xml, 'hyperlink')) {
            const link = addresses.get(relationId(node));
            const range = area(node.getAttribute('ref') || '');
            if (!link?.external || !range || range.h * range.w > maxCells) continue;
            for (let i = 0; i < range.h; i++) for (let j = 0; j < range.w; j++) hyperlinks.set(`${range.r + i},${range.c + j}`, link.target);
        }
        const d = Array.from({ length: R }, (_, i) => Array.from({ length: C }, (_, j) => {
            const key = `${top + i},${left + j}`;
            const m = covered(top + i, left + j);
            if (m && (m.r !== top + i || m.c !== left + j)) return '';
            return cells.has(key) ? linkHtml(hyperlinks.get(key), cells.get(key)) : '';
        }));
        const m = merges.map(item => ({ ...item, r: item.r - top, c: item.c - left }))
            .filter(item => item.r >= 0 && item.c >= 0 && item.r + item.h <= R && item.c + item.w <= C && item.h * item.w > 1);
        return { ...dropHidden({ d, m }, goneRows, hiddenColumns), skipped: goneRows.length + hiddenColumns.size > 0, uncalculated };
    };
    return { sheets, read };
}
