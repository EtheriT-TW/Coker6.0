import { createRouter, createWebHistory } from "vue-router";

export const router = createRouter({
    history: createWebHistory("/"),
    routes: [
        {
            path: "/",
            name: "dashboard",
            component: () => import("@/views/DashboardView.vue"),
            meta: { title: "總覽" }
        },
        {
            path: "/companies",
            name: "companies",
            component: () => import("@/views/CompaniesView.vue"),
            meta: { title: "客戶資料" }
        },
        {
            path: "/companies/new",
            name: "company-create",
            component: () => import("@/views/CompanyEditView.vue"),
            meta: { title: "新增客戶", nav: "/companies" }
        },
        {
            path: "/companies/:id(\\d+)",
            name: "company-edit",
            component: () => import("@/views/CompanyEditView.vue"),
            meta: { title: "編輯客戶", nav: "/companies" }
        },
        {
            path: "/websites",
            name: "websites",
            component: () => import("@/views/WebsitesView.vue"),
            meta: { title: "網站管理" }
        },
        {
            path: "/websites/new",
            name: "website-create",
            component: () => import("@/views/WebsiteEditView.vue"),
            meta: { title: "新增網站", nav: "/websites" }
        },
        {
            path: "/websites/:id(\\d+)",
            name: "website-edit",
            component: () => import("@/views/WebsiteEditView.vue"),
            meta: { title: "編輯網站", nav: "/websites" }
        },
        {
            path: "/domains",
            name: "domains",
            component: () => import("@/views/DomainsView.vue"),
            meta: { title: "網域管理" }
        },
        {
            path: "/domains/new",
            name: "domain-create",
            component: () => import("@/views/DomainEditView.vue"),
            meta: { title: "新增網域", nav: "/domains" }
        },
        {
            path: "/domains/:id(\\d+)",
            name: "domain-edit",
            component: () => import("@/views/DomainEditView.vue"),
            meta: { title: "編輯網域", nav: "/domains" }
        },
        {
            path: "/announcements",
            name: "announcements",
            component: () => import("@/views/AnnouncementsView.vue"),
            meta: { title: "系統公告" }
        },
        {
            path: "/announcements/new",
            name: "announcement-create",
            component: () => import("@/views/AnnouncementEditView.vue"),
            meta: { title: "新增公告", nav: "/announcements" }
        },
        {
            path: "/announcements/:id(\\d+)",
            name: "announcement-edit",
            component: () => import("@/views/AnnouncementEditView.vue"),
            meta: { title: "編輯公告", nav: "/announcements" }
        },
        {
            path: "/licenses",
            name: "licenses",
            component: () => import("@/views/LicensesView.vue"),
            meta: { title: "版本與授權" }
        },
        {
            path: "/analytics",
            name: "analytics",
            component: () => import("@/views/AnalyticsView.vue"),
            meta: { title: "營運分析" }
        },
        {
            path: "/system-administrators",
            name: "system-administrators",
            component: () => import("@/views/SystemAdministratorsView.vue"),
            meta: { title: "系統管理者" }
        },
        {
            path: "/server-monitoring",
            name: "server-monitoring",
            component: () => import("@/views/ServerMonitoringView.vue"),
            meta: { title: "伺服器監控" }
        },
        {
            path: "/tls-certificates",
            name: "tls-certificates",
            component: () => import("@/views/TlsCertificatesView.vue"),
            meta: { title: "TLS 憑證管理" }
        },
        {
            path: "/provisioning-test",
            name: "provisioning-test",
            component: () => import("@/views/ProvisioningTestView.vue"),
            meta: { title: "主機操作測試" }
        },
        {
            path: "/provisioning-tasks",
            name: "provisioning-tasks",
            component: () => import("@/views/ProvisioningTasksView.vue"),
            meta: { title: "任務紀錄" }
        },
        {
            path: "/settings",
            name: "settings",
            component: () => import("@/views/SystemSettingsView.vue"),
            meta: { title: "系統設定" }
        },
        {
            path: "/:pathMatch(.*)*",
            name: "not-found",
            component: () => import("@/views/NotFoundView.vue"),
            meta: { title: "找不到頁面" }
        }
    ]
});

// 導覽被取消（例如離開彈窗選「留在此頁」）時 afterEach 仍會執行，
// 此時 failure 有值，頁面沒有換，標題也不能換
router.afterEach((to, _from, failure) => {
    if (failure) return;
    const title = typeof to.meta.title === "string" ? to.meta.title : "Platform";
    document.title = `${title} - Coker Platform`;
});

// 清單頁 DataGrid 的狀態存放鍵，要跟各清單頁 DxStateStoring 的 storage-key 一致
const LIST_GRID_STATE_KEYS: Readonly<Record<string, string>> = {
    "/companies": "platform.companies.grid",
    "/websites": "platform.websites.grid",
    "/domains": "platform.domains.grid",
    "/announcements": "platform.announcements.grid"
};

// 只有從自己的新增／編輯頁（meta.nav 指回這個清單）返回才保留搜尋條件，
// 從側邊選單或其他頁進來一律清掉，清單從乾淨狀態開始
router.beforeEach((to, from) => {
    const storageKey = LIST_GRID_STATE_KEYS[to.path];
    if (storageKey && from.meta.nav !== to.path) {
        sessionStorage.removeItem(storageKey);
    }
});
