/** 對應後端 SystemAnnouncementStatusEnum：1＝草稿、2＝發佈 */
export type AnnouncementStatus = 1 | 2;

export interface AnnouncementStatusOption {
    value: AnnouncementStatus;
    label: string;
}

export interface AnnouncementListItem {
    Id: number;
    Title: string;
    PublishDate: string;
    CreationTime: string;
    LastModificationTime: string | null;
    Status: AnnouncementStatus;
}

export interface AnnouncementDetail {
    Id: number;
    Title: string;
    Content: string;
    PublishDate: string;
    Status: AnnouncementStatus;
    UseHtmlSource: boolean;
}

/** 表單模型：日期用 "yyyy-MM-dd"，沒填用 ""。 */
export interface AnnouncementForm {
    Title: string;
    Content: string;
    PublishDate: string;
    Status: AnnouncementStatus;
    /** true＝HTML 原始碼模式；false＝可視化編輯器 */
    UseHtmlSource: boolean;
}
