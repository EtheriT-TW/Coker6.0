var LayoutType = 0, IsFaPage = true, loginModal, otherLoginModal, registerModal, forgetModal, resetModal, privacyStatementModal, IsLogin;

function truncateName(name, maxLength = 6) {
    return name.length > maxLength ? name.substring(0, maxLength) + "..." : name;
}

function maskUserName(name) {
    if (name.isNullOrEmpty) return "";
    name = name.trim();
    if (name.length === "") return "";
    if (name.length === 1) return "○";
    if (name.length === 2) return name.charAt(0) + "○";
    return name.charAt(0) + "○" + name.charAt(name.length - 1);
}

function decodeSearchText(value) {
    const text = String(value ?? "");

    try {
        return decodeURIComponent(text);
    } catch {
        // 保留使用者輸入的單獨 %，同時仍可還原 %2F 等有效編碼。
        const normalizedText = text.replace(/%(?![0-9a-f]{2})/gi, "%25");

        try {
            return decodeURIComponent(normalizedText);
        } catch {
            return text;
        }
    }
}

function syncResponsiveHeaderMenu(rootSelector = "#Offcanvas_Mega_Menu") {
    const $menu = $(rootSelector);
    if ($menu.length === 0) return;

    const $menuBody = $menu.find(".offcanvas-body");
    const $collapses = $menuBody.find(".collapse");
    const $collapseToggles = $menuBody.find(".nav-link[data-bs-target][aria-controls]");
    const isDesktop = window.matchMedia("(min-width: 992px)").matches;

    if (isDesktop) {
        $menuBody.removeClass("accordion");
        $collapses.addClass("show");
        $collapseToggles.removeAttr("data-bs-toggle");
        return;
    }

    $menuBody.addClass("accordion");
    $collapses.removeClass("show");
    $collapseToggles.attr("data-bs-toggle", "collapse");
}

function ready() {
    const $conten = $("#main");
    loginModal = $("#LoginModal").length > 0 ? new bootstrap.Modal($("#LoginModal")) : null;
    privacyStatementModal = $("#PrivacyStatementModal").length > 0 ? new bootstrap.Modal($("#PrivacyStatementModal")) : null;
    otherLoginModal = $("#OtherLoginModal").length > 0 ? new bootstrap.Modal($("#OtherLoginModal")) : null;
    registerModal = $("#RegisterModal").length > 0 ? new bootstrap.Modal($("#RegisterModal")) : null;
    forgetModal = $("#ForgetModal").length > 0 ? new bootstrap.Modal($("#ForgetModal")) : null;
    resetModal = $("#ResetModal").length > 0 ? new bootstrap.Modal($("#ResetModal")) : null;
    if (!!local) window.local = local;
    document.querySelector(`[data-rootid="${RootId}"]`)?.classList.add("active");
    $('.navbar-nav > .nav-item').each(function () {
        $this = $(this);
        if ($this.find('.subtitle').length == 0) {
            $this.find('.menu-item').addClass('no-arrow');
        }
    });

    $("link").each(function () {
        var $self = $(this);
        if ($self.data("layouttype") != undefined) {
            LayoutType = $self.data("layouttype");
        }
        if ($self.data("isfapage") != undefined) {
            IsFaPage = $self.data("isfapage");
        }
    });
    window.OrgName = OrgName;
    if (typeof (IsFaPage) == "string") IsFaPage = IsFaPage.toLowerCase() == "true";
    else IsFaPage = false;
    const menuMouseover = function () {
        const item = $(this).find("img");
        if (!!$(item).data("mouseover"))
            $(item).attr("src", $(item).data("mouseover"));
    }
    const menuMouseout = function () {
        const item = $(this).find("img");
        if (!!$(item).data("mouseout"))
            $(item).attr("src", $(item).data("mouseout"));
    }
    $(".menu-item").on("mouseover", menuMouseover);
    $(".menu-item").on("mouseout", menuMouseout);
    $(".menu-item").on("focus", menuMouseover);
    $(".menu-item").on("blur", menuMouseout);
    if ($conten.length > 0) {
        // 主內容的驗證、父選單繼承與組合已由後端 TagHelper 完成。
        $conten.find("[draggable]").removeAttr("draggable");
        if ($conten.find("#CustMain").length > 0) $("#jumpToCenter").attr("href", "#CustMain");
    }
    $(".editTime,.popular").appendTo($conten);
    $(".backstageType").remove();
    CokerI18n.apply(document);
    if (typeof AOS !== 'undefined' && AOS && typeof AOS.init === 'function') {
        AOS.init();
        const content = $conten.get(0);
        if (content && !content.cokerLazyAosBound) {
            content.cokerLazyAosBound = true;
            let refreshTimer;
            // Lazy 圖片載入後可能改變下方動畫區的位置；合併更新避免連續量測。
            content.addEventListener('load', function (event) {
                if (!event.target.matches?.('img[loading="lazy"]')) return;
                window.clearTimeout(refreshTimer);
                refreshTimer = window.setTimeout(function () {
                    if (typeof AOS.refresh === 'function') AOS.refresh();
                }, 100);
            }, true);
        }
    }
    if ($(".search-input").length && co.Directory.normalizeSearchKeyword($(".search-input").val())) {
        const encodedString = decodeSearchText($(".search-input").val());
        const textArea = document.createElement('textarea');
        textArea.innerHTML = encodedString;
        const searchKey = textArea.value;

        $(".search-input").val(searchKey);
        $(".searchText").text($(".search-input").val());
        $("#Search_Result .catalog_frame").attr("data-search-text", $(".search-input").val());
    }

    if ($("body").width() < 992) $("#lanBar").before($("#layout4 #NavbarContent"));

    co.modules.gallery3d();

    if ($(".container .qa,.container-fluid .qa").length > 0) {
        $(".container,.container-fluid").each((i, e) => {
            var $c = $(e);
            if (typeof ($c.attr("id")) == "undefined" && $c.find("qa").length > 0) {
                $c.setRandenId();
            }
            $c.find(".qa .collapse").each((j, c) => {
                $(c).attr("data-bs-parent", `#${$c.attr("id")}`);
                //if (j != 0 || $c.find(".qa .collapse").length == 1) { //不隱藏第一個QA元素
                $(c).collapse("hide");
                //}
            });
        });
    }

    const hashRegex = /^#[a-zA-Z0-9\-_]+$/;
    if (location.hash != "" && hashRegex.test(location.hash) && $(location.hash).length > 0) $(location.hash).goTo(45);
    if ($("video").length > 0) {
        $("video").each(function () {
            if (typeof (this.video) != "undefined") {
                this.video.pause();
                setTimeout(() => {
                    this.video.play().then((res) => {
                        console.log("playing start", res);
                    })
                        .catch((err) => {
                            console.log("error playing", err);
                        });
                }, 0);
            }
        });
    }
    if (location.hash == "#PrivacyStatement") privacyStatementModal.show();
    _c.Search.Init("#Search");
    $(".nav-link").on("focus", function () {
        $(this).trigger("mouseover");
    });
    $(".dropdown-toggle").on("focus", function () {
        // 只在鍵盤導覽導致的焦點下自動展開。
        // 滑鼠點擊會先觸發 focus 再觸發 Bootstrap click，若 focus 先開啟，click 會立即又關閉。
        if (typeof this.matches === "function" && !this.matches(":focus-visible")) return;

        bootstrap.Dropdown.getOrCreateInstance(this).show();
    });
    $(".accesskey[href]").on("click", function (e) {
        const $self = $(this);
        const $target = $($self.attr("href"));
        if ($target.length > 0) {
            $target.goTo();
            $target.attr('tabindex', '-1').trigger("focus");
            $target.on('blur', function () {
                $target.removeAttr('tabindex'); // 移除 tabindex
            });
        }
        return false;
    });
    $("#videoModal").on("hidden.bs.modal", function () {
        $(this).find("iframe").remove();
    });
    $(`[data-bs-target="#videoModal"]`).on("click", function () {
        const self = this;
        const $body = $("#videoModal .modal-body");
        const rx = /^.*(?:(?:youtu.be\/|v\/|vi\/|u\/w\/|embed\/)|(?:(?:watch)??v(?:i)?=|&v(?:i)?=))([^#&?]*).*/;
        let key = "";
        let url = $(self).attr("data-model-target");
        var r = url.match(rx);
        $body.find(".fa-duotone").removeClass("d-none");
        $body.find(".fa-3x")

        if (r != null && r.length > 0) key = r[1];
        if (key != "") {
            if ($body.find("iframe").length == 0) {
                const iframe = $(`<iframe allowfullscreen="allowfullscreen" rel="0" src="https://www.youtube-nocookie.com/embed/${key}?autohide=1" class="h-100"></iframe>`);
                iframe.appendTo($body);
            }
            $body.find(".fa-duotone").addClass("d-none");
            $body.find(".fa-3x").addClass("d-none");
        } else {
            $body.find(".fa-duotone").addClass("d-none");
            $body.find(".fa-3x").addClass("d-none");
        }
    });

    CreateToken().always(function () {
        typeof (PageReady) === "function" && PageReady();
        typeof (HeaderInit) === "function" && HeaderInit();
        typeof (FooterInit) === "function" && FooterInit();
        co.page.init($conten);
        co.page.observe("#ProductDescription > Content");
    });


    if (typeof SearchWord === "string" && SearchWord !== "") {
        const searchText = decodeSearchText(SearchWord);
        const escapedSearchText = searchText.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
        const highlightClass = "highlight";
        const mainContainer = document.querySelector("#main");
        function highlightText(node) {
            const regex = new RegExp(`(${escapedSearchText})`, "g");

            // 確保 node 是純文字節點，且未被標記過
            if (node.nodeType === Node.TEXT_NODE && regex.test(node.nodeValue)) {
                // 檢查父節點是否已包含 highlight 樣式，避免重複替換
                if (node.parentNode && node.parentNode.classList.contains(highlightClass)) {
                    return; // 已處理過則跳過
                }

                const textParts = node.nodeValue.split(regex);
                const fragment = document.createDocumentFragment();

                textParts.forEach((part) => {
                    if (part === searchText) {
                        const span = document.createElement("span");
                        span.className = highlightClass;
                        span.textContent = part;
                        fragment.appendChild(span);
                    } else {
                        fragment.appendChild(document.createTextNode(part));
                    }
                });

                !!node.parentNode && node.parentNode.replaceChild(fragment, node);
            }
        }

        function traverseAndHighlight(node) {
            if (node.nodeType === Node.TEXT_NODE) {
                highlightText(node);
            } else {
                for (let child of node.childNodes) {
                    traverseAndHighlight(child);
                }
            }
        }

        // 初次載入時執行高亮
        if (!!mainContainer) {
            traverseAndHighlight(mainContainer);

            // 監聽 DOM 變化 (適用於 AJAX 或動態內容)
            const observer = new MutationObserver((mutations) => {
                mutations.forEach((mutation) => {
                    mutation.addedNodes.forEach((node) => {
                        if (node.nodeType === Node.TEXT_NODE) {
                            highlightText(node);
                        } else if (node.nodeType === Node.ELEMENT_NODE) {
                            traverseAndHighlight(node);
                        }
                    });
                });
            });

            observer.observe(mainContainer, { childList: true, subtree: true });
        }
    }

    const enterAdModalEl = $('#EnterAdModal')
    var enteradid = enterAdModalEl.data("enteradid")

    if ($('#EnterAdModal').length > 0) {
        var adid = $("#EnterAdModal .modal-content").data("aid");
        // 同一則廣告每位訪客（同瀏覽器）每天只顯示一次，與是否接受 Cookie 無關；以顯示當下記錄，不需等關閉
        const today = new Date();
        const enterAdKey = `${adid}|${today.getFullYear()}-${today.getMonth() + 1}-${today.getDate()}`;
        let lastEnterAd = null;
        try { lastEnterAd = localStorage.getItem("EnterAd_ShowDate"); } catch (_) { /* 儲存空間不可用時照常顯示 */ }
        if (lastEnterAd !== enterAdKey) {
            var enterAdModal = new bootstrap.Modal($("#EnterAdModal"))
            enterAdModal.show();
            try { localStorage.setItem("EnterAd_ShowDate", enterAdKey); } catch (_) { /* 儲存空間不可用時忽略 */ }
            if (adid != "undefined") {
                co.Activity.Exposure(adid).done(function (result) {
                    //console.log(result)
                })
                $("#EnterAdModal img").on("click", function () {
                    co.Activity.Click(adid).done(function (result) {
                        //console.log(result)
                    })
                });
            }
        }
    }

    SiteElementInit();

    $('.btn_refresh').on('click', function (event) {
        event.preventDefault();
        NewCaptcha($LoginImgCaptcha, $InputLoginVCode);
        NewCaptcha($RegisterImgCaptcha, $InputRegisterVCode);
        NewCaptcha($ForgetImgCaptcha, $InputForgetVCode);
        NewCaptcha($ResetImgCaptcha, $InputResetVCode);
    });

    var LoginModal = document.getElementById('LoginModal')
    if (LoginModal != null) {
        LoginModal.addEventListener('show.bs.modal', function (event) {
            NewCaptcha($LoginImgCaptcha, $InputLoginVCode);
            $("#CheckRemember").prop("checked", true);
        })
        LoginModal.addEventListener('hidden.bs.modal', function (event) {
            localStorage.removeItem('gotoMember');
            FormClear(LoginForms, $InputLoginVCode);
        })
    } else {
        $("footer a[href*='Member']").closest("li").addClass("d-none");
    }

    var OtherLoginModal = document.getElementById('OtherLoginModal')
    if (OtherLoginModal != null) {

        OtherLoginModal.addEventListener('show.bs.modal', function (event) {
            loginModal.hide();
        })
        OtherLoginModal.addEventListener('hidden.bs.modal', function (event) {
        })
    }

    var ResetModal = document.getElementById('ResetModal')
    if (ResetModal != null) {
        ResetModal.addEventListener('show.bs.modal', function (event) {
            loginModal.hide();
            NewCaptcha($ResetImgCaptcha, $InputResetVCode);
        })
        ResetModal.addEventListener('hidden.bs.modal', function (event) {
            FormClear(ResetForms, $InputResetVCode)
        })
    }

    var RegisterModal = document.getElementById('RegisterModal')
    if (RegisterModal != null) {
        RegisterModal.addEventListener('show.bs.modal', function (event) {
            loginModal.hide();
            NewCaptcha($RegisterImgCaptcha, $InputRegisterVCode);
        })
        RegisterModal.addEventListener('hidden.bs.modal', function (event) {
            FormClear(RegisterForms, $InputRegisterVCode)
        })
    }

    var ForgetModal = document.getElementById('ForgetModal')
    if (ForgetModal != null) {
        ForgetModal.addEventListener('show.bs.modal', function (event) {
            loginModal.hide();
            NewCaptcha($ForgetImgCaptcha, $InputForgetVCode);
        })
        ForgetModal.addEventListener('hidden.bs.modal', function (event) {
            FormClear(ForgetForms, $InputForgetVCode)
        })
    }
    $("#LoginForm input").on("keypress", function (event) {
        if (event.which == 13) {
            event.preventDefault();
            $("#LoginModal .btn_login").click();
        }
    });
    $(".btn_login").on("click", function () {
        if (SiteFormCheck(LoginForms, $InputLoginVCode)) {
            CaptchaVerify($LoginImgCaptcha, $InputLoginVCode, LoginAction)
        } else {
            $InputLoginVCode.addClass('is-invalid');
            $InputLoginVCode.siblings("div").addClass("me-4 pe-2");
            NewCaptcha($LoginImgCaptcha, $InputLoginVCode)
            $InputLoginVCode.val("");
            Coker.sweet.warning(local.AlertTitle, local.AlertCheckLoginInput, null);
        }
    })
    $("#RegisterForm input").on("keypress", function (event) {
        if (event.which == 13) {
            event.preventDefault();
            $("#RegisterModal .btn_register").click();
        }
    });
    $(".btn_register").on("click", function () {
        var passcheck = PassCheck($("#InputRegisterNewPass"), $("#InputRegisterCheckPass"), $("#RegisterNewPassFeedBack"), $("#RegisterCheckPassFeedBack"))

        $("#InputRegisterNewPass").keyup(function () {
            PassCheck($("#InputRegisterNewPass"), $("#InputRegisterCheckPass"), $("#RegisterNewPassFeedBack"), $("#RegisterCheckPassFeedBack"));
        });

        $("#InputRegisterCheckPass").keyup(function () {
            PassCheck($("#InputRegisterNewPass"), $("#InputRegisterCheckPass"), $("#RegisterNewPassFeedBack"), $("#RegisterCheckPassFeedBack"));
        });

        var formcheck = SiteFormCheck(RegisterForms, $InputRegisterVCode)
        if (passcheck && formcheck) {
            if (!$RegisterAccept.prop("checked")) {
                NewCaptcha($RegisterImgCaptcha, $InputRegisterVCode);
                Coker.sweet.warning(local.AlertTitle, local.AlertAgreeMemberTerms, null, true);
            } else {
                CaptchaVerify($RegisterImgCaptcha, $InputRegisterVCode, RegisterAction)
            }
        } else {
            NewCaptcha($RegisterImgCaptcha, $InputRegisterVCode);
            Coker.sweet.warning(local.AlertTitle, local.AlertCheckRegisterInput, null);
        }
    })
    $("#ForgetForm input").on("keypress", function (event) {
        if (event.which == 13) {
            event.preventDefault();
            $("#ForgetModal .btn_forget").click();
        }
    });
    $(".btn_forget").on("click", function () {
        CaptchaVerify($ForgetImgCaptcha, $InputForgetVCode, ForgetAction)
    })

    $(".btn_backlogin").on("click", function () {
        loginModal.show();
        forgetModal.hide();
    })
    $("#ResetForm input").on("keypress", function (event) {
        if (event.which == 13) {
            event.preventDefault();
            $("#ResetModal .btn_reset").click();
        }
    });
    $(".btn_reset").on("click", function () {
        var passcheck = PassCheck($("#InputResetNewPass"), $("#InputResetCheckPass"), $("#ResetNewPassFeedBack"), $("#ResetCheckPassFeedBack"))

        $("#InputResetNewPass").keyup(function () {
            PassCheck($("#InputResetNewPass"), $("#InputResetCheckPass"), $("#ResetNewPassFeedBack"), $("#ResetCheckPassFeedBack"));
        });

        $("#InputResetCheckPass").keyup(function () {
            PassCheck($("#InputResetNewPass"), $("#InputResetCheckPass"), $("#ResetNewPassFeedBack"), $("#ResetCheckPassFeedBack"));
        });

        var formcheck = SiteFormCheck(ResetForms, $InputResetVCode)
        if (passcheck && formcheck) {
            CaptchaVerify($ResetImgCaptcha, $InputResetVCode, function () {
                ResetAction($(".btn_reset").data("forgetId"));
            })
        } else if (!passcheck) {
            NewCaptcha($ResetImgCaptcha, $InputResetVCode);
            Coker.sweet.warning(local.AlertTitle, local.ErrorPasswordFormatInvalid, null);
        } else if (!formcheck) {
            NewCaptcha($ResetImgCaptcha, $InputResetVCode);
            Coker.sweet.warning(local.AlertTitle, local.ErrorCaptchaInvalid, null);
        }
    })

    $("#ResetModal .btn_resetforget").on("click", function () {
        Coker.sweet.confirm(local.ConfirmSendResetPasswordMailToEmail.format($("#ResetForm").data("Email")), "", local.Yes, local.No, function () {
            $("#InputForgetMail").val($("#ResetForm").data("Email"));
            const resetElement = document.getElementById("ResetModal");
            $(resetElement).one("hidden.bs.modal", function () {
                NewCaptcha($ForgetImgCaptcha, $InputForgetVCode);
                forgetModal.show();
            });
            resetModal.hide();
        })
    })

    $(".btn_cookie_accept").on("click", function () { cookie_accept(true) });
    $(".btn_cookie_reject").on("click", cookie_reject);

    $("#Collapse_Button").on("click", function () {
        $("footer").toggleClass("footer_pack_up");
    });

    //$(".btn_favorites").on("click", AddFavorites);

    var insertdata_string = $(location).attr('search').substring(1, $(location).attr('search').length).split('&');
    var insertdata = {};
    $.each(insertdata_string, function (index, value) {
        insertdata[value.split('=')[0]] = value.split('=')[1];
    });
    if (typeof (insertdata["useraction"]) != "undefined") {
        switch (insertdata["useraction"]) {
            case "accountoping":
                if (typeof (insertdata["openid"]) != "undefined") {
                    Coker.sweet.loading();
                    co.User.AccountOpening(insertdata["openid"]).done(result => {
                        if (result.success) {
                            Coker.sweet.custom("success", "", local.ResultAccountActivated, local.ActionFillMemberProfile, function () {
                                window.location.href = `/${OrgName}/Member`;
                            }, local.ActionMaybeLater, function () {
                                window.history.replaceState({}, document.title, window.location.pathname);
                                location.reload();
                            })
                        } else {
                            if (result.message == "ReSendOrNot") {
                                var data = {};
                                data.OpenId = insertdata["openid"];
                                data.WebsiteId = SiteId;
                                data.WebsiteLink = $(location).attr('origin');
                                data.WebsiteName = $("meta[property='og:site_name'").attr("content");
                                co.sweet.confirm(result.error, "", local.ActionResend, local.Cancel, function () {
                                    Coker.sweet.loading();
                                    co.User.AccountReSendOpening(data).done(result => {
                                        if (result.success) {
                                            Coker.sweet.success(local.InfoResendMemberWelcomeMail, null, false);
                                        } else {
                                            console.log(result.error);
                                            console.log(result.message);
                                        }
                                    });
                                });
                            } else {
                                co.sweet.error(result.error, "", null, false);
                            }
                        }
                    });
                }
                break;
            case "passwordforget":
                if (typeof (insertdata["forgetid"]) != "undefined") {
                    Coker.sweet.loading();
                    co.User.ForgetIdCheck(insertdata["forgetid"]).done(result => {
                        if (result.success) {
                            Swal.close();
                            resetModal.show();
                            $(".btn_reset").data("forgetId", insertdata["forgetid"])
                        } else {
                            co.sweet.error(result.error, "", null, false);
                        }
                    });
                }
                break;
        }
    }

    $(".btn_passtoggle").on("click", function (event) {
        event.preventDefault();
        var $this = $(this);
        switch ($this.text()) {
            case "visibility":
                $this.parent("div").siblings("input").attr("type", "password");
                $this.attr("title", local.ShowPassword);
                $this.text("visibility_off");
                break;
            case "visibility_off":
                $this.parent("div").siblings("input").attr("type", "text");
                $this.attr("title", local.HidePassword);
                $this.text("visibility");
                break;
        }
    });

    var string = $("#TermsModal .modal-body .content").text().toString();
    //console.log(string)
    string = $.trim(string);
    //console.log(string)
    $("#TermsModal .modal-body .content").html(string)

    if ($(".instagram-media").length > 0) {
        var ig_script = document.createElement('script');
        ig_script.src = "//www.instagram.com/embed.js";
        ig_script.async = true;
        document.head.appendChild(ig_script);
    }

    $("footer a[href*='Member']").on("click", function (e) {
        e.preventDefault();
        var $self = $(this);
        if (IsLogin) {
            window.location.href = $self.attr("href");
        } else {
            localStorage.setItem('gotoMember', 'true');
            loginModal.show();
        }
    });

    if ($(".noImageHide").length > 0) {
        $(".noImageHide").each(function () {
            var $self = $(this);
            $self.find("[src='/images/noImg.jpg']").addClass("custom_visibility_hidden");
            $self.find("[src='/images/UploadImg.png']").addClass("custom_visibility_hidden");
        });
    }

    if ($(".btn_downloadEncryptedFile").length > 0) {
        $(".btn_downloadEncryptedFile").on('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            e.stopImmediatePropagation();

            var $this = $(this);
            if (typeof ($(this).data("fid")) === "undefined") {
                Coker.sweet.error("檔案下載發生錯誤", "檔案編號不存在", null, false);
            } else {
                Coker.File.DownloadEncryptedFile($this.data('fid'))
                    .done(function (data, status, xhr) {

                        var contentType = xhr.getResponseHeader("Content-Type") || "";

                        if (contentType.includes("application/json")) {

                            var reader = new FileReader();
                            reader.onload = function () {
                                var result = JSON.parse(reader.result);
                                Coker.sweet.error("預覽或下載失敗", result.errorMessage || "檔案預覽或下載失敗");
                            };
                            reader.readAsText(data);

                            return;
                        }

                        var blob = new Blob([data], { type: contentType });

                        var fileName = "download";
                        var cd = xhr.getResponseHeader("Content-Disposition");

                        if (cd) {
                            var mStar = cd.match(/filename\*\s*=\s*UTF-8''([^;]+)/i);
                            if (mStar && mStar[1]) {
                                fileName = decodeURIComponent(mStar[1].trim());
                            } else {
                                var m = cd.match(/filename\s*=\s*("?)([^\";]+)\1/i);
                                if (m && m[2]) fileName = m[2].trim();
                            }
                        }

                        var blobUrl = window.URL.createObjectURL(blob);

                        var canPreview = contentType.includes("pdf") || contentType.startsWith("image/") || contentType.startsWith("text/");

                        if (canPreview) window.open(blobUrl, "_blank");
                        else {
                            var link = document.createElement("a");
                            link.href = blobUrl;
                            link.download = fileName;

                            document.body.appendChild(link);
                            link.click();
                            document.body.removeChild(link);
                        }

                        setTimeout(function () {
                            window.URL.revokeObjectURL(blobUrl);
                        }, 1000);
                    })
                    .fail(function (jqXHR) {
                        Coker.sweet.error("預覽或下載失敗", jqXHR.responseText.split('{"StatusCode"')[0].trim() || "系統錯誤，請稍後再試");
                    });
            }
        });
    }

    var $GetDay = $(".get-day");
    if ($GetDay.length > 0) {
        const today = new Date().getDay();
        $GetDay.data('day', today);
        var $changetext = $GetDay.find('[data-getdaytext="true"]');
        if ($changetext.length > 0) {
            var html = $GetDay.find(`.day${today}`).html();
            $changetext.html(html);
        }
    }
}

function SiteElementInit() {
    $InputLoginVCode = $("#InputLoginVCode");
    $LoginImgCaptcha = $('#LoginImgCaptcha');
    LoginForms = $('#LoginForm');
    $LoginMail = $("#InputLoginMail")
    $LoginPass = $("#InputLoginPass")
    $LoginRemember = $("#CheckRemember")

    $InputRegisterVCode = $("#InputRegisterVCode");
    $RegisterImgCaptcha = $('#RegisterImgCaptcha');
    RegisterForms = $('#RegisterForm');
    $RegisterMail = $("#InputRegisterMail")
    $RegisterName = $("#InputRegisterName")
    $RegisterAccept = $("#CheckAccept")

    $InputForgetVCode = $("#InputForgetVCode");
    $ForgetImgCaptcha = $('#ForgetImgCaptcha');
    ForgetForms = $('#ForgetForm');

    $InputResetVCode = $("#InputResetVCode");
    $ResetImgCaptcha = $('#ResetImgCaptcha');
    ResetForms = $('#ResetForm');
}
function cookie_accept(isnew) {
    if (isnew) {
        Coker.Token.AgreePrivacy().done(function (result) {
            if (result.success) {
                localStorage.setItem(`AgreePrivacy`, true);
                localStorage.setItem("AgreeTime", result.message);
                $("#Cookie").removeClass("show");
            } else {
                console.log("AgreePrivacy Fail", result)
            }
        });
    } else {
        localStorage.setItem(`AgreePrivacy`, true);
        $("#Cookie").removeClass("show");
    }
}
function cookie_reject() {
    $("#Cookie").removeClass("show")
}
function CreateToken() {
    return Coker.Token.EnsureToken().done(function (result) {
        if (result && result.success && result.token) {
            CheckToken();
        } else if (Coker.api && typeof Coker.api.clearAuth === "function") {
            Coker.api.clearAuth();
        }
    }).fail(function () {
        if (Coker.api && typeof Coker.api.clearAuth === "function") Coker.api.clearAuth();
    });
}
function CheckToken() {
    Coker.Token.CheckToken().done(function (result) {
        if (result.success) {
            if (result.isLogin && result.name != "") {
                IsLogin = true;
                var maskedName = maskUserName(result.name);
                $("#HiUser > .name").text(local.GreetingUser.format(truncateName(result.name)));
                $("#HiUser").attr("title", local.GreetingUser.format(result.name));
                $("#MenuHiUser > .name").text(local.GreetingUser.format(maskedName));
                $("#HiUser").removeClass("d-none");
                $("#MenuHiUser").removeClass("d-none");
                $("#userlogin").addClass("d-none");
            }
            if ($("#Cart_Dropdown_Parent").length > 0) {
                CartDropInit();
            }
            if (window.location.pathname == `/${OrgName}/ShoppingCar`) {
                var search = window.location.search;
                if (search == "") CardDataGet();
                else if ($.isNumeric(search.substring(1)) || window.location.search.substring(1).startsWith("PaymentError")) {
                    if (localStorage.getItem("lastSaveToken") == result.token && localStorage.getItem("lastSaveTime") != null) {
                        var tokenSaveTime = new Date(localStorage.getItem('lastSaveTime'));
                        var fifteenMinutesAgo = new Date(Date.now() - 15 * 60 * 1000);

                        if (tokenSaveTime > fifteenMinutesAgo) {
                            Coker.Token.CheckToken(localStorage.getItem("lastSaveToken")).done(function (result) {
                                if (result.success) {
                                    if (result.isLogin && result.name != "") {
                                        IsLogin = true;
                                        $("#HiUser > .name").text(local.GreetingUser.format(truncateName(result.name)));
                                        $("#MenuHiUser > .name").text(local.GreetingUser.format(result.name));
                                        $("#HiUser").removeClass("d-none");
                                        $("#MenuHiUser").removeClass("d-none");
                                        $("#UserLogin").addClass("d-none");
                                        $("#memberLogin").addClass("d-none");
                                    }
                                    localStorage.setItem("token", result.token);
                                    localStorage.setItem("lastSaveTime", null);
                                }
                            });
                        }
                    }
                }
            }
            if (result.agreePrivacy) cookie_accept(false);
            else {
                if (localStorage.getItem('AgreeTime') != null) {
                    var agreeSaveTime = new Date(localStorage.getItem('AgreeTime'));
                    var oneYearAgo = new Date();
                    oneYearAgo.setFullYear(oneYearAgo.getFullYear() - 1);
                    if (agreeSaveTime > oneYearAgo) {
                        cookie_accept(false);
                    } else {
                        localStorage.removeItem("AgreePrivacy")
                        localStorage.removeItem("AgreeTime")
                        $("#Cookie").addClass("show")
                    }
                } else {
                    $("#Cookie").addClass("show")
                }
            }
        }
    })
}

function updateRightClickLock() {
    if (document.body.classList.contains("no-right-click")) {
        // 禁用右鍵
        document.addEventListener("contextmenu", disableContextMenu);
        // 禁用複製
        document.addEventListener("copy", disableCopy);
        // 禁用開發者工具
        document.addEventListener("keydown", disableDevTools);
    } else {
        // 解除所有限制
        document.removeEventListener("contextmenu", disableContextMenu);
        document.removeEventListener("copy", disableCopy);
        document.removeEventListener("keydown", disableDevTools);
    }
}

// 禁用右鍵
function disableContextMenu(event) {
    event.preventDefault();
}

// 禁用複製
function disableCopy(event) {
    event.preventDefault();
    alert(local.ErrorCopyNotAllowed);
}

// 禁用 F12、Ctrl+U、Ctrl+Shift+I
function disableDevTools(event) {
    if (event.key === "F12" ||
        (event.ctrlKey && event.shiftKey && event.key === "I") ||
        (event.ctrlKey && event.key === "U")) {
        event.preventDefault();
    }
}

// 頁面載入時檢查
document.addEventListener("DOMContentLoaded", updateRightClickLock);

//function AddFavorites() {
//    var $self = $(this).children('i');
//    var $self_parent = $self.parents("li").first();

//    if ($self.hasClass("fa-solid")) {
//        Coker.sweet.confirm("確定將商品從收藏中移除？", "該商品將會從收藏中移除，且不可復原。", "確認移除", "取消", function () {
//            $self.removeClass('fa-solid');
//            if ($self.hasClass('fav_item')) {
//                $self_parent.remove();
//                Coker.sweet.success("成功移除商品", null, true);
//            }
//        });
//    } else {
//        $self.addClass('fa-solid');
//        Coker.sweet.success("成功加入收藏", null, true);
//    }
//}
function SiteFormCheck(Forms, $input) {
    $input.addClass('is-invalid');
    var Check = false;
    Array.from(Forms).forEach(form => {
        if (form.checkValidity()) {
            Check = true;
        }
        form.classList.add('was-validated');
    })
    return Check;
}
function CaptchaVerify($self, $input, SuccessAction) {
    var code = $input.val();
    if (code != "") {
        $.ajax('/api/Captcha/Validate?id=' + $self.data("id") + '&code=' + code, {
            dataType: "JSON",
            success: function (result) {
                if (result.success) {
                    $input.removeClass('is-invalid');
                    $input.addClass('is-valid');
                    SuccessAction();
                } else {
                    $input.addClass('is-invalid');
                    $input.siblings("div").addClass("me-4 pe-2");
                    NewCaptcha($self, $input)
                    $input.val("");
                    Coker.sweet.warning(local.AlertTitle, result.error || local.ErrorCaptchaInvalid, null);
                }
            }
        })
    } else {
        $input.addClass('is-invalid');
        $input.siblings("div").addClass("me-4 pe-2");
        NewCaptcha($self, $input)
        $input.val("");
        Coker.sweet.warning(local.AlertTitle, local.AlertCheckCaptchaInput, null);
    }
}
function LoginAction() {
    Coker.sweet.loading();
    var gotoMember = localStorage.getItem('gotoMember');
    loginModal.hide();
    var data = co.Form.getJson($("#LoginForm").attr("id"));
    data.WebsiteId = SiteId
    data.Remember = $("#CheckRemember").prop("checked");
    co.User.Login(data).done((result) => {
        if (result.success) {
            Coker.sweet.success(local.WelcomeBack, function () {
                if (gotoMember == "true") {
                    window.location.href = `/${OrgName}/Member`;
                } else {
                    location.href = window.location.origin + window.location.pathname;
                }
            }, false);
        } else {
            switch (result.message) {
                case local.ResendActivationMail:
                    Coker.sweet.confirm(result.error, "", result.message, local.CloseWindow, function () {
                        Coker.sweet.loading();
                        data.WebsiteLink = $(location).attr('origin');
                        data.WebsiteName = $("meta[property='og:site_name'").attr("content");
                        co.User.AccountReSendOpening(data).done(result => {
                            if (result.success) {
                                Coker.sweet.success(local.SystemResendingActivationMail, null, false);
                            } else {
                                console.log(result.error);
                                console.log(result.message);
                            }
                        });
                    });
                    break;
                default:
                    Coker.sweet.error(result.error, null, false);
                    break;
            }
            NewCaptcha($LoginImgCaptcha, $InputLoginVCode);
        }
    })
}
function RegisterAction() {
    Coker.sweet.loading();
    var data = co.Form.getJson($("#RegisterForm").attr("id"));
    data.WebsiteId = SiteId;
    data.WebsiteLink = $(location).attr('origin');
    data.WebsiteName = $("meta[property='og:site_name'").attr("content");
    co.User.AddUser(data).done((result) => {
        if (result.success) {
            Coker.sweet.success("<div>註冊成功</div><div>您將收到開通帳號的通知信</div><div>請至信箱確認以完成帳號開通</div>", null, false);
            registerModal.hide();
        } else {
            switch (result.message) {
                case "重新寄送通知信":
                    Coker.sweet.confirm(result.error, "", result.message, "關閉視窗", function () {
                        Coker.sweet.loading();
                        co.User.AccountReSendOpening(data).done(result => {
                            if (result.success) {
                                Coker.sweet.success("系統將重新發送『加入會員通知』信函至您所登錄之E-Mail中。請靜候開通帳號通知信。", null, false);
                            } else {
                                Coker.sweet.error("發生未知錯誤", "", null, false);
                                console.log(result.error);
                                console.log(result.message);
                            }
                        });
                    });
                    break;
                case "郵箱已存在":
                    Coker.sweet.info(result.error, null);
                    break;
                default:
                    Coker.sweet.error(result.error, null, true);
                    break;
            }
            NewCaptcha($RegisterImgCaptcha, $InputRegisterVCode);
        }
    })
}
function ForgetAction() {
    Coker.sweet.loading();
    var data = co.Form.getJson($("#ForgetForm").attr("id"));
    data.WebsiteId = SiteId;
    data.WebsiteLink = $(location).attr('origin');
    data.WebsiteName = $("meta[property='og:site_name'").attr("content");
    co.User.PasswordForget(data).done((result) => {
        if (result.success) {
            Coker.sweet.success(local.SystemSendingResetMail, null, false);
            forgetModal.hide();
        } else {
            Coker.sweet.error(result.error, null, true);
            NewCaptcha($ForgetImgCaptcha, $InputForgetVCode);
        }
    })
}
function ResetAction(forgetid) {
    var data = co.Form.getJson($("#ResetForm").attr("id"));
    data.ForgetId = forgetid;
    data.WebsiteId = SiteId;
    co.User.PasswordChange(data).done((result) => {
        if (result.success) {
            Coker.sweet.success(local.PasswordResetSuccess, function () {
                if (co.api && typeof co.api.clearAuth === "function") co.api.clearAuth();

                // 密碼已重設，移除一次性連結參數，避免重新整理時再次進入重設流程。
                window.history.replaceState({}, document.title, window.location.pathname);

                // Bootstrap modal 有關閉動畫；等重設視窗完全關閉後再顯示登入視窗，
                // 否則兩個 modal 切換時可能只關閉舊視窗而沒有開啟新視窗。
                const resetModalElement = document.getElementById("ResetModal");
                if (resetModalElement && resetModal) {
                    $(resetModalElement).one("hidden.bs.modal", function () {
                        loginModal?.show();
                    });
                    resetModal.hide();
                } else {
                    loginModal?.show();
                }
            }, false);
        } else {
            switch (result.message) {
                case local.PasswordIncorrect:
                    Coker.sweet.confirm(result.error, "", `${local.ForgotPassword}?`, local.Confirm, function () {
                        $("#ResetModal .btn_resetforget").click();
                    })
                    NewCaptcha($ResetImgCaptcha, $InputResetVCode);
                    break;
                default:
                    Coker.sweet.error(result.error, null, true);
                    NewCaptcha($ResetImgCaptcha, $InputResetVCode);
                    break;
            }
        }
    })
}
function NewCaptcha($self, $input, name = "") {
    if (!$self.length) return;

    if (!$self.data("id")) {
        $self.data("id", createCaptchaId(name));
    }

    const captchaKey = $self.data("id");
    const $form = $self.closest("form");

    let $captchaId = $form.find("[name='captchaId']").first();

    if (!$captchaId.length) {
        $captchaId = $('<input type="hidden" name="captchaId" />');
        $form.append($captchaId);
    }

    $captchaId.val(captchaKey);

    $input.val("");

    // Fetch first so HTTP errors never become a broken image. Keep state local
    // to this image; another visitor's CAPTCHA is independent on the server.
    const request = {};
    $self.data("captchaRequest", request);
    let $notice = $self.data("captchaNotice");
    if (!$notice) {
        $notice = $('<span class="captcha-notice"><span role="status" aria-live="polite"></span> <button type="button" class="btn btn-link p-0">重新取得驗證碼</button></span>');
        $notice.find("button").on("click", function () {
            NewCaptcha($self, $input, name);
        });
        $self.after($notice);
        $self.data("captchaNotice", $notice);
    }

    function showNotice(message, retry) {
        $self.hide();
        $notice.find('[role="status"]').text(message);
        $notice.find("button").toggle(retry);
        $notice.show();
    }

    const oldUrl = $self.data("captchaObjectUrl");
    $self.off("load.captchaImage error.captchaImage").hide().removeAttr("src");
    if (oldUrl) {
        URL.revokeObjectURL(oldUrl);
        $self.removeData("captchaObjectUrl");
    }
    showNotice("驗證碼載入中…", false);

    fetch(`/api/Captcha/index?id=${encodeURIComponent(captchaKey)}&v=${Date.now()}`, {
        credentials: "same-origin",
        cache: "no-store"
    }).then(async response => {
        if (!response.ok) {
            let message = "驗證碼暫時無法載入，請重新取得驗證碼";
            if (response.status === 429) {
                const result = await response.json().catch(() => null);
                message = result?.error || "操作過於頻繁，請稍後再試";
            }
            const error = new Error(message);
            error.captchaMessage = message;
            throw error;
        }
        return response.blob();
    }).then(blob => {
        if ($self.data("captchaRequest") !== request) return;
        const objectUrl = URL.createObjectURL(blob);
        $self.data("captchaObjectUrl", objectUrl);
        $self.one("load.captchaImage", function () {
            URL.revokeObjectURL(objectUrl);
            $self.removeData("captchaObjectUrl");
            $notice.hide();
            $self.show();
        }).one("error.captchaImage", function () {
            URL.revokeObjectURL(objectUrl);
            $self.removeData("captchaObjectUrl");
            showNotice("驗證碼暫時無法載入，請重新取得驗證碼", true);
        }).attr("src", objectUrl);
    }).catch(error => {
        if ($self.data("captchaRequest") !== request) return;
        showNotice(error.captchaMessage || "驗證碼暫時無法載入，請重新取得驗證碼", true);
    });
}

function createCaptchaId(name) {
    const prefix = name || "Captcha";

    if (window.crypto && typeof window.crypto.randomUUID === "function") {
        return `${prefix}_${window.crypto.randomUUID()}`;
    }

    return `${prefix}_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 10)}`;
}
function FormClear(form, $input) {
    form.removeClass('was-validated')
    $input.siblings("div").removeClass("me-4 pe-2")
    $input.removeClass('is-invalid');
    $LoginMail.val("");
    $LoginPass.val("");
    $RegisterMail.val("");
    $RegisterName.val("");

    $("#InputRegisterNewPass").val("");
    $("#RegisterNewPassFeedBack").val("");
    $("#InputRegisterCheckPass").val("");
    $("#RegisterCheckPassFeedBack").val("");

    $("#InputResetNewPass").val("");
    $("#ResetNewPassFeedBack").val("");
    $("#InputResetCheckPass").val("");
    $("#ResetCheckPassFeedBack").val("");

    $RegisterAccept.prop('checked', false);
    $input.val("");
}
function PassCheck($NewPass, $CheckPass, $NewPassFeedBack, $CheckPassFeedBack) {

    var hasNum = /[0-9]/, hasUpper = /[A-Z]/, hasLower = /[a-z]/, hasSpesym = /[^\a-\z\A-\Z0-9]/g;

    $NewPass.addClass("is-invalid");
    $CheckPass.addClass("is-invalid");

    var password = $NewPass.val();
    var check = 0;

    if (password.length >= 8) {
        if (password.length <= 32) {
            if (hasNum.test(password)) check += 1;
            if (hasUpper.test(password)) check += 1;
            if (hasLower.test(password)) check += 1;
            if (hasSpesym.test(password)) check += 1;

            if (check >= 3) {
                $NewPass.removeClass("is-invalid");
                $NewPass.addClass("is-valid");
                $NewPassFeedBack.text("　");
                if ($CheckPass.val() == password) {
                    $CheckPass.removeClass("is-invalid");
                    $CheckPass.addClass("is-valid");
                    $CheckPassFeedBack.text("　");
                    return true;
                } else {
                    $CheckPassFeedBack.text(local.ErrorPasswordNotMatch);
                }
            } else {
                $NewPassFeedBack.text(local.ErrorPasswordFormatInvalid);
                $CheckPassFeedBack.text(local.ErrorPasswordFormatInvalid);
            }
        } else {
            $NewPassFeedBack.text(local.AlertPasswordMax32);
            $CheckPassFeedBack.text(local.ErrorPasswordFormatInvalid);
        }
    } else {
        $NewPassFeedBack.text(local.AlertPasswordMin8);
        $CheckPassFeedBack.text(local.ErrorPasswordFormatInvalid);
    }
    return false;
}

$.fn.extend({
    goTo: function (offset) {
        $('html, body').animate({ scrollTop: $(this).offset().top + (!!offset ? offset : 0) }, 0);
    },
    setRandenId: function (i) {
        const $self = $(this);
        let className = typeof ($self.attr('class')) != "undefined" && $self.attr('class') != "" ? $self.attr('class').split(/\s+/)[0] + "Id" : "";
        let order = !!i ? i : 0;
        if (className == "") className = "RandenId";
        let id = className + (order == 0 ? "" : order);
        if ($(`#${id}`).length == 0) $self.attr("id", id);
        else $self.setRandenId(order + 1);
    }
});
