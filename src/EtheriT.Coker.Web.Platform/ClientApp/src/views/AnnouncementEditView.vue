<script setup lang="ts">
    import { computed, onMounted, ref, watch } from "vue";
    import { useRoute, useRouter } from "vue-router";
    import { DxHtmlEditor, DxItem, DxToolbar } from "devextreme-vue/html-editor";
    import { ApiError, FormFieldErrors, requestAlert, requestConfirm, useManagedForm } from "@/core/coker";
    import {
        ANNOUNCEMENT_STATUS_OPTIONS,
        ANNOUNCEMENT_TITLE_MAX,
        announcementValidation,
        createAnnouncement,
        emptyAnnouncementForm,
        fetchAnnouncement,
        toAnnouncementForm,
        updateAnnouncement
    } from "@/services/announcement-api";
    import type { AnnouncementDetail, AnnouncementForm } from "@/types/announcement";
    import DateField from "@/components/DateField.vue";

    const LIST_PATH = "/announcements";
    const EDITOR_HEIGHT = 420;
    const HEADER_LEVELS: Array<number | boolean> = [false, 2, 3, 4];
    const CONTENT_ROWS = 18;
    const CONTENT_PLACEHOLDER = "<p>公告內容</p>";
    // 預覽套用後台同版 Bootstrap（wwwroot/lib 是從 Web.MVC 複製來的 5.3.8），外觀才接近後台公告頁
    const PREVIEW_STYLESHEET = "/lib/bootstrap/dist/css/bootstrap.min.css";

    const route = useRoute();
    const router = useRouter();

    const announcementId = computed(() => {
        const value = Number(route.params.id);
        return Number.isInteger(value) && value > 0 ? value : 0;
    });
    const isEdit = computed(() => announcementId.value > 0);

    const loading = ref(false);
    const pageError = ref("");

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
            ? updateAnnouncement(announcementId.value, values)
            : createAnnouncement(values),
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
    const isSourceMode = computed(() => form.model.value.UseHtmlSource);

    const previewDocument = computed(() =>
        `<!DOCTYPE html><html lang="zh-Hant"><head><meta charset="utf-8">` +
        `<link rel="stylesheet" href="${PREVIEW_STYLESHEET}"></head>` +
        `<body class="p-3">${form.model.value.Content}</body></html>`);

    // 沙箱 iframe 在外層重新排版時可能沒重畫而變空白：內容一有變動就換 key 重建預覽
    const previewVersion = ref(0);
    watch(() => form.model.value.Content, () => { previewVersion.value++; });

    function switchToSource(): void {
        form.model.value.UseHtmlSource = true;
    }

    // 可視化編輯器（Quill）不認得的排版會被丟掉，切回前先確認
    async function switchToVisual(): Promise<void> {
        if (!isSourceMode.value) return;
        const confirmed = await requestConfirm({
            title: "切換回可視化編輯",
            message: "可視化編輯器只支援段落、標題、粗斜體、清單、連結、顏色與對齊；原始碼裡的其他排版（例如 div、表格、class）切換後會被移除，儲存後無法復原。確定要切換嗎？",
            icon: "warning",
            confirmText: "切換",
            tone: "danger"
        });
        if (confirmed) form.model.value.UseHtmlSource = false;
    }

    function cancel(): void {
        void router.push(LIST_PATH);
    }

    onMounted(async () => {
        if (!isEdit.value) return;

        loading.value = true;
        try {
            // 用 reset 載入，才不會一進頁面就被標成「尚未儲存」
            form.reset(toAnnouncementForm(await fetchAnnouncement(announcementId.value)));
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
            <div class="form-section-heading announcement-content-heading">
                <span id="section-announcement-content-title">公告內容 <i class="form-required">*</i></span>
                <div class="announcement-mode-switch" role="group" aria-label="編輯模式">
                    <button type="button"
                            class="announcement-mode-switch__button"
                            :class="{ 'is-active': !isSourceMode }"
                            :aria-pressed="!isSourceMode"
                            @click="switchToVisual">
                        <span class="material-symbols-outlined" aria-hidden="true">edit_note</span>
                        <span>可視化</span>
                    </button>
                    <button type="button"
                            class="announcement-mode-switch__button"
                            :class="{ 'is-active': isSourceMode }"
                            :aria-pressed="isSourceMode"
                            @click="switchToSource">
                        <span class="material-symbols-outlined" aria-hidden="true">code</span>
                        <span>HTML 原始碼</span>
                    </button>
                </div>
            </div>

            <!-- 用 v-if 而不是隱藏：原始碼模式時不建立可視化編輯器，內容才不會被它改寫 -->
            <div v-if="!isSourceMode" class="form-field">
                <DxHtmlEditor v-model:value="form.model.value.Content"
                              :height="EDITOR_HEIGHT"
                              :read-only="isFormLocked">
                    <DxToolbar :multiline="true">
                        <DxItem name="undo" />
                        <DxItem name="redo" />
                        <DxItem name="separator" />
                        <DxItem name="header" :accepted-values="HEADER_LEVELS" />
                        <DxItem name="separator" />
                        <DxItem name="bold" />
                        <DxItem name="italic" />
                        <DxItem name="underline" />
                        <DxItem name="strike" />
                        <DxItem name="separator" />
                        <DxItem name="color" />
                        <DxItem name="background" />
                        <DxItem name="separator" />
                        <DxItem name="orderedList" />
                        <DxItem name="bulletList" />
                        <DxItem name="separator" />
                        <DxItem name="alignLeft" />
                        <DxItem name="alignCenter" />
                        <DxItem name="alignRight" />
                        <DxItem name="separator" />
                        <DxItem name="link" />
                        <DxItem name="separator" />
                        <DxItem name="clear" />
                    </DxToolbar>
                </DxHtmlEditor>
            </div>

            <div v-else class="announcement-html-editor">
                <div class="form-field">
                    <label>
                        <span>HTML 原始碼</span>
                        <textarea v-model="form.model.value.Content"
                                  class="announcement-html-editor__source"
                                  :rows="CONTENT_ROWS"
                                  :placeholder="CONTENT_PLACEHOLDER"
                                  spellcheck="false"></textarea>
                    </label>
                    <p class="field-note">可用 class 套用後台的 Bootstrap 樣式；script、style、iframe、img 與 on 開頭的事件屬性會在存檔時自動移除。</p>
                </div>
                <div class="form-field">
                    <span class="announcement-html-editor__label">預覽</span>
                    <!-- sandbox 不給任何權限：預覽內容裡的 script 不會執行 -->
                    <iframe :key="previewVersion"
                            class="announcement-html-editor__preview"
                            title="公告內容預覽"
                            sandbox=""
                            :srcdoc="previewDocument"></iframe>
                    <p class="field-note">預覽已套用後台的 Bootstrap 樣式，字型與外框仍以後台公告頁為準。</p>
                </div>
            </div>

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

<style scoped>
.announcement-content-heading {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: .75rem;
}

.announcement-mode-switch {
    display: inline-flex;
    border: 1px solid #cfd6e2;
    border-radius: 6px;
    overflow: hidden;
}

.announcement-mode-switch__button {
    display: inline-flex;
    align-items: center;
    gap: .3rem;
    padding: .35rem .75rem;
    border: 0;
    background: #fff;
    color: var(--platform-ink);
    font-size: .85rem;
    cursor: pointer;
}

.announcement-mode-switch__button + .announcement-mode-switch__button {
    border-left: 1px solid #cfd6e2;
}

.announcement-mode-switch__button .material-symbols-outlined {
    font-size: 18px;
}

.announcement-mode-switch__button:hover:not(:disabled):not(.is-active) {
    background: var(--platform-primary-soft);
}

.announcement-mode-switch__button.is-active {
    background: var(--platform-primary);
    color: #fff;
}

.announcement-mode-switch__button:focus-visible {
    outline: 2px solid var(--platform-primary);
    outline-offset: -2px;
}

.announcement-mode-switch__button:disabled {
    cursor: not-allowed;
    opacity: .6;
}

.announcement-html-editor {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 1rem;
}

.announcement-html-editor__source {
    min-height: 24rem;
    font-family: Consolas, "Courier New", monospace;
    font-size: .875rem;
    line-height: 1.5;
    resize: vertical;
}

.announcement-html-editor__label {
    font-weight: 600;
}

.announcement-html-editor__preview {
    width: 100%;
    min-height: 24rem;
    border: 1px solid #cfd6e2;
    border-radius: 6px;
    background: #fff;
}

@media (max-width: 1100px) {
    .announcement-html-editor {
        grid-template-columns: 1fr;
    }
}

@media (max-width: 520px) {
    .announcement-mode-switch {
        width: 100%;
    }

    .announcement-mode-switch__button {
        flex: 1 1 50%;
        justify-content: center;
    }
}
</style>
