// Enhances the existing select; its value/change contract remains the form's source of truth.
(function (root) {
    root.CokerAddressSelect = function (select) {
        const host = document.createElement('div');
        host.style.cssText = 'position:relative;flex:1;min-width:0';
        const input = document.createElement('input');
        input.type = 'text'; input.autocomplete = 'off';
        input.className = select.className.replace('form-select', 'form-control');
        input.setAttribute('role', 'combobox'); input.setAttribute('aria-autocomplete', 'list');
        input.setAttribute('aria-expanded', 'false');
        const associatedLabel = [...select.labels].map(label => label.textContent.trim()).join(' ');
        input.setAttribute('aria-label', associatedLabel + '，輸入篩選選項');
        if (select.parentElement.classList.contains('form-floating')) {
            input.style.cssText = 'height:58px;padding-top:26px;padding-bottom:10px';
        }
        const list = document.createElement('div');
        list.id = 'address-options-' + (++root.CokerAddressSelect.sequence);
        list.setAttribute('role', 'listbox'); input.setAttribute('aria-controls', list.id);
        list.style.cssText = 'position:absolute;top:100%;left:0;right:0;max-height:240px;overflow:auto;background:white;color:#16324f;border:1px solid #ced4da;box-shadow:0 3px 8px #0002;z-index:1050';
        const previous = select.style.display;
        select.after(host); host.append(input, list); select.style.display = 'none';
        let opened = false, active = -1, choices = [];
        const label = () => select.selectedOptions[0]?.textContent || '';
        function close() { opened = false; list.hidden = true; input.value = label(); input.setAttribute('aria-expanded', 'false'); input.removeAttribute('aria-activedescendant'); }
        function choose(option) {
            select.value = option.value;
            select.dispatchEvent(new Event('change', { bubbles: true }));
            close();
        }
        function render() {
            const query = input.value.trim().toLocaleLowerCase();
            choices = [...select.options].filter(o => !o.disabled && (!query || (o.textContent + ' ' + o.value).toLocaleLowerCase().includes(query)));
            active = -1; input.removeAttribute('aria-activedescendant'); list.replaceChildren();
            choices.forEach((option, index) => {
                const item = document.createElement('div'); item.id = list.id + '-' + index;
                item.setAttribute('role', 'option'); item.setAttribute('aria-selected', String(option.selected));
                item.textContent = option.textContent;
                item.style.cssText = 'padding:8px 12px;cursor:pointer';
                item.addEventListener('mousedown', event => { event.preventDefault(); choose(option); });
                list.append(item);
            });
            if (!choices.length) { const empty = document.createElement('div'); empty.textContent = '沒有符合的選項'; empty.style.padding = '8px 12px'; list.append(empty); }
        }
        function open() { if (input.disabled) return; opened = true; input.value = ''; list.hidden = false; input.setAttribute('aria-expanded', 'true'); render(); }
        input.addEventListener('focus', open);
        input.addEventListener('click', () => { if (!opened) open(); });
        input.addEventListener('input', () => { if (!opened) opened = true; list.hidden = false; input.setAttribute('aria-expanded', 'true'); render(); });
        input.addEventListener('blur', close);
        input.addEventListener('keydown', event => {
            if (event.isComposing || event.keyCode === 229) return;
            if (event.key === 'Escape') { event.preventDefault(); close(); }
            else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
                event.preventDefault(); if (!opened) open();
                if (!choices.length) return;
                active = (active + (event.key === 'ArrowDown' ? 1 : -1) + choices.length) % choices.length;
                [...list.children].forEach((item, index) => item.style.background = index === active ? '#e7f1ff' : 'white');
                input.setAttribute('aria-activedescendant', list.children[active].id);
                list.children[active].scrollIntoView({ block: 'nearest' });
            } else if (event.key === 'Enter' && opened) {
                event.preventDefault(); if (active >= 0) choose(choices[active]); else if (choices.length === 1) choose(choices[0]);
            }
        });
        function refresh() {
            input.disabled = select.disabled;
            // Page adapters control visibility of the original select before refreshing.
            if (select.style.display !== 'none') select.style.display = 'none';
            if (!opened) input.value = label(); else render();
        }
        const observer = new MutationObserver(refresh);
        observer.observe(select, { childList: true, subtree: true, attributes: true, attributeFilter: ['disabled', 'selected'] });
        select.addEventListener('change', refresh); close(); refresh();
        return { refresh, setVisible: visible => host.hidden = !visible, destroy() { observer.disconnect(); select.removeEventListener('change', refresh); host.remove(); select.style.display = previous; } };
    };
    root.CokerAddressSelect.sequence = 0;
})(globalThis);
