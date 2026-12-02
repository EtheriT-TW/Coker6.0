Coker.extend({
    Form: {
        _normalizeFieldName: function (name) {
            return String(name || "")
                .trim()
                .toLowerCase()
                .replace(/[_\-\s]/g, "");
        },

        _resolveScope: function ($self) {
            if (typeof ($self) === "undefined" || $self == null) return $("form").first();
            if ($self instanceof jQuery) return $self;
            if (typeof ($self) === "string") {
                return /^#/.test($self) ? $($self) : $(`#${$self}`);
            }
            return $($self);
        },

        _buildFieldMap: function ($scope) {
            const map = {};

            $scope.find("[name]").each(function () {
                const $e = $(this);
                const name = $e.attr("name");
                const alias = $e.attr("data-field-alias");
                const normalizedName = _c.Form._normalizeFieldName(name);
                const normalizedAlias = _c.Form._normalizeFieldName(alias);

                if (normalizedName && !map[normalizedName]) {
                    map[normalizedName] = $scope.find(`[name="${name}"]`);
                }

                if (normalizedAlias && !map[normalizedAlias]) {
                    map[normalizedAlias] = $scope.find(`[name="${name}"]`);
                }
            });

            return map;
        },

        insertData: function (obj, $self) {
            const $scope = _c.Form._resolveScope($self);
            if (!$scope.length || !obj || typeof obj !== "object") return;

            const fieldMap = _c.Form._buildFieldMap($scope);

            const formTypeSet = (type, $e, value, sourceObj) => {
                switch (type) {
                    case "address":
                        // 完成一般欄位後，再整組帶入地址，避免來源屬性順序影響元件狀態。
                        break;
                    case "zipcode":
                        co.Zipcode.setData({
                            el: $e,
                            addr: value
                        });
                        break;

                    case "date_range":
                        if (!!!$e.data("daterangepicker")) _c.Picker.Init($e);

                        if (!!sourceObj[$e.data("start")] || !!sourceObj[$e.data("end")]) {
                            $e.data("daterangepicker").setStartDate(sourceObj[$e.data("start")]);
                            $e.data("daterangepicker").setEndDate(sourceObj[$e.data("end")]);
                        } else {
                            $e.val("");
                        }
                        break;

                    case "date":
                        if (!!!$e.data("daterangepicker")) {
                            _c.Picker.Init($e, {
                                singleDatePicker: true,
                                timePicker: false,
                                locale: { format: "YYYY/MM/DD" }
                            });
                        }

                        if (value === null || value === undefined || value === "") {
                            $e.val("");
                        } else {
                            $e.data("daterangepicker").setStartDate(value);
                        }
                        break;

                    case "disabled":
                        $e.off("change.formDisabled").on("change.formDisabled", function () {
                            const checked = $(this).data("direct") == "reverse"
                                ? !$(this).prop("checked")
                                : $(this).prop("checked");

                            if (checked) {
                                $(`#${$(this).data("target")}`).attr("disabled", "disabled").val("");
                            } else {
                                $(`#${$(this).data("target")}`).removeAttr("disabled");
                            }
                        });

                        if ($e.data("value") !== undefined) {
                            let _v = $(`#${$e.data("target")}`).val();
                            if (typeof ($e.data("value")) == "number") _v = parseInt(_v, 10);
                            else if (typeof ($e.data("value")) == "string") _v = _v.toString();

                            value = $e.data("direct") == "reverse"
                                ? !($e.data("value") == _v)
                                : $e.data("value") == _v;
                        }

                        $e.prop("checked", !!value);
                        $e.trigger("change");
                        break;

                    case "images":
                        if (!!!$e.data("init")) {
                            $e.ImageUploadModalClear();
                            $e.data("init", true);
                        }

                        if (value === null || value === undefined || value === "") {
                            $e.ImageUploadModalClear();
                            break;
                        }

                        co.File.getImgFile({
                            Sid: sourceObj[$e.data("target")],
                            Type: $e.data("image-type"),
                            Size: $e.data("image-size")
                        }).done(function (file) {
                            if (file.length > 0) {
                                ImageUploadModalDataInsert($e, file[0].id, file[0].link, file[0].name);
                            }
                        });
                        break;

                    case "html":
                        $e.empty().html($("<div>").html(value || "").html());
                        break;

                    case "custom":
                        const setterName = $e.data("setter");
                        if (setterName && typeof window[setterName] === "function") {
                            window[setterName](value, $e, sourceObj);
                        }
                        break;
                    case "boolean":
                        if (($e.attr("type") || "").toLowerCase() === "checkbox") {
                            if ($e.length > 1) {
                                $e.prop("checked", false);

                                if (Array.isArray(value)) {
                                    value.forEach(function (item) {
                                        $e.filter(`[value="${item}"]`).prop("checked", true);
                                    });
                                } else {
                                    $e.first().prop("checked",
                                        value === true ||
                                        String(value).toLowerCase() === "true" ||
                                        String(value) === "1" ||
                                        String(value).toLowerCase() === "on"
                                    );
                                }
                            } else {
                                $e.prop("checked",
                                    value === true ||
                                    String(value).toLowerCase() === "true" ||
                                    String(value) === "1" ||
                                    String(value).toLowerCase() === "on"
                                );
                            }
                        } else {
                            $e.val(_c.Form.formatElementValue($e, value));
                        }
                        break;

                    case "checkbox-list":
                    case "array":
                        if (($e.attr("type") || "").toLowerCase() === "checkbox") {
                            const values = Array.isArray(value) ? value : [value];
                            const selectedValues = values.map(item => String(item));

                            $e.prop("checked", false);
                            $e.each(function () {
                                $(this).prop("checked", selectedValues.includes(String(this.value)));
                            });

                            // 相容過去單一 checkbox 被當成 boolean 儲存的資料。
                            if ($e.length === 1 && !$e.first().prop("checked")) {
                                const legacyChecked = values.some(item =>
                                    item === true ||
                                    String(item).toLowerCase() === "true" ||
                                    String(item) === "1" ||
                                    String(item).toLowerCase() === "on"
                                );
                                $e.first().prop("checked", legacyChecked);
                            }
                        } else {
                            $e.val(_c.Form.formatElementValue($e, value));
                        }
                        break;

                    default:
                        $e.val(_c.Form.formatElementValue($e, value));
                        break;
                }
            };

            for (const key in obj) {
                const normalizedKey = _c.Form._normalizeFieldName(key);
                const $e = fieldMap[normalizedKey];

                if (!$e || !$e.length) continue;

                const value = obj[key];
                const formType = String($e.first().data("form-type") || "").toLowerCase();

                if (formType) {
                    formTypeSet(formType, $e, value, obj);
                    continue;
                }

                switch (($e[0].tagName || "").toUpperCase()) {
                    case "INPUT":
                        switch (($e.attr("type") || "").toLowerCase()) {
                            case "radio":
                                $scope.find(`[name="${$e.first().attr("name")}"]`).prop("checked", false);
                                $scope.find(`[name="${$e.first().attr("name")}"][value="${value}"]`).prop("checked", true);
                                break;

                            case "checkbox":
                                $scope.find(`[name="${$e.first().attr("name")}"]`).prop("checked", false);

                                if (Array.isArray(value)) {
                                    $(value).each(function (index, element) {
                                        $scope.find(`[name="${$e.first().attr("name")}"][value="${element}"]`).prop("checked", true);
                                    });
                                } else if (
                                    formType === "boolean" ||
                                    typeof value === "boolean" ||
                                    String(value).toLowerCase() === "true" ||
                                    String(value).toLowerCase() === "false"
                                ) {
                                    $e.first().prop("checked",
                                        value === true || String(value).toLowerCase() === "true"
                                    );
                                } else {
                                    $scope.find(`[name="${$e.first().attr("name")}"][value="${value}"]`).prop("checked", true);
                                }
                                break;

                            case "datetime-local":
                                $e.val(co.Date.GetDateTimeStr(value));
                                break;

                            default:
                                $e.val(_c.Form.formatElementValue($e, value));
                                break;
                        }
                        break;

                    default:
                        $e.val(_c.Form.formatElementValue($e, value));
                        break;
                }
            }
            $scope.find('[data-form-type="address"]').addBack('[data-form-type="address"]').each(function () {
                const $address = $(this);
                const supplied = {};
                for (const key of Object.keys(obj)) {
                    const name = CokerAddressRules.names.find(field =>
                        _c.Form._normalizeFieldName(field) === _c.Form._normalizeFieldName(key));
                    if (name) supplied[name] = obj[key];
                }
                if (Object.keys(supplied).length) {
                    if (Object.keys(supplied).length === 1 && Object.prototype.hasOwnProperty.call(supplied, "Address")) {
                        co.Address.setData($address, { Address: supplied.Address, AddressCountry: "" });
                    } else {
                        co.Address.setData($address, Object.assign(co.Address.getData($address), supplied));
                    }
                }
            });
        },

        normalizeElementValue: function (elementOrJq, value) {
            const $e = elementOrJq instanceof jQuery ? elementOrJq : $(elementOrJq);

            if (!$e.length) return value;
            if (value === null || value === undefined) return value;

            const inputType = String($e.attr("type") || "").toLowerCase();
            const originType = String($e.attr("data-origin-type") || "").toLowerCase();
            const formType = String($e.attr("data-form-type") || "").toLowerCase();

            if (Array.isArray(value)) {
                return value.map(v => _c.Form.normalizeElementValue($e, v));
            }

            if (formType === "boolean") {
                if (inputType === "checkbox") {
                    return value === true || value === "true" || value === "on" || value === "1";
                }

                if (inputType === "radio") {
                    if (value === "true") return true;
                    if (value === "false") return false;
                }
            }

            if (
                originType === "number" ||
                inputType === "number" ||
                formType === "number" ||
                formType === "number-format"
            ) {
                const raw = String(value).replace(/,/g, "").trim();
                if (raw === "") return null;
                return Number(raw);
            }

            return value;
        },

        getDecimalDigits: function (elementOrJq) {
            const $e = elementOrJq instanceof jQuery ? elementOrJq : $(elementOrJq);
            const digits = parseInt($e.attr("data-decimal-digits"), 10);
            return Number.isFinite(digits) && digits > 0 ? Math.min(digits, 4) : 0;
        },

        formatElementValue: function (elementOrJq, value) {
            const $e = elementOrJq instanceof jQuery ? elementOrJq : $(elementOrJq);

            if (!$e.length) return value;
            if (value === null || value === undefined) return "";

            const inputType = String($e.attr("type") || "").toLowerCase();
            const originType = String($e.attr("data-origin-type") || "").toLowerCase();
            const formType = String($e.attr("data-form-type") || "").toLowerCase();

            if (
                originType === "number" ||
                inputType === "number" ||
                formType === "number" ||
                formType === "number-format"
            ) {
                const raw = String(value).replace(/,/g, "").trim();
                if (raw === "" || isNaN(raw)) return "";
                const digits = _c.Form.getDecimalDigits($e);
                return Number(raw).toLocaleString("zh-TW", {
                    minimumFractionDigits: digits,
                    maximumFractionDigits: digits
                });
            }

            return value;
        },

        bindNumberFormatter: function (elementOrJq) {
            const $input = elementOrJq instanceof jQuery ? elementOrJq : $(elementOrJq);
            if (!$input.length) return;

            const parseNumber = (val) => {
                if (val === null || val === undefined || val === "") return "";
                return String(val).replace(/,/g, "").trim();
            };

            $input.each(function () {
                const $e = $(this);

                if ($e.data("number-format-init")) return;
                $e.data("number-format-init", true);

                if (!$e.attr("data-origin-type")) {
                    $e.attr("data-origin-type", "number");
                }

                if (($e.attr("type") || "").toLowerCase() === "number") {
                    $e.attr("type", "text");
                }

                if (!$e.attr("inputmode")) {
                    $e.attr("inputmode", _c.Form.getDecimalDigits($e) > 0 ? "decimal" : "numeric");
                }

                if (!$e.attr("data-form-type")) {
                    $e.attr("data-form-type", "number-format");
                }

                $e.on("focus.numberFormat", function () {
                    $e.val(parseNumber($e.val()));
                });

                $e.on("blur.numberFormat", function () {
                    $e.val(_c.Form.formatElementValue($e, $e.val()));
                });

                $e.on("input.numberFormat", function () {
                    const digits = _c.Form.getDecimalDigits($e);
                    let val = String($e.val());
                    if (digits > 0) {
                        val = val.replace(/[^\d.]/g, "");
                        const parts = val.split(".");
                        val = parts.length > 1 ? parts[0] + "." + parts.slice(1).join("").slice(0, digits) : parts[0];
                    } else {
                        val = String(val).replace(/[^\d]/g, "");
                    }
                    $e.val(val);
                });

                const initVal = $e.val();
                if (initVal !== null && initVal !== undefined && initVal !== "") {
                    $e.val(_c.Form.formatElementValue($e, initVal));
                }
            });
        },

        initNumberFormatter: function (scope) {
            let $scope = null;

            if (!scope) $scope = $(document);
            else if (scope instanceof jQuery) $scope = scope;
            else $scope = $(scope);

            if (!$scope.length) return;

            _c.Form.bindNumberFormatter(
                $scope.find('input[type="number"], input[data-form-type="number"], input[data-form-type="number-format"]')
            );
        },

        getJson: function (id, isArrayType) {
            const form = document.getElementById(id);
            if (!form) return {};
            if ((form.tagName || "").toUpperCase() === "FIELDSET") {
                return _c.Form.getJsonByFieldset(id, isArrayType);
            }
            const $form = $(`#${id}`);
            const formFields = new FormData(form);
            let isArray = typeof (isArrayType) == "undefined" ? false : isArrayType;

            let formDataObject = Object.fromEntries(Array.from(formFields.keys(), key => {
                const values = formFields.getAll(key);
                const $field = $form.find(`[name="${key}"]`).first();

                return [
                    key,
                    (isArray || values.length > 1)
                        ? values.map(v => _c.Form.normalizeElementValue($field, v))
                        : _c.Form.normalizeElementValue($field, values.pop())
                ];
            }));

            let exItems = $form.find(`[name][data-form-type]`);
            exItems.each(function () {
                const $e = $(this);
                switch ($e.data("form-type")) {
                    case "address":
                        Object.assign(formDataObject, co.Address.getData($e));
                        break;
                    case "zipcode":
                        formDataObject[$e.attr("name")] = co.Zipcode.getData($e);
                        break;

                    case "tags":
                        formDataObject[$e.attr("name")] = $e.find(".InputTag").data("tagList");
                        break;

                    case "custom":
                        const getterName = $e.data("getter");
                        if (getterName && typeof window[getterName] === "function") {
                            formDataObject[$e.attr("name")] = window[getterName]($e, formDataObject);
                        }
                        break;
                }
            });

            if (formDataObject.startEndDate) {
                const d = formDataObject.startEndDate.split("~");
                formDataObject.StartTime = d[0].trim();
                if (d.length > 1) formDataObject.EndTime = d[1].trim();
            }

            const checkboxNames = [...new Set(
                $form.find('input[type="checkbox"][name]')
                    .map(function () { return this.name; })
                    .get()
            )];

            checkboxNames.forEach(function (name) {
                const $items = $form.find(`input[type="checkbox"][name="${name}"]`);
                if ($items.length === 0) return;

                const formType = String($items.first().attr("data-form-type") || "").toLowerCase();

                // 明確指定為 checkbox-list / array 的欄位：
                // 不論目前只有一個或多個 checkbox，都回傳已勾選的 value 陣列。
                if (formType === "checkbox-list" || formType === "array") {
                    formDataObject[name] = $items
                        .filter(":checked")
                        .map(function () {
                            return _c.Form.normalizeElementValue($(this), this.value);
                        })
                        .get();

                    return;
                }

                // 明確指定 boolean，或未指定型別但只有一個 checkbox：
                // 維持舊版行為，回傳 true / false。
                if (formType === "boolean" || $items.length === 1) {
                    formDataObject[name] = $items.first().prop("checked") === true;
                    return;
                }

                // 多個同 name checkbox：
                // 預設視為多選 value list。
                formDataObject[name] = $items
                    .filter(":checked")
                    .map(function () {
                        return _c.Form.normalizeElementValue($(this), this.value);
                    })
                    .get();
            });

            return formDataObject;
        },

        getJsonByFieldset: function (id, isArrayType) {
            const fieldset = document.getElementById(id);
            if (!fieldset) return {};

            const elements = fieldset.querySelectorAll("input, select, textarea");
            const fieldsetData = {};

            elements.forEach(element => {
                switch (element.type) {
                    case "checkbox":
                        fieldsetData[element.name] = element.checked;
                        break;
                    case "select-multiple":
                        fieldsetData[element.name] = Array.from(element.selectedOptions).map(option => option.value);
                        break;
                    default:
                        fieldsetData[element.name] = _c.Form.normalizeElementValue(element, element.value);
                        break;
                }
            });

            return fieldsetData;
        },

        init: function (id, fun) {
            let initialForm = null;
            let formId = "";

            if (typeof id === "string") {
                formId = id.replace(/^#/, "");
                initialForm = document.getElementById(formId);
            } else {
                const $element = id instanceof jQuery ? id.first() : $(id).first();
                const element = $element.get(0);

                if (element) {
                    initialForm = (element.tagName || "").toUpperCase() === "FORM"
                        ? element
                        : element.closest("form");
                    formId = initialForm ? initialForm.getAttribute("id") || "" : "";
                }
            }

            if (!formId) {
                console.warn("Form.init requires a form id or form element.", id);
                return;
            }

            const parseNumber = (val) => {
                if (val === null || val === undefined || val === "") return "";
                return String(val).replace(/,/g, "").trim();
            };

            const restoreNumberFormat = function (form) {
                $(form).find('[data-origin-type="number"]').each(function () {
                    const $input = $(this);
                    $input.val(_c.Form.formatElementValue($input, $input.val()));
                });
            };

            if (initialForm) {
                initialForm.dataset.formInit = "true";
                initialForm._cokerSubmitHandler = fun;
                _c.Form.initNumberFormatter(initialForm);
            }

            const selector = `#${$.escapeSelector(formId)}`;
            $(document)
                .off("submit.cokerForm", selector)
                .on("submit.cokerForm", selector, function (event) {
                const form = this;
                const nativeEvent = event.originalEvent || event;
                event.preventDefault();
                form.dataset.formInit = "true";
                form._cokerSubmitHandler = fun;
                _c.Form.initNumberFormatter(form);

                if (form.dataset.submitting === "true") {
                    event.stopImmediatePropagation();
                    return;
                }

                const customValidity = $(form).find(".customValidity").get(0);
                if (customValidity) customValidity.setCustomValidity("");

                $(form).find('[data-origin-type="number"]').each(function () {
                    const $input = $(this);
                    $input.val(parseNumber($input.val()));
                });

                if (!form.checkValidity()) {
                    restoreNumberFormat(form);
                    event.stopPropagation();
                    form.classList.add("was-validated");
                    return;
                }

                form.dataset.submitting = "true";
                form.classList.add("was-validated");

                let result = null;

                try {
                    result = form._cokerSubmitHandler && form._cokerSubmitHandler(formId, {
                        event: nativeEvent,
                        form: form,
                        submitter: nativeEvent.submitter || null
                    });
                } catch (error) {
                    restoreNumberFormat(form);
                    form.dataset.submitting = "false";
                    throw error;
                }

                const release = function () {
                    restoreNumberFormat(form);
                    form.dataset.submitting = "false";
                };

                if (result && typeof result.always === "function") {
                    result.always(function () {
                        release();
                    });
                    return;
                }

                if (result && typeof result.finally === "function") {
                    result.finally(function () {
                        release();
                    });
                    return;
                }

                release();
            });
        },

        clear: function (id) {
            const form = document.getElementById(id);
            if (!form) return;

            const $form = $(form);
            const $items = $form.find(`[data-form-type]`);

            _c.Form.insertData(_c.Form.getJson(id), `#${id}`);

            $items.each(function (i, e) {
                const $e = $(e);
                switch ($e.data("form-type")) {
                    case "images":
                        if (!!!$e.data("init")) {
                            $e.ImageUploadModalClear();
                            $e.data("init", true);
                        } else {
                            $e.ImageUploadModalClear();
                        }
                        break;

                    case "date":
                        if ($e.data("daterangepicker")) {
                            $e.data("daterangepicker").setStartDate(_c.Date.GetDateTimeStr(Date.now()));
                            $e.data("daterangepicker").setEndDate(null);
                        }
                        break;
                }
            });

            form.reset();
            $form.find('[data-form-type="disabled"]').trigger("change");
            $form.removeClass('was-validated');
            $form.find('.is-valid, .is-invalid').removeClass('is-valid is-invalid');
            if ($form.find("[name='id']").length > 0) {
                $form.find("[name='id']").val(0);
            }

            _c.Form.initNumberFormatter(form);
        },
        getFileForm: function (id, type = 0) {
            var formData = new FormData();
            formData.append("files", $(`#${id} .img_input`).data("file").File);
            formData.append("type", type);
            return formData;
        }, confirmSubmit: function (options) {
            const defer = $.Deferred();

            co.sweet.confirm(
                options.title || "確認送出",
                options.text || "是否確定送出？",
                options.confirmButtonText || "確定",
                options.cancelButtonText || "取消",
                function () {
                    try {
                        const result = options.onConfirm && options.onConfirm();

                        if (result && typeof result.always === "function") {
                            result.always(function () {
                                defer.resolve();
                            });
                        } else if (result && typeof result.finally === "function") {
                            result.finally(function () {
                                defer.resolve();
                            });
                        } else {
                            defer.resolve();
                        }
                    } catch (ex) {
                        defer.reject(ex);
                        throw ex;
                    }
                },
                function () {
                    defer.resolve();
                }
            );

            return defer.promise();
        }
    }
});
