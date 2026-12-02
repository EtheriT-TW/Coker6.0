// Run manually after dependencies are installed; no browser, SQL, network or output files.
const assert = require("node:assert/strict");
const path = require("node:path");
const { createDisplayNames } = require("../../EtheriT.Coker.Application.Shared/Company/AddressDisplayNames.cjs");
require("../../EtheriT.Coker.Application.Shared/Company/AddressEditorState.js");
const displayNames = createDisplayNames(path.resolve(__dirname, ".."));
const rules = globalThis.CokerAddressRules;
assert.equal(displayNames.Locale, "zh-Hant");
assert.equal(rules.countryLabel("DE", "Deutschland", displayNames), "德國");
assert.equal(rules.countryLabel("BE", "Belgien", displayNames), "比利時");
assert.equal(rules.regionLabel("CN", "Hainan", displayNames), "海南省");
assert.equal(rules.regionLabel("CN", "Chongqing", displayNames), "重慶市");
assert.equal(rules.regionLabel("CN", "Heilongjiang", displayNames), "黑龍江省");
assert.equal(rules.regionLabel("__missing", "Custom Region", displayNames), "Custom Region");
assert.equal(rules.countryLabel("__missing", "Original Country", displayNames), "Original Country");
const saved = rules.read({ AddressCountry: "CN", AddressRegion: "Hainan" });
rules.regionLabel(saved.AddressCountry, saved.AddressRegion, displayNames);
assert.equal(saved.AddressRegion, "Hainan");
console.log("Actual CLDR/OpenCC display-name contracts passed; no stored address values changed.");
