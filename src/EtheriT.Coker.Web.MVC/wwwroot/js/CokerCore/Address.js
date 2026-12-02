Coker.extend({
    Address: {
        init: function (element, options) {
            const $el = $(element);
            const settings = options || {};
            const existing = $el.data("address-editor");
            if (existing) {
                if (settings.options) existing.state.configure(settings.options);
                if (settings.render) existing.render = settings.render;
                if (settings.data) existing.state.set(settings.data);
                co.Address.writeFields($el, existing.state.get());
                return existing;
            }
            const inline = $el.find('[data-address-options]').first().text();
            const configuration = settings.options || (inline ? JSON.parse(inline) : {});
            const editor = { state: CokerAddressRules.createState(settings.data || co.Address.readFields($el), configuration), render: settings.render };
            $el.data("address-editor", editor);
            co.Address.writeFields($el, editor.state.get());
            return editor;
        },
        readFields: function ($el) {
            const value = {};
            CokerAddressRules.names.forEach(name => value[name] = $el.find('[name="' + name + '"]').first().val() || "");
            return value;
        },
        writeFields: function ($el, value) {
            CokerAddressRules.names.forEach(name => $el.find('[name="' + name + '"]').val(value[name] || ""));
            const editor = $el.data("address-editor");
            if (editor?.render) editor.render();
        },
        setData: function (element, value) {
            const $el = $(element);
            const editor = $el.data("address-editor") || co.Address.init($el);
            co.Address.writeFields($el, editor.state.set(value));
        },
        getData: function (element) {
            const $el = $(element);
            const editor = $el.data("address-editor") || co.Address.init($el);
            const value = editor.state.update(co.Address.readFields($el));
            value.Address = editor.state.format();
            return value;
        },
        changeCountry: function (element, country) {
            const $el = $(element);
            const editor = $el.data("address-editor");
            const patch = co.Address.readFields($el);
            patch.AddressCountry = editor.state.get().AddressCountry;
            editor.state.update(patch);
            co.Address.writeFields($el, editor.state.switchCountry(country));
        }
    }
});
