export {};
type AddressValues = Record<"Address" | "AddressCountry" | "AddressRegion" | "AddressLocality" | "PostalCode" | "StreetAddress", string>;
type AddressField = { Name: string; Label: string };
type AddressDisplayNames = { Locale: string; RegionOptions: Record<string, string[]>; Countries: Record<string, string>; Regions: Record<string, Record<string, string>> };
type AddressOptions = { Countries?: Record<string, string>; Taiwan?: Record<string, Record<string, string>>; Regions?: Record<string, string[]>; Rules?: Record<string, { Fields: AddressField[]; PostalExample: string }> };
declare global {
    function CokerAddressSelect(select: HTMLSelectElement): { refresh(): void; setVisible(visible: boolean): void; destroy(): void };
    const __COKER_ADDRESS_DISPLAY_NAMES__: AddressDisplayNames;
    var CokerAddressRules: {
        names: (keyof AddressValues)[];
        read(source: unknown): AddressValues;
        regionOptions(country: string, options: AddressOptions): string[];
        countryLabel(code: string, fallback: string, displayNames?: AddressDisplayNames): string;
        regionLabel(country: string, value: string, displayNames?: AddressDisplayNames): string;
        layout(value: AddressValues, options: AddressOptions): AddressField[];
        format(value: AddressValues, options: AddressOptions, includeCountry?: boolean): string;
        parseTaiwan(address: string, taiwan: Record<string, Record<string, string>>): Partial<AddressValues> | null;
        createState(initial: unknown, options?: AddressOptions): {
            get(): AddressValues;
            configure(options: AddressOptions): void;
            layout(): AddressField[];
            format(): string;
            set(source: unknown): AddressValues;
            update(patch: Partial<AddressValues>): AddressValues;
            switchCountry(country: string): AddressValues;
        };
    };
}
