import { api, rules, type ValidationSchema } from "@/core/coker";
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
        Status: ANNOUNCEMENT_STATUS_DRAFT,
        UseHtmlSource: false
    };
}

/** 編輯器清空後仍會留下 <p><br></p>，要拿掉標籤再判斷有沒有字（DOMParser 不會執行 script） */
export function hasVisibleText(html: string): boolean {
    const text = new DOMParser().parseFromString(html, "text/html").body.textContent ?? "";
    return text.trim() !== "";
}

export const announcementValidation: ValidationSchema<AnnouncementForm> = {
    Title: [
        rules.required("請輸入標題。"),
        rules.maxLength(ANNOUNCEMENT_TITLE_MAX, `標題不可超過 ${ANNOUNCEMENT_TITLE_MAX} 個字元。`)
    ],
    Content: [
        rules.custom<AnnouncementForm>(value =>
            hasVisibleText(String(value ?? "")) ? null : "請輸入公告內容。")
    ],
    PublishDate: [rules.required("請選擇發布日期。")],
    Status: [rules.required("請選擇狀態。")]
};

function toSaveRequest(form: AnnouncementForm) {
    return {
        Title: form.Title.trim(),
        Content: form.Content,
        PublishDate: fromDateInput(form.PublishDate),
        Status: form.Status,
        UseHtmlSource: form.UseHtmlSource
    };
}

export function toAnnouncementForm(detail: AnnouncementDetail): AnnouncementForm {
    return {
        Title: detail.Title,
        Content: detail.Content,
        PublishDate: toDateInput(detail.PublishDate),
        Status: detail.Status,
        UseHtmlSource: detail.UseHtmlSource
    };
}

export function fetchAnnouncements(): Promise<AnnouncementListItem[]> {
    return api.get<AnnouncementListItem[]>(baseUrl);
}

export function fetchAnnouncement(id: number): Promise<AnnouncementDetail> {
    return api.get<AnnouncementDetail>(`${baseUrl}/${id}`);
}

export function createAnnouncement(form: AnnouncementForm): Promise<AnnouncementDetail> {
    return api.post<AnnouncementDetail>(baseUrl, toSaveRequest(form));
}

export function updateAnnouncement(id: number, form: AnnouncementForm): Promise<AnnouncementDetail> {
    return api.put<AnnouncementDetail>(`${baseUrl}/${id}`, toSaveRequest(form));
}
