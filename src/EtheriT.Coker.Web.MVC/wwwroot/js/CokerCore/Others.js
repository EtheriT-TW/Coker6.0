Coker.extend({
    Recipient: {
        DeleteRecipients: function (id) {
            return $.ajax({
                url: "/api/Newsletter/DeleteRecipients/",
                type: "DELETE",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify({ Id: id }),
            });
        },
        GetRecipientsTag: function () {
            return $.ajax({
                url: "/api/Newsletter/GetRecipientsTag/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header
            });
        }
    },
    Newsletter: {
        send: function (id) {
            return $.ajax({
                url: "/api/Newsletter/Send/",
                type: "POST",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify({ id: id })
            });
        }, UpdateJson: function (data) {
            return $.ajax({
                url: "/api/Newsletter/UpdateJson",
                type: "POST",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        }, SaveConten: function (data) {
            return $.ajax({
                url: "/api/Newsletter/SaveConten",
                type: "POST",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        }
    },
    Picker: {
        Init: function ($picker, setting) {
            const today = moment();
            const target = co.Object.merge({
                timePicker: true,
                timePicker24Hour: true,
                autoUpdateInput: true,
                showDropdowns: true,
                startDate: today.Date,
                endDate: today.Date,
                locale: {
                    format: 'YYYY/MM/DD HH:mm',
                    separator: " ~ ",
                    applyLabel: "　確認　",
                    cancelLabel: "　取消　",
                    daysOfWeek: ["日", "一", "二", "三", "四", "五", "六"],
                    monthNames: ["一月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "十二月"]
                }
            }, setting || {})
            const s = $picker.daterangepicker(target);
            $picker.data("picker", s);
            $picker.on('cancel.daterangepicker', function (ev, picker) {
                $(this).val("");
            });
        },
    },
    Tag: {
        AddDelect: function (data) {
            return $.ajax({
                url: "/api/Tag/TagAssociateAddDelect",
                type: "POST",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        Get: function (id) {
            return $.ajax({
                url: "/api/Tag/GetProductDataAll/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { PId: id }
            });
        }
    },
    Spec: {
        SpecAddUp: function (data) {
            return $.ajax({
                url: "/api/Specification/SpecAddUp_Data",
                type: "POST",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: JSON.stringify(data),
                dataType: "json"
            });
        },
        CheckRelatSpec: function (id) {
            return $.ajax({
                url: "/api/Specification/CheckRelatSpec/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { Id: id }
            });
        },
        TypeDelect: function (id) {
            return $.ajax({
                url: "/api/Specification/TypeDelete/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { Id: id }
            });
        },
        CheckRelatProd: function (id) {
            return $.ajax({
                url: "/api/Specification/CheckRelatProd/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { Id: id }
            });
        },
        SpecDelect: function (id) {
            return $.ajax({
                url: "/api/Specification/SpecDelete/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header,
                data: { Id: id }
            });
        },
        GetPickSpecList: function () {
            return $.ajax({
                url: "/api/Specification/GetPickSpecList/",
                type: "GET",
                contentType: 'application/json; charset=utf-8',
                headers: _c.Data.Header
            });
        },
    },
    Zipcode: {
        init: function (id) {
            if ($(id).is('[data-form-type="address"]')) return co.Address.init($(id));
            const reandomStr = co.String.generateRandomString(5);
            $TWzipcode = $(id);

            $TWzipcode.twzipcode({
                'zipcodeIntoDistrict': true,
            });

            var $county, $district;

            $address = $TWzipcode.find('.address');
            $county = $TWzipcode.children('.county');
            $district = $TWzipcode.children('.district');
            const isRequired = $address.prop("required");
            $county.children('select').attr({
                id: `SelectCity_${reandomStr}`,
                class: "city form-select"
            }).prop("required", isRequired);
            var $countyLabel = $(`<label class='px-4' for='SelectCity_${reandomStr}'>縣市</label>`);
            if (isRequired) $countyLabel.addClass("required");
            $county.append($countyLabel);
            var $county_first_option = $county.children('select').children('option').first();
            $county_first_option.text("請選擇縣市");
            $county_first_option.attr('disabled', 'disabled');

            $district.children('select').attr({
                id: `SelectTown_${reandomStr}`,
                class: "town form-select"
            }).prop("required", isRequired);
            var $reandomLabel = $(`<label for='SelectTown_${reandomStr}'>鄉鎮</label>`);
            if (isRequired) $reandomLabel.addClass("required");
            $district.append($reandomLabel);
            var $district_first_option = $district.children('select').children('option').first();
            $district_first_option.text("請選擇鄉鎮");
            $district_first_option.attr('disabled', 'disabled');
        },
        setData: function (obj) {
            if (obj.el.is('[data-form-type="address"]')) {
                const value = typeof obj.addr === "object" && obj.addr !== null
                    ? obj.addr : { Address: obj.addr, AddressCountry: "" };
                return co.Address.setData(obj.el, value);
            }
            const original = String(obj.addr || "");
            obj.el.twzipcode('reset');
            const parsed = CokerAddressRules.parseTaiwan(original, obj.el.twzipcode('data'));
            if (parsed) obj.el.twzipcode('set', { county: parsed.AddressRegion, district: parsed.AddressLocality });
            obj.el.find('.address').val(parsed ? parsed.StreetAddress : original);
        },
        getData: function ($e) {
            if ($e.is('[data-form-type="address"]')) return co.Address.getData($e).Address;
            return [$e.find(".county>select").val(), $e.find(".district>select").val(), $e.find(".address").val()]
                .filter(value => value != null && value !== "").join(" ").trim();
        }
    }, Grapes: {
        setEditor: (editor, html, css) => {
            const content = normalizeGrapesEditorContent(html, css);

            // 必須先建立元件，讓 GrapesJS 完成 id/class selector 關聯後再載入 CSS。
            // 若先 setStyle 再 setComponents，元件替換期間可能讓既有規則變成未使用規則，
            // 尤其是 #id selector 會在畫布初次顯示後消失。
            editor.setComponents(content.html);
            editor.setStyle(content.css);
            editor.UndoManager.clear(); // Clear undo history
        },
        // 同一個編輯器會輪流開啟不同資料，換一筆就要清空，否則會疊上前一筆的圖片。
        resetFiles: function (editor) {
            editor.AssetManager.getAll().reset();
            editor.AssetManager.getAllVisible().reset();
            editor.settings.asset = [];
            return editor.cokerAssetSession = {};
        },
        setFile: function (editor, id, type) {
            const session = co.Grapes.resetFiles(editor);
            if (!id) return;
            co.File.getFileList({ id: id, type: type }).done(function (result) {
                // 已經換到另一筆資料，晚到的結果不能再加進清單。
                if (editor.cokerAssetSession !== session) return;
                if (result.success) {
                    var images = [];
                    $(result.files).each(function (index) {
                        images.push({
                            src: this.path,
                            name: `${this.name}`,
                            guid: this.guid
                        });
                    });
                    editor.settings.asset = result.files;
                    editor.AssetManager.add(images);
                }
            }).always(function (result, state) {
                if (editor.cokerAssetSession !== session) return;
                if (state !== "success" || !result?.success) console.warn("本頁圖片清單讀取失敗", result?.error || result?.status);
                // 等畫布的前台網址換成後台網址，避免同一張圖片列出兩次。
                Promise.resolve(editor.cokerFrontUploadPaths?.settled()).then(function () {
                    if (editor.cokerAssetSession === session) co.Grapes.addCanvasFiles(editor);
                });
            });
        },
        // 同一張圖片可能以完整網址或編碼後的路徑書寫，比對前先統一。
        pathOf: function (src) {
            try { return decodeURIComponent(new URL(src, location.origin).pathname).toLowerCase(); }
            catch (_) { return String(src).toLowerCase(); }
        },
        // 查不到檔案紀錄的圖片也要能挑選，直接從畫布內容補進清單。不帶 guid，從清單移除時確認沒有使用才詢問是否刪除檔案。
        addCanvasFiles: function (editor) {
            const pathOf = co.Grapes.pathOf;
            const listed = new Set(editor.AssetManager.getAll().map(asset => pathOf(asset.get("src"))));
            const sources = (editor.getWrapper()?.find("img") || []).map(image => image.get("src") || image.getAttributes().src);
            const styles = `${editor.getCss() || ""}${editor.getHtml() || ""}`.replace(/&quot;|&#0?39;/g, '"');
            for (const match of styles.matchAll(/url\(\s*["']?([^"')]+)/gi)) sources.push(match[1].trim());
            const images = [];
            sources.forEach(src => {
                if (!src || !/\/upload\//i.test(src)) return;
                const path = pathOf(src);
                if (listed.has(path)) return;
                listed.add(path);
                let name = String(src).split(/[?#]/)[0].split("/").pop();
                try { name = decodeURIComponent(name); } catch (_) { }
                images.push({ src, name, type: "image" });
            });
            if (images.length) editor.AssetManager.add(images);
            editor.trigger("coker:page-assets:ready");
        }
    }, Date: {
        GetDateTimeStr: function (str) {
            const datetime = new Date(str);
            const dateStr = `${String(datetime.getFullYear()).padStart(4, "0")}-${String(datetime.getMonth() + 1).padStart(2, "0")}-${String(datetime.getDate()).padStart(2, "0")
                }T${String(datetime.getHours()).padStart(2, "0")
                }:${String(datetime.getMinutes()).padStart(2, "0")
                }:${String(datetime.getSeconds()).padStart(2, "0")}`; 
            return dateStr;
        }
    }
});

function normalizeGrapesEditorContent(html, css) {
    const embeddedStyles = [];
    const normalizedHtml = String(html || "").replace(
        /<style\b[^>]*>([\s\S]*?)<\/style\s*>/gi,
        function (_, styleText) {
            const value = String(styleText || "").trim();
            if (value) embeddedStyles.push(value);
            return "";
        }
    );
    const savedCss = String(css || "").trim();
    const cssParts = embeddedStyles.filter(function (value, index, values) {
        return values.indexOf(value) === index;
    });

    if (savedCss && cssParts.indexOf(savedCss) < 0) {
        cssParts.push(savedCss);
    }

    return {
        html: normalizedHtml,
        css: cssParts.join("\n")
    };
}
co.Cookie.EffectiveTime = co.Data.Time.DataRetentionTime;
