<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from "vue";
import type { DirectiveBinding } from "vue";
import { api } from "@/core/coker";
import type { CompanyAddressForm } from "@/types/customer";
import "../../../../EtheriT.Coker.Application.Shared/Company/AddressEditorState.js";
import "../../../../EtheriT.Coker.Application.Shared/Company/AddressSelect.js";

const addressSelects = new WeakMap<HTMLSelectElement, ReturnType<typeof CokerAddressSelect>>();
function syncAddressSelect(el: HTMLSelectElement, binding: DirectiveBinding<string>): void {
    // v-model applies select values in its own mounted/updated hooks. Wait for
    // those hooks and async option rendering before reading the selected label.
    void nextTick(() => {
        const editor = addressSelects.get(el);
        if (!editor) return;
        el.value = binding.value ?? "";
        editor.refresh();
    });
}
const vAddressSearch = {
    mounted(el: HTMLSelectElement, binding: DirectiveBinding<string>) {
        addressSelects.set(el, CokerAddressSelect(el));
        syncAddressSelect(el, binding);
    },
    updated: syncAddressSelect,
    beforeUnmount(el: HTMLSelectElement) { addressSelects.get(el)?.destroy(); addressSelects.delete(el); }
};

const props = defineProps<{ model: CompanyAddressForm }>();
type Configuration = { Countries: Record<string, string>; Taiwan: Record<string, Record<string, string>>;
    DisplayNames: typeof __COKER_ADDRESS_DISPLAY_NAMES__;
    Regions: Record<string, string[]>;
    Rules: Record<string, { Fields: { Name: string; Label: string }[]; PostalExample: string }> };
const regionIndex = __COKER_ADDRESS_DISPLAY_NAMES__.RegionOptions;
const configuration = ref<Configuration>({ Countries: {}, Taiwan: {}, Rules: {}, Regions: regionIndex,
    DisplayNames: __COKER_ADDRESS_DISPLAY_NAMES__ });
const state = CokerAddressRules.createState(props.model);
const loadError = ref(false);
const country = computed(() => props.model.AddressCountry);
const taiwan = computed(() => country.value === "TW");
const counties = computed(() => CokerAddressRules.regionOptions(country.value, configuration.value));
const manualRegion = ref(false);
const useRegionSelect = computed(() => !manualRegion.value && counties.value.length > 0 &&
    (!props.model.AddressRegion || counties.value.includes(props.model.AddressRegion)));
const towns = computed(() => Object.keys(configuration.value.Taiwan[props.model.AddressRegion] ?? {}));
const fields = computed(() => CokerAddressRules.layout(props.model, configuration.value));
const visible = (name: string) => fields.value.some(field => field.Name === name);
const label = (name: string) => fields.value.find(field => field.Name === name)?.Label ?? "";
const order = (name: string) => fields.value.findIndex(field => field.Name === name);
const countryLabel = (code: string, fallback: string) => CokerAddressRules.countryLabel(code, fallback, configuration.value.DisplayNames);
const regionLabel = (value: string) => CokerAddressRules.regionLabel(country.value, value, configuration.value.DisplayNames);
watch(() => props.model, model => { manualRegion.value = false; state.set(model); });

function changeCountry(): void {
    manualRegion.value = false;
    const next = country.value;
    state.update({ ...props.model, AddressCountry: state.get().AddressCountry });
    Object.assign(props.model, state.switchCountry(next));
}
function changeRegion(): void {
    if (props.model.AddressRegion === "__address_manual__") {
        props.model.AddressRegion = state.get().AddressRegion;
        manualRegion.value = true;
        return;
    }
    props.model.AddressLocality = props.model.PostalCode = "";
    state.update(props.model);
}
function changeLocality(): void {
    props.model.PostalCode = configuration.value.Taiwan[props.model.AddressRegion]?.[props.model.AddressLocality] ?? "";
}
function townLabel(name: string): string {
    const code = name === props.model.AddressLocality && props.model.PostalCode
        ? props.model.PostalCode : configuration.value.Taiwan[props.model.AddressRegion]?.[name] ?? "";
    return code + " " + name;
}
onMounted(async () => {
    try {
        const result = await api.get<Omit<Configuration, "Regions" | "DisplayNames">>("/api/companies/address-options");
        configuration.value = { ...result, Countries: __COKER_ADDRESS_DISPLAY_NAMES__.Countries, Regions: regionIndex, DisplayNames: __COKER_ADDRESS_DISPLAY_NAMES__ };
        state.configure(configuration.value);
    } catch { loadError.value = true; }
});
</script>

<template>
    <div class="form-grid form-grid-4 company-address-grid">
        <div class="form-field form-field-wide" style="order:-1">
            <label>
                <span>國家／地區（選填）</span>
                <select v-address-search="model.AddressCountry" v-model="model.AddressCountry" @change="changeCountry">
                    <option value="">不指定，使用完整地址</option>
                    <option v-for="(name, code) in configuration.Countries" :key="code" :value="code">{{ countryLabel(code, name) }}</option>
                    <option v-if="country && !configuration.Countries[country]" :value="country">{{ countryLabel(country, country) }}</option>
                </select>
            </label>
        </div>
        <template v-if="country">
            <div v-if="visible('AddressRegion')" class="form-field" :style="{ order: order('AddressRegion') }">
                <label>
                    <span>{{ taiwan ? "縣市" : label('AddressRegion') }}</span>
                    <select v-address-search="model.AddressRegion" v-if="useRegionSelect" v-model="model.AddressRegion" @change="changeRegion">
                        <option value="">不選擇</option>
                        <option v-for="name in counties" :key="name" :value="name">{{ regionLabel(name) }}</option>
                        <option v-if="!taiwan" value="__address_manual__">自行輸入…</option>
                    </select>
                    <input v-else v-model="model.AddressRegion" type="text" maxlength="100" />
                </label>
            </div>
            <div v-if="visible('AddressLocality')" class="form-field" :style="{ order: order('AddressLocality') }">
                <label>
                    <span>{{ taiwan ? "鄉鎮" : label('AddressLocality') }}</span>
                    <select v-address-search="model.AddressLocality" v-if="taiwan && !loadError" v-model="model.AddressLocality" @change="changeLocality">
                        <option value="">不選擇</option>
                        <option v-for="name in towns" :key="name" :value="name">{{ townLabel(name) }}</option>
                    </select>
                    <input v-else v-model="model.AddressLocality" type="text" maxlength="100" />
                </label>
            </div>
            <div v-if="!taiwan && visible('PostalCode')" class="form-field" :style="{ order: order('PostalCode') }">
                <label><span>{{ label('PostalCode') }}</span><input v-model="model.PostalCode" type="text" maxlength="20" /></label>
            </div>
            <div class="form-field company-address-street" :class="{ 'form-field-wide': !taiwan }" :style="{ order: order('StreetAddress') }">
                <label><span>{{ taiwan ? "地址" : label('StreetAddress') }}</span><input v-model="model.StreetAddress" type="text" maxlength="150" /></label>
            </div>
        </template>
        <div v-else class="form-field form-field-wide">
            <label><span>完整地址</span><input v-model="model.Address" type="text" maxlength="150" /></label>
        </div>
    </div>
    <p v-if="loadError" role="status">地址選單載入失敗，可不指定國家填寫完整地址。</p>
</template>

<style scoped>
.company-address-street:not(.form-field-wide) { grid-column: span 2; }
@media (max-width: 640px) {
    .company-address-street { grid-column: 1 / -1; }
}
</style>
