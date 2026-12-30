Coker.extend({
    sweet: {
        config: {
            timeout: 1500
        },
        toast: function (text, icon) {
            return Swal.fire({
                toast: true, position: "top-end", icon: icon || "success", text: text,
                showConfirmButton: false, timer: 2200, timerProgressBar: true,
                returnFocus: false
            });
        },
        loading: function (title, text) {
            Swal.fire({
                title: title || "資料處理中，請稍後。",
                text: text || "",
                allowOutsideClick: false,
                allowEscapeKey: false,
                showConfirmButton: false,
                didOpen: () => {
                    Swal.showLoading();
                }
            });
        },
        // 有多個步驟時使用：等待視窗已開啟就只換文字，不會重新跳一次。
        progress: function (title, text) {
            if (Swal.isVisible() && Swal.isLoading()) {
                Swal.getTitle().textContent = title;
                Swal.getHtmlContainer().textContent = text;
                return;
            }
            Swal.fire({
                title: title,
                text: text,
                allowOutsideClick: false,
                allowEscapeKey: false,
                showConfirmButton: false,
                returnFocus: false,
                didOpen: () => {
                    Swal.showLoading();
                }
            });
        },
        closeLoading: function () {
            if (Swal.isLoading()) {
                Swal.close();
            }
        },
        success: function (text, action, autoclose) {
            var closetime = false;
            if (autoclose) { closetime = Coker.sweet.config.timeout }

            Swal.fire({
                icon: 'success',
                html: text,
                showConfirmButton: !autoclose,
                showCancelButton: false,
                confirmButtonColor: '#3085d6',
                confirmButtonText: '確定',
                timer: closetime
            }).then((result) => {
                if (result.isConfirmed) {
                    typeof (action) === "function" && action();
                }
            })
        },
        error: function (title, text, action, autoclose) {
            var closetime = false;
            if (autoclose) { closetime = Coker.sweet.config.timeout }

            Swal.fire({
                icon: 'error',
                title: title,
                html: text,
                showConfirmButton: !autoclose,
                showCancelButton: false,
                confirmButtonColor: '#3085d6',
                confirmButtonText: '確定',
                reverseButtons: true,
                timer: closetime
            }).then((result) => {
                if (result.isConfirmed) {
                    typeof (action) === "function" && action();
                }
            })
        },
        confirm: function (title, text, confirmtexet, cancanceltext, action, fail) {
            Swal.fire({
                icon: 'info',
                title: title,
                html: text,
                showCancelButton: true,
                confirmButtonColor: '#3085d6',
                cancelButtonColor: '#d33',
                confirmButtonText: confirmtexet,
                cancelButtonText: cancanceltext,
                reverseButtons: true
            }).then((result) => {
                if (result.isConfirmed) {
                    typeof (action) === "function" && action();
                } else {
                    typeof (fail) === "function" && fail();
                }
            })
        },
        confirmAsync: async function (title, text, confirmtexet, cancanceltext) {
            return new Promise((resolve) => {
                co.sweet.confirm(
                    title,
                    text,
                    confirmtexet,
                    cancanceltext,
                    function () { // 使用者按「確認」
                        resolve(true);
                    },
                    function () { // 使用者按「取消」（如果你原本有這個 callback，就接上）
                        resolve(false);
                    }
                );
            });
        },
        confirmSave: function (title, text, saveAction, skipAction, cancelAction) {
            Swal.fire({
                icon: 'info',
                title: title,
                html: text,
                showCancelButton: true,
                showDenyButton: true,
                confirmButtonColor: '#3085d6',
                cancelButtonColor: '#888888',
                denyButtonColor: '#d33',
                confirmButtonText: "是",
                denyButtonText: "否",
                cancelButtonText: "取消",
                reverseButtons: true
            }).then((result) => {
                if (result.isConfirmed) {
                    typeof (saveAction) === "function" && saveAction();
                } else if (result.isDenied) {
                    typeof (skipAction) === "function" && skipAction();
                } else {
                    typeof (cancelAction) === "function" && cancelAction();
                }
            });
        },
        warn: function (title, text, action) {
            Swal.fire({
                icon: 'warning',
                title: title,
                html: text,
                showConfirmButton: true,
                showCancelButton: false,
                confirmButtonColor: '#3085d6',
                confirmButtonText: '確定',
                reverseButtons: true
            }).then((result) => {
                if (result.isConfirmed) {
                    typeof (action) === "function" && action();
                }
            })
        },
        TitleHilight: function (string, title) {
            return string.replace("{0}", `<span class='ConfirmKeyWord'>${title}</span>`);
        }
    }
});
