// Run manually after dependencies are installed: node scripts/check-address-regions.cjs
// Uses the actual package dataset; no network, database, browser or output files.
const assert = require("node:assert/strict");
const path = require("node:path");
const { createDisplayNames } = require("../../EtheriT.Coker.Application.Shared/Company/AddressDisplayNames.cjs");
const catalog = createDisplayNames(path.resolve(__dirname, ".."));
const taiwan = require("../../EtheriT.Coker.Application.Shared/Company/TaiwanAddress.json");
require("../../EtheriT.Coker.Application.Shared/Company/AddressEditorState.js");
const rules = globalThis.CokerAddressRules;
const index = catalog.RegionOptions;
assert.ok(Object.keys(catalog.Countries).length > 200, "Expected the actual international dataset.");
for (const [country, minimum] of [["CN", 20], ["US", 50], ["JP", 40]]) {
    const options = rules.regionOptions(country, { Regions: index });
    assert.ok(options.length >= minimum, country + " regions must come from package data.");
    assert.equal(options.length, new Set(options).size);
}
assert.deepEqual(rules.regionOptions("TW", { Taiwan: taiwan, Regions: index }), Object.keys(taiwan));
assert.deepEqual(rules.regionOptions("ZZ", { Regions: index }), []);
const uk = rules.layout(rules.read({ AddressCountry: "GB" }), { Regions: index, Rules: {
    GB: { Fields: [{ Name: "StreetAddress", Label: "詳細地址" }, { Name: "AddressLocality", Label: "城市" }] }
} });
assert.ok(uk.some(field => field.Name === "AddressRegion"), "Package regions should be available as an optional field.");
console.log("Actual CLDR contracts passed in memory; no browser or SQL validation.");
