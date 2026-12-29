<script setup lang="ts">
    import { computed, onMounted, ref } from "vue";
    import { useRoute, useRouter } from "vue-router";
    import { ApiError, FormFieldErrors, requestAlert, useManagedForm } from "@/core/coker";
    import {
        ANNOUNCEMENT_STATUS_OPTIONS,
        ANNOUNCEMENT_TITLE_MAX,
        announcementValidation,
        createAnnouncement,
        emptyAnnouncementForm,
        fetchAnnouncement,
        toAnnouncementForm,
        uploadAnnouncementImage,
        updateAnnouncement
    } from "@/services/announcement-api";
    import type { AnnouncementDetail, AnnouncementForm } from "@/types/announcement";
    import DateField from "@/components/DateField.vue";
    import HtmlEditor from "@/components/HtmlEditor.vue";

    const LIST_PATH = "/announcements";
    const EDITOR_HEIGHT = 520;
    // 後台公告頁（Web.MVC Views/Announcement/Detail.cshtml）用同一份 Bootstrap 與基本樣式，兩邊要一起改
    const CONTENT_STYLESHEETS = [
        "/lib/bootstrap/dist/css/bootstrap.min.css",
        "https://fonts.googleapis.com/css2?family=Work+Sans:wght@400;600;700&display=swap"
    ];
    const CONTENT_STYLE =
        'body{margin:0;font-family:"Work Sans","Microsoft JhengHei",sans-serif;font-size:.9375rem;font-weight:300;line-height:1.5;color:#4e565a;background:#fff;overflow-wrap:anywhere}' +
        "img{max-width:100%;height:auto}table{display:block;max-width:100%;overflow-x:auto}";
    // 後台公告頁在各裝置上的內容寬度（裝置寬度扣掉頁面與公告框的留白），內容的 @media 才會和實際相同
    const CONTENT_WIDTHS = { tablet: 768 - 74, phone: 375 - 58 };

    const route = useRoute();
    const router = useRouter();

    const announcementId = computed(() => {
        const value = Number(route.params.id);
        return Number.isInteger(value) && value > 0 ? value : 0;
    });
    const isEdit = computed(() => announcementId.value > 0);

    const loading = ref(false);
    const pageError = ref("");
    // 編輯模式（true＝HTML 原始碼）隨公告一起儲存，但只切換模式不算修改內容，所以不放在表單裡
    const sourceMode = ref(false);

    const form = useManagedForm<AnnouncementForm, AnnouncementDetail>({
        id: "platform-announcement-editor",
        initialValue: () => emptyAnnouncementForm(),
        validation: announcementValidation,
        confirmSave: {
            icon: "save",
            title: "確認儲存",
            message: "確定要儲存這則公告嗎？狀態為「發佈」時所有客戶後台都會看到；儲存後返回公告清單。"
        },
        beforeSave: () => {
            pageError.value = "";
        },
        save: values => isEdit.value
            ? updateAnnouncement(announcementId.value, values, sourceMode.value)
            : createAnnouncement(values, sourceMode.value),
        afterSave: () => {
            void router.push(LIST_PATH);
        },
        onError: async error => {
            console.error(error);
            const hasFieldErrors = error instanceof ApiError &&
                Object.keys(error.fieldErrors).length > 0;
            await requestAlert(hasFieldErrors
                ? {
                    title: "部分欄位有誤",
                    message: "請修正以下項目後再儲存：",
                    details: [...new Set(Object.values((error as ApiError).fieldErrors).flat())]
                  }
                : { title: "儲存失敗", message: "儲存失敗，請稍後再試。" });
        }
    });

    const isFormLocked = computed(() => loading.value || form.isSaving.value);

    function cancel(): void {
        void router.push(LIST_PATH);
    }

    onMounted(async () => {
        if (!isEdit.value) return;

        loading.value = true;
        try {
            // 用 reset 載入，才不會一進頁面就被標成「尚未儲存」
            const detail = await fetchAnnouncement(announcementId.value);
            form.reset(toAnnouncementForm(detail));
            sourceMode.value = detail.UseHtmlSource;
        }
        catch (error) {
            console.error(error);
            if (error instanceof ApiError && error.status === 404) {
                void router.replace(LIST_PATH);
                return;
            }
            pageError.value = "公告資料載入失敗，請重新整理再試。";
        }
        finally {
            loading.value = false;
        }
    });
</script>

<template>
    <section class="page-heading">
        <div>
            <h1>{{ isEdit ? "編輯公告" : "新增公告" }}</h1>
            <p>狀態為「發佈」的公告會顯示在所有客戶後台；「草稿」只有 Platform 看得到。</p>
        </div>
    </section>

    <p v-if="pageError" class="alert alert-error" role="alert">{{ pageError }}</p>

    <form class="form-stack" novalidate @submit.prevent="form.save('button')">
        <fieldset class="form-card form-section"
                  aria-labelledby="section-announcement-info-title"
                  :disabled="isFormLocked">
            <div class="form-section-heading">
                <span id="section-announcement-info-title">公告資料</span>
            </div>

            <div class="form-grid">
                <div class="form-field form-field-wide">
                    <label>
                        <span>標題 <i class="form-required">*</i></span>
                        <input v-model="form.model.value.Title"
                               type="text"
                               :maxlength="ANNOUNCEMENT_TITLE_MAX" />
                    </label>
                    <FormFieldErrors :errors="form.getErrors('Title')" />
                    <p class="field-note">後台下拉選單最多顯示兩行，建議 30 字以內。</p>
                </div>

                <div class="form-field">
                    <label>
                        <span>發布日期 <i class="form-required">*</i></span>
                        <DateField v-model="form.model.value.PublishDate" />
                    </label>
                    <FormFieldErrors :errors="form.getErrors('PublishDate')" />
                </div>

                <div class="form-field">
                    <label>
                        <span>狀態 <i class="form-required">*</i></span>
                        <select v-model="form.model.value.Status">
                            <option v-for="option in ANNOUNCEMENT_STATUS_OPTIONS"
                                    :key="option.value"
                                    :value="option.value">
                                {{ option.label }}
                            </option>
                        </select>
                    </label>
                    <FormFieldErrors :errors="form.getErrors('Status')" />
                    <p class="field-note">改成「發佈」後客戶後台才看得到，並會算成一則新的未讀公告。</p>
                </div>
            </div>
        </fieldset>

        <fieldset class="form-card form-section"
                  aria-labelledby="section-announcement-content-title"
                  :disabled="isFormLocked">
            <div class="form-section-heading">
                <span id="section-announcement-content-title">公告內容 <i class="form-required">*</i></span>
            </div>

            <HtmlEditor v-model="form.model.value.Content"
                        v-model:source-mode="sourceMode"
                        :height="EDITOR_HEIGHT"
                        :read-only="isFormLocked"
                        :stylesheets="CONTENT_STYLESHEETS"
                        :content-style="CONTENT_STYLE"
                        :device-widths="CONTENT_WIDTHS"
                        :upload-image="uploadAnnouncementImage" />
            <p class="field-note">可使用 style 標籤與 class 排版；script 與外部樣式檔會在存檔時移除。圖片請上傳，不可使用其他網站的圖片網址。</p>

            <FormFieldErrors :errors="form.getErrors('Content')" />
            <p v-if="isEdit" class="field-note">修改已發布的公告不會讓客戶重新收到未讀通知。</p>
        </fieldset>

        <div class="form-actions">
            <button class="ui-button ui-button-secondary"
                    type="button"
                    :disabled="form.isSaving.value"
                    @click="cancel">
                取消
            </button>
            <button class="ui-button ui-button-primary"
                    type="submit"
                    :disabled="isFormLocked">
                {{ form.isSaving.value ? "儲存中…" : "儲存" }}
            </button>
        </div>
    </form>
</template>
