import { api, ApiError, rules, type ValidationSchema } from "@/core/coker";
import { fromDateInput, toDateInput, todayDateInput } from "@/utils/date-input";
import type {
    AnnouncementDetail,
    AnnouncementForm,
    AnnouncementListItem,
    AnnouncementStatus,
    AnnouncementStatusOption
} from "@/types/announcement";

const baseUrl = "/api/announcements";

/** 後台下拉選單最多顯示兩行，標題過長會被截斷 */
export const ANNOUNCEMENT_TITLE_MAX = 100;

// 與後端 AnnouncementImageStore.MaxBytes 相同
const IMAGE_MAX_BYTES = 10 * 1024 * 1024;

export const ANNOUNCEMENT_STATUS_DRAFT: AnnouncementStatus = 1;
export const ANNOUNCEMENT_STATUS_PUBLISHED: AnnouncementStatus = 2;

export const ANNOUNCEMENT_STATUS_OPTIONS: AnnouncementStatusOption[] = [
    { value: ANNOUNCEMENT_STATUS_DRAFT, label: "草稿" },
    { value: ANNOUNCEMENT_STATUS_PUBLISHED, label: "發佈" }
];

export function emptyAnnouncementForm(): AnnouncementForm {
    return {
        Title: "",
        Content: "",
        PublishDate: todayDateInput(),
        Status: ANNOUNCEMENT_STATUS_DRAFT
    };
}

/** 編輯器清空後仍會留下 <p><br></p>，要拿掉標籤再判斷有沒有字或圖片；style 裡的 CSS 不算（DOMParser 不會執行 script） */
export function hasVisibleContent(html: string): boolean {
    const body = new DOMParser().parseFromString(html, "text/html").body;
    body.querySelectorAll("style, script").forEach(element => element.remove());
    return body.querySelector("img") !== null || (body.textContent ?? "").trim() !== "";
}

export const announcementValidation: ValidationSchema<AnnouncementForm> = {
    Title: [
        rules.required("請輸入標題。"),
        rules.maxLength(ANNOUNCEMENT_TITLE_MAX, `標題不可超過 ${ANNOUNCEMENT_TITLE_MAX} 個字元。`)
    ],
    Content: [
        rules.custom<AnnouncementForm>(value =>
            hasVisibleContent(String(value ?? "")) ? null : "請輸入公告內容。")
    ],
    PublishDate: [rules.required("請選擇發布日期。")],
    Status: [rules.required("請選擇狀態。")]
};

function toSaveRequest(form: AnnouncementForm, useHtmlSource: boolean) {
    return {
        Title: form.Title.trim(),
        Content: form.Content,
        PublishDate: fromDateInput(form.PublishDate),
        Status: form.Status,
        UseHtmlSource: useHtmlSource
    };
}

export function toAnnouncementForm(detail: AnnouncementDetail): AnnouncementForm {
    return {
        Title: detail.Title,
        Content: detail.Content,
        PublishDate: toDateInput(detail.PublishDate),
        Status: detail.Status
    };
}

export function fetchAnnouncements(): Promise<AnnouncementListItem[]> {
    return api.get<AnnouncementListItem[]>(baseUrl);
}

export function fetchAnnouncement(id: number): Promise<AnnouncementDetail> {
    return api.get<AnnouncementDetail>(`${baseUrl}/${id}`);
}

/** 上傳公告圖片並回傳相對網址；失敗時丟出可直接顯示的訊息 */
export async function uploadAnnouncementImage(file: File): Promise<string> {
    if (file.size > IMAGE_MAX_BYTES) throw new Error("圖片超過 10 MB，請縮小後再上傳。");

    const data = new FormData();
    data.append("file", file);
    try {
        const image = await api.post<{ Url: string }>(`${baseUrl}/images`, data, { timeoutMs: 120_000 });
        return image.Url;
    }
    catch (error) {
        const messages = error instanceof ApiError ? Object.values(error.fieldErrors).flat() : [];
        throw new Error(messages[0] ?? "圖片上傳失敗，請稍後再試。");
    }
}

export function createAnnouncement(form: AnnouncementForm, useHtmlSource: boolean): Promise<AnnouncementDetail> {
    return api.post<AnnouncementDetail>(baseUrl, toSaveRequest(form, useHtmlSource));
}

export function updateAnnouncement(id: number, form: AnnouncementForm, useHtmlSource: boolean): Promise<AnnouncementDetail> {
    return api.put<AnnouncementDetail>(`${baseUrl}/${id}`, toSaveRequest(form, useHtmlSource));
}
