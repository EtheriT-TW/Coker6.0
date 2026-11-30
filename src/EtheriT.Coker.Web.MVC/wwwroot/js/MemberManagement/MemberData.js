var new_pass_show = false, check_pass_show = false, isMailLock = false, BasicInfoFilled = false, LoginMailFilled = false, PassIsCheck = true
var BasicInfoForm, LoginMailForm
var $btn_mail_lock, $btn_newpass_lock, $btn_checkpass_lock, $newpass, $passcheck, $NewPassFeedBack, $Tags
var $member_number, $name, $sex, $status, $level, $email_basic, $birthday, $cellphone, $telphone_area, $telphone, $telphone_ext, $address_city, $address_town, $address, $email_login, $newpass, $passcheck, $memberPoint
var member_list, keyId
let isInit = false;
let isCustomerPrivacyMasked = false;
let pendingMemberHash = null;
const memberListNumber = new Intl.NumberFormat("zh-TW", { maximumFractionDigits: 2 });
const memberListPercent = new Intl.NumberFormat("zh-TW", { style: "percent", maximumFractionDigits: 1 });
const memberAccountStatuses = [
    { id: 0, text: "未開通", tone: "inactive" },
    { id: 1, text: "正常", tone: "active" },
    { id: 2, text: "停權", tone: "suspended" },
    { id: 3, text: "鎖定", tone: "locked" }
];

function PageReady() {
    loadMemberListSummary();
    ManagementDataCollapse();

    OrderDetailsPosition();

    co.Zipcode.init("#TWzipcode");

    ElementInit();

    $(window).resize(function () {
        ManagementDataCollapse();
        OrderDetailsPosition();
    });

    Coker.Member.GetAllRole().done(function (result) {
        if (result.length > 0) {
            $.each(result, function (index, data) {
                $("#MemberLevel").append(`<option value="${data.id}">${data.name}</option>`)
            })
        }
    });

    if ($email_login.val() != "") {
        $(".btn_mail_lock > span").text("lock");
        $email_login.attr("disabled", "disabled");
        isMailLock = true;
    }

    $("#MemberForm").on("submit", function (e) {
        e.preventDefault();
        DataSave();
    });
    $(".btn_resendCreateNoticeMail").on("click", function (e) {
        e.preventDefault();
        co.Member.ResendFrontUserCreateNoticeMail(keyId).done(function (resulte) {
            if (resulte.success) co.sweet.success("已成功寄出會員建立通知信");
        });
    });

    $(".btn_forgetPassword").on("click", ForgetPassword);

    $(".btn_back").on("click", function () {
        Coker.sweet.confirm("返回會員管理", "資料將不被保存", "確定", "取消", function () {
            history.back();
        });
    })

    $email_login.keyup(function () {
        LoginMailFilled = FormCheck(LoginMailForm);
    });
    $newpass.keyup(function () {
        PassIsCheck = PassCheck();
    });
    $passcheck.keyup(function () {
        PassIsCheck = PassCheck();
    });

    $btn_mail_lock.on("click", function (event) {
        event.preventDefault();
        event.stopPropagation();
        mail_lock($(this));
    });
    $btn_newpass_lock.on("click", function (event) {
        event.preventDefault();
        event.stopPropagation();
        new_pass_show = PassDisplay($(this), new_pass_show)
    });
    $btn_checkpass_lock.on("click", function (event) {
        event.preventDefault();
        event.stopPropagation();
        check_pass_show = PassDisplay($(this), check_pass_show)
    });

    if ("onhashchange" in window) {
        window.onhashchange = hashChange;
    } else {
        setInterval(hashChange, 1000);
    }
}

function ElementInit() {
    if (isInit) return;
    BasicInfoForm = $("#MemberData > form")
    LoginMailForm = $("#LoginData form")
    $btn_mail_lock = $(".btn_mail_lock")
    $btn_newpass_lock = $(".btn_newpass_lock")
    $btn_checkpass_lock = $(".btn_checkpass_lock")
    $NewPassFeedBack = $("#NewPassFeedBack");
    $CheckPassFeedBack = $("#CheckPassFeedBack");
    $Tags = $("#UserTagStatistics .tags>ul")

    $member_number = $(".member_number")
    $name = $("#InputName");
    $sex = $("input[name=RadioGender]");
    $status = $("select[name='MemberStatus']");
    $level = $("select[name='MemberLevel']");
    $email_basic = $("#InputMailBasic");
    $birthday = $("#InputBirthday");
    $cellphone = $("#InputCellPhone");
    $telphone_area = $("#InputTelPhoneArea");
    $telphone = $("#InputTelPhone");
    $telphone_ext = $("#InputTelPhoneExt");
    $address_city = $("select[name='county']");
    $address_town = $("select[name='district']");
    $address = $("#InputAddress");
    $email_login = $("#InputMailLogin")
    $newpass = $("#InputPasswordNew");
    $passcheck = $("#InputPasswordCheck");
    $memberPoint = $("#bonusPoint");
    isInit = true;
}
function FormDataClear() {
    ElementInit();
    setCustomerPrivacyReadOnly(false);
    $name.val("");
    $sex.each(function () {
        if ($(this).val() == 3) {
            $(this).prop("checked", true);
        }
    })
    $status.val("");
    $level.val("");
    $email_basic.val("");
    $cellphone.val("");
    $telphone_area.val("");
    $telphone.val("");
    $telphone_ext.val("");
    $address_city.val("");
    $address_town.val("");
    $address.val("");
    $email_login.val("");
    $newpass.val("");
    $passcheck.val("");
    $birthday.val("");
    $memberPoint.text(0);

    $("#MemberLevel ").val(0);
    $(".latest_order").children().not(".no_clear").remove();
}
function contentReady(e) {
    member_list = e;
    HashDataEdit();
}

function loadMemberListSummary() {
    const summary = $(".member-list-summary");
    summary.attr("aria-busy", "true");
    $.ajax({
        url: summary.data("summaryUrl"),
        headers: co.Data.Header,
        cache: false
    }).done(function (data) {
        const count = value => memberListNumber.format(value) + " 人";
        const share = value => memberListPercent.format(data.total > 0 ? value / data.total : 0);
        $("#MemberSummaryTotal").text(count(data.total));
        $("#MemberSummaryNew").text(count(data.newThisMonth));
        $("#MemberSummaryLastMonth").text(count(data.newLastMonth));
        $("#MemberSummaryPurchases").text(count(data.withPurchases));
        $("#MemberSummaryPurchaseShare").text(share(data.withPurchases));
        $("#MemberSummaryInactive").text(count(data.inactive));
        $("#MemberSummaryInactiveShare").text(share(data.inactive));
        $("#MemberSummarySuspended").text(count(data.suspended));
        $("#MemberSummarySuspendedShare").text(share(data.suspended));
        $("#MemberSummaryError").addClass("d-none");
    }).fail(function () {
        $("#MemberSummaryError").removeClass("d-none");
    }).always(function () {
        summary.attr("aria-busy", "false");
    });
}

function memberBonusCell(container, cell) {
    $(container).text(memberListNumber.format(cell.value ?? 0) + " 點");
}

function memberTotalCell(container, cell) {
    $(container).text("$" + memberListNumber.format(cell.value ?? 0));
}

function memberPurchaseCountCell(container, cell) {
    $(container).text(memberListNumber.format(cell.value) + " 次");
}

function memberLastPurchaseCell(container, cell) {
    $(container).text(cell.value == null ? "無" : cell.text);
}

function memberRoleCell(container, cell) {
    if (cell.text) {
        $("<span>").addClass("member-list-badge member-list-badge-role").text(cell.text).appendTo(container);
    } else {
        $(container).text("—");
    }
}

function memberStatusCell(container, cell) {
    const status = memberAccountStatuses.find(item => item.id === cell.value);
    if (status) {
        $("<span>").addClass("member-list-badge member-list-badge-" + status.tone).text(status.text).appendTo(container);
    } else {
        $(container).text("—");
    }
}

function hashChange(e) {
    if (!!e) {
        HashDataEdit();
        e.preventDefault();
    } else {
        console.log("HashChange錯誤")
    }
}
function getMemberLevel(e) {
    return {
        store: DevExpress.data.AspNet.createStore({
            key: "id",
            loadUrl: '/api/Member/GetAllRole',
        }),
        onBeforeSend: function (method, options) {
            options.headers = co.Data.Header;
        },
    };
}

function HashDataEdit() {
    const hash = window.location.hash;
    if (!hash) {
        pendingMemberHash = null;
        BackToList();
        return;
    }
    if (pendingMemberHash === hash) return;

    const match = /^#(\d+)$/.exec(hash);
    const id = match ? Number(match[1]) : NaN;
    if (!Number.isSafeInteger(id)) {
        window.location.hash = "";
        return;
    }

    pendingMemberHash = hash;
    FormDataClear();
    if (id === 0) {
        keyId = 0;
        MoveToContent();
        return;
    }

    co.Member.GetFront(id).done(function (result) {
        if (window.location.hash !== hash) return;
        if (!result) {
            window.location.hash = "";
            return;
        }
        keyId = id;
        MoveToContent();
        FormDataSet(result);
    }).fail(function () {
        if (window.location.hash === hash) window.location.hash = "";
    });
}
function editButtonClicked(e) {
    window.location.hash = e.row.key;
}
function FormDataSet(result) {
    //FormDataClear();
    $member_number.text(result.id)
    $(".link_history").attr("href", `/OrderManagement?mid=${result.id}`)

    $name.val(result.name);
    $sex.each(function () {
        if ($(this).val() == result.sex) {
            $(this).prop("checked", true);
        }
    })
    $status.val(result.status);
    $memberPoint.text(result.bonus);
    if (result.level != null) {
        $level.val(result.level);
    }
    $email_basic.val(result.email);
    $cellphone.val(result.cellPhone);
    if (result.birthday) {
        const date = result.birthday.substring(0, 10);
        $birthday.val(date);
    }
    if (result.telPhone != null) {
        var telphone_split = result.telPhone.split("-");
        $telphone_area.val(telphone_split[0]);
        if (telphone_split.length > 1) {
            var telphone_split2 = telphone_split[1].split("#");
            $telphone.val(telphone_split2[0]);
            if (telphone_split2.length > 1) $telphone_ext.val(telphone_split2[1]);
        }
    }
    if (result.address != null) {
        co.Zipcode.setData({
            el: $("#TWzipcode"),
            addr: result.address
        });
    }
    $Tags.empty();
    if (result.tags.length > 0) {
        $Tags.removeClass("d-none");
        $(result.tags).each(function () {
            $Tags.append($("<li>").text(this));
        });
    } else $Tags.addClass("d-none");
    $email_login.val(result.email);
    setCustomerPrivacyReadOnly(result.isCustomerPrivacyMasked === true);
    Coker.Member.GetHistoryOrder(result.uuid).done(function (result) {
        if (result.length > 0) {
            $.each(result, function (index, data) {
                var frame = $($("#TemplateMemberOrder").html()).clone();
                frame.data("Oid", data.id);
                frame.find("*").each(function () {
                    var $self = $(this);
                    if (typeof ($self.data("key")) != "undefined") {
                        var key = $self.data("key");
                        switch (key) {
                            case "id":
                                $self.text(("000000000" + data[key]).slice(-9));
                                break;
                            case "link":
                                $self.attr("href", `/OrderManagement#${data.id}`);
                                break;
                            default:
                                $self.text(data[key]);
                                break;
                        }
                    }
                });
                $(".latest_order > .title").after(frame);
                if (!$(".latest_order a").hasClass("d-flex")) $(".latest_order a").addClass("d-flex")
                if (!$(".nodata").hasClass("d-none")) $(".nodata").addClass("d-none")
            });
        } else {
            if ($(".latest_order a").hasClass("d-flex")) $(".latest_order a").removeClass("d-flex")
            if ($(".nodata").hasClass("d-none")) $(".nodata").removeClass("d-none")
        }
    });

    $(".order_data").each(function () {
        var $self_status = $(this).children("div").children(".status");
        ($self_status.text() == "出貨中") && $self_status.addClass("bg_fluorescent");
    });
}
function Update(success_text, error_text) {
    var sex = 3
    $sex.each(function () {
        if ($(this).is(":checked")) {
            sex = $(this).val();
        }
    })
    const addressParts = [
        $address_city.val(),
        $address_town.val(),
        $address.val()
    ].filter(Boolean);

    co.Member.FrontAddUpdate({
        Id: keyId,
        Name: $name.val(),
        Sex: sex,
        Status: $status.val(),
        Level: $level.val(),
        Email: $email_basic.val(),
        Birthday: $birthday.val(),
        CellPhone: $cellphone.val(),
        TelPhone: $telphone_area.val() == "" ? "" : $telphone_area.val() + "-" + $telphone.val() + ($telphone_ext.val() == "" ? "" : "#" + $telphone_ext.val()),
        Address: addressParts.length ? addressParts.join(" ") : null,
        RoleId: $("#MemberLevel ").val(),
    }).done(function (result) {
        if (!result.success) {
            Coker.sweet.error("儲存失敗", result.error || error_text, null, false);
            return;
        }
        Coker.sweet.success(success_text, null, true);
        setTimeout(function () {
            BackToList();
            member_list.component.refresh();
            loadMemberListSummary();
        }, 1000);
    }).fail(function () {
        Coker.sweet.error("錯誤", error_text, null, true);
    });
}
function DataSave() {
    if (isCustomerPrivacyMasked) {
        Coker.sweet.error("無法儲存", "目前為客戶隱私資訊遮蔽狀態", null, false);
        return;
    }

    BasicInfoFilled = FormCheck(BasicInfoForm);
    if (BasicInfoFilled) {
        Coker.sweet.confirm("即將儲存", "確認儲存會員資料?", "儲存", "取消", function () {
            Update("資料儲存成功", "資料儲存發生未知錯誤");
        });
    } else {
        Coker.sweet.error("資料填寫有誤", "請確認填寫資料是否正確", null, false);
    }
}
function ForgetPassword() {
    co.Member.ForgetPassword(keyId).done(function (resulte) {
        if (resulte.success) co.sweet.success("已成功寄出忘記密碼驗證信");
        else co.sweet.error(resulte.error);
    });
}
function FormCheck(Forms) {
    var Check = false;
    Array.from(Forms).forEach(form => {
        if (form.checkValidity()) {
            Check = true;
        }
        form.classList.add('was-validated')
    })
    return Check;
}
function PassCheck() {
    let typesCount = 0;
    const password = $newpass.val();
    $btn_newpass_lock.addClass("pe-4");
    $btn_checkpass_lock.addClass("pe-4");
    $newpass.addClass("is-invalid");
    $passcheck.addClass("is-invalid");
    if (password.length >= 8 && password.length <= 30) {
        if (co.Member.isValidPassword(password)) {
            $newpass.removeClass("is-invalid");
            $newpass.addClass("is-valid");
            if ($passcheck.val() == $newpass.val()) {
                $passcheck.removeClass("is-invalid");
                $passcheck.addClass("is-valid");
                return true;
            } else {
                $CheckPassFeedBack.text("密碼不相符");
            }
        } else {
            $NewPassFeedBack.text("密碼格式有誤");
            $CheckPassFeedBack.text("密碼格式有誤");
        }
    } else {
        if ($newpass.val().length == 0 && $passcheck.val().length == 0) {
            $newpass.removeClass("is-invalid");
            $passcheck.removeClass("is-invalid");
            $newpass.removeClass("is-valid");
            $passcheck.removeClass("is-valid");
            $btn_newpass_lock.removeClass("pe-4");
            $btn_checkpass_lock.removeClass("pe-4");
            return true;
        } else {
            $NewPassFeedBack.text("密碼長度需在8-30個字元。");
            $CheckPassFeedBack.text("密碼格式有誤");
        }
    }
    return false;
}
function mail_lock($self) {
    var $self_span = $self.children("span")
    LoginMailFilled = FormCheck(LoginMailForm);
    if (!isMailLock && $email_login.val() != "" && LoginMailFilled) {
        $self_span.text("lock")
        $email_login.attr("disabled", "disabled");
        isMailLock = true;
        $btn_mail_lock.removeClass("pe-4");
    } else {
        $self_span.text("lock_open")
        $email_login.removeAttr("disabled");
        isMailLock = false;
        $btn_mail_lock.addClass("pe-4");
    }
}
function PassDisplay($self, display) {
    var $self_span = $self.children("span")
    if (display) {
        $self_span.text("visibility_off");
        $self.siblings("input").attr("type", "password");
        display = false;
    } else {
        $self_span.text("visibility");
        $self.siblings("input").attr("type", "text");
        display = true;
    }
    return display;
}
function MoveToContent() {
    $(".btn_back").removeClass("d-none");
    $(".btn_save").removeClass("d-none");
    $("#MemberList").addClass("d-none");
    $("#MemberContent").removeClass("d-none");
    if (keyId == 0) {
        $status.find("option").eq(1).prop("selected", true);
    } else $(".btn_resendCreateNoticeMail").removeClass("d-none");
    if (!$level.val()) {
        const v = $level.find("option").eq(1).val();
        if (v != null) {
            $level.val(v);
        }
    }
}
function BackToList() {
    $(".btn_back").addClass("d-none");
    $(".btn_save").addClass("d-none");
    $(".btn_resendCreateNoticeMail").addClass("d-none");
    $("#MemberList").removeClass("d-none");
    $("#MemberContent").addClass("d-none");
    $("#MemberForm").removeClass("was-validated");
    window.location.hash = ""
}
function ManagementDataCollapse() {
    $this_body = $("body > .wrapper > .content-area > .content-wrapper");
    $OrderDetails = $("#MainBlock");
    $ManagementData = $("#SideBlock");

    if ($this_body.width() >= 1024) {
        $("#Btn_Side_Collapse").addClass("d-none");
        $OrderDetails.removeClass("col-12");
        $ManagementData.addClass("col-3");
        $ManagementData.removeClass("offcanvas offcanvas-end visible");
        $ManagementData.css('visibility', '');
    } else {
        $("#Btn_Side_Collapse").removeClass("d-none");
        $OrderDetails.addClass("col-12");
        $ManagementData.addClass("offcanvas offcanvas-end visible");
        $ManagementData.removeClass("col-3");
    }
}
function OrderDetailsPosition() {
    if ($("#SideBlock").width() < 280) {
        $(".order_data").each(function () {
            var $btn_details = $(this).children("a");
            $btn_details.removeClass("position-absolute");
        });
    } else {
        $(".order_data").each(function () {
            var $btn_details = $(this).children("a");
            $btn_details.addClass("position-absolute");
        });
    }
}

function addMemberClicked() {
    window.location.hash = 0;
}

function setCustomerPrivacyReadOnly(masked) {
    isCustomerPrivacyMasked = masked === true;
    $("#MemberForm").find("input, select, textarea").prop("disabled", isCustomerPrivacyMasked);
    $("#MemberLevel").prop("disabled", isCustomerPrivacyMasked);
    $("#CustomerPrivacyReadOnlyNotice").toggleClass("d-none", !isCustomerPrivacyMasked);
    $(".btn_save")
        .prop("disabled", isCustomerPrivacyMasked)
        .toggleClass("d-none", isCustomerPrivacyMasked);
}
