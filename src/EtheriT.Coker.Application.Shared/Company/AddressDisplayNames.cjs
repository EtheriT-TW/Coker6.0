// Build-time only: CLDR owns the translations; OpenCC normalizes inherited zh text to zh-TW.
// No customer data is read and no network request is made by this module.
const path = require("node:path");
const { createRequire } = require("node:module");

function buildDisplayNames(cldr, convert) {
    const territoryNames = cldr.extractTerritoryDisplayNames("zh_Hant");
    // CLDR explicitly parents zh_Hant to root, not zh. Merge zh intentionally,
    // then prefer actual zh_Hant translations and convert remaining text below.
    const subdivisionNames = {
        ...cldr.extractSubdivisionDisplayNames("zh"),
        ...cldr.extractSubdivisionDisplayNames("zh_Hant")
    };
    if (Object.keys(subdivisionNames).length < 1000) {
        throw new Error("CLDR 中文行政區資料不完整，已停止產生地址資產，避免靜默退回全英文選單。");
    }
    const aliases = cldr.extractSubdivisionAliases();
    const result = { Locale: "zh-Hant", Countries: {}, Regions: {}, RegionOptions: {} };
    for (const [code, name] of Object.entries(territoryNames)) {
        if (/^[A-Z]{2}$/.test(code)) result.Countries[code] = convert(territoryNames[code + "-alt-short"] || name);
    }
    function subdivisionLabel(code) {
        const visited = new Set();
        let key = code.toLowerCase().replace(/-/g, "");
        while (key && !visited.has(key)) {
            visited.add(key);
            if (subdivisionNames[key]) return convert(subdivisionNames[key]);
            const replacement = aliases[key]?.replacement;
            // A split into multiple regions cannot be safely translated as a single choice.
            if (!replacement || /\s/.test(replacement)) return null;
            if (/^[A-Z]{2}$/.test(replacement)) return result.Countries[replacement] || null;
            key = replacement.toLowerCase();
        }
        return null;
    }
    const english = cldr.extractSubdivisionDisplayNames("en");
    const englishCountries = cldr.extractTerritoryDisplayNames("en");
    const groups = cldr.extractSubdivisionContainmentGroups();
    for (const code of Object.keys(result.Countries)) {
        result.Regions[code] = {};
        result.RegionOptions[code] = [];
        for (const key of groups[code]?.contains || []) {
            const name = english[key] || englishCountries[aliases[key]?.replacement] || key;
            result.RegionOptions[code].push(name);
            result.Regions[code][name] = subdivisionLabel(key) || name;
        }
        result.RegionOptions[code] = [...new Set(result.RegionOptions[code])];
    }
    return result;
}

function createDisplayNames(projectDirectory) {
    const localRequire = createRequire(path.join(projectDirectory, "package.json"));
    const cldr = localRequire("cldr");
    const OpenCC = localRequire("opencc-js");
    return buildDisplayNames(cldr, OpenCC.Converter({ from: "cn", to: "tw" }));
}

module.exports = { createDisplayNames, buildDisplayNames };
