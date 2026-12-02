// Independent in-memory contract runner. No database, browser, network or output files.
// Run manually: node scripts/check-address-state.cjs
const assert = require("node:assert/strict");
require("../../EtheriT.Coker.Application.Shared/Company/AddressEditorState.js");
const rules = globalThis.CokerAddressRules;
const options = { Rules: { CN: { Fields: [{ Name: "AddressRegion", Label: "省" }, { Name: "StreetAddress", Label: "詳細地址" }] } } };
const original = { AddressCountry: "TW", AddressRegion: "新竹縣", AddressLocality: "竹北市", PostalCode: "302001", StreetAddress: "縣政十三路19號" };
const state = rules.createState(original, options);
const china = state.switchCountry("CN");
assert.equal(china.AddressRegion, "");
assert.equal(china.StreetAddress, "");
state.update({ AddressRegion: "浙江省", StreetAddress: "測試路1號" });
assert.deepEqual(state.switchCountry("TW"), rules.read(original));
state.update({ StreetAddress: "縣政十三路21號" });
assert.equal(state.switchCountry("CN").StreetAddress, "測試路1號");
assert.equal(state.switchCountry("TW").StreetAddress, "縣政十三路21號");
for (let i = 0; i < 3; i++) { state.switchCountry("CN"); state.switchCountry("TW"); }
assert.equal(state.get().PostalCode, "302001");
assert.equal(state.get().StreetAddress, "縣政十三路21號");
const raw = state.switchCountry("");
assert.equal(raw.Address, "302001 新竹縣 竹北市 縣政十三路21號");
state.update({ Address: "使用者手填的完整地址" });
state.switchCountry("CN");
assert.equal(state.switchCountry("").Address, "使用者手填的完整地址");
state.set({ AddressCountry: "TW", StreetAddress: "另一筆公司" });
assert.equal(state.switchCountry("CN").StreetAddress, "");
const copy = state.get(); copy.StreetAddress = "不能改到內部草稿";
assert.equal(state.get().StreetAddress, "");
assert.deepEqual(rules.parseTaiwan("302新竹縣竹北市路名 A 棟", { 新竹縣: { 竹北市: "302" } }), {
    AddressRegion: "新竹縣", AddressLocality: "竹北市", PostalCode: "302", StreetAddress: "路名 A 棟"
});
assert.equal(rules.parseTaiwan("Unknown overseas address", { 新竹縣: { 竹北市: "302" } }), null);
console.log("Address state contracts passed in memory; no browser or SQL validation.");
