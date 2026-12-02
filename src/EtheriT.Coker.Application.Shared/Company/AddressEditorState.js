// Shared by MVC and Vue; country metadata is supplied by the common server model.
(function (root) {
    "use strict";
    const names = ["Address", "AddressCountry", "AddressRegion", "AddressLocality", "PostalCode", "StreetAddress"];
    const labels = { AddressRegion: "州／省", AddressLocality: "城市", PostalCode: "郵遞區號", StreetAddress: "詳細地址" };
    function regionOptions(country, options) {
        return country === "TW" ? Object.keys(options?.Taiwan || {}) : (options?.Regions?.[country] || []);
    }
    function countryLabel(code, fallback, displayNames) {
        return displayNames?.Countries?.[code] || fallback;
    }
    function regionLabel(country, value, displayNames) {
        return displayNames?.Regions?.[country]?.[value] || value;
    }
    function read(source) {
        const value = {};
        names.forEach(name => value[name] = String(source?.[name] ?? source?.[name[0].toLowerCase() + name.slice(1)] ?? ""));
        value.AddressCountry = value.AddressCountry.trim().toUpperCase();
        return value;
    }
    function layout(value, options) {
        const rule = options?.Rules?.[value.AddressCountry];
        const fields = (rule?.Fields || [{ Name: "StreetAddress", Label: "完整地址" }]).map(field => ({ ...field }));
        if (regionOptions(value.AddressCountry, options).length && !fields.some(field => field.Name === "AddressRegion")) {
            fields.unshift({ Name: "AddressRegion", Label: "行政區" });
        }
        Object.keys(labels).forEach(name => {
            if (value[name] && !fields.some(field => field.Name === name)) fields.push({ Name: name, Label: labels[name] });
        });
        return fields;
    }
    function format(value, options, includeCountry = true) {
        if (!value.AddressCountry) return value.Address;
        const order = value.AddressCountry === "TW"
            ? ["PostalCode", "AddressRegion", "AddressLocality", "StreetAddress"]
            : [...new Set([...(options?.Rules?.[value.AddressCountry]?.Fields || [{ Name: "StreetAddress" }])
                .map(field => field.Name), ...Object.keys(labels)])];
        return [includeCountry && value.AddressCountry !== "TW" ? value.AddressCountry : "", ...order.map(name => value[name])]
            .filter(part => part && part.trim()).join(" ");
    }
    function parseTaiwan(address, taiwan) {
        const original = String(address || "");
        const postal = original.match(/^[0-9]{3}(?:[0-9]{3}|[0-9]{2})?\s*/);
        const remainder = (postal ? original.slice(postal[0].length) : original).trim();
        const normalize = text => text.replace(/台/g, "臺");
        const region = Object.keys(taiwan || {}).find(name => normalize(remainder).startsWith(name));
        if (!region) return null;
        const local = remainder.slice(region.length).trimStart();
        const locality = Object.keys(taiwan[region]).find(name => normalize(local).startsWith(name));
        if (!locality) return null;
        return { AddressRegion: region, AddressLocality: locality,
            PostalCode: postal ? postal[0].trim() : taiwan[region][locality], StreetAddress: local.slice(locality.length).trimStart() };
    }
    function createState(initial, initialOptions) {
        let current = read(initial);
        let options = initialOptions || {};
        let drafts = new Map();
        return {
            get: () => ({ ...current }),
            configure: next => { options = next || {}; },
            layout: () => layout(current, options),
            format: () => format(current, options),
            set: source => { current = read(source); drafts = new Map(); return { ...current }; },
            update: patch => {
                names.forEach(name => { if (Object.prototype.hasOwnProperty.call(patch, name)) current[name] = String(patch[name] ?? ""); });
                return { ...current };
            },
            switchCountry: country => {
                const next = String(country || "").trim().toUpperCase();
                if (next === current.AddressCountry) return { ...current };
                drafts.set(current.AddressCountry, { ...current });
                current = drafts.has(next) ? { ...drafts.get(next) }
                    : read({ AddressCountry: next, Address: next ? "" : format(current, options, false) });
                return { ...current };
            }
        };
    }
    root.CokerAddressRules = { names, read, regionOptions, countryLabel, regionLabel, layout, format, parseTaiwan, createState };
})(globalThis);
