<script setup lang="ts">
    import { onMounted, ref } from "vue";
    import { useRouter } from "vue-router";
    import {
        DxColumn,
        DxDataGrid,
        DxLookup,
        DxPaging,
        DxSearchPanel,
        DxStateStoring
    } from "devextreme-vue/data-grid";
    import { ANNOUNCEMENT_STATUS_OPTIONS, fetchAnnouncements } from "@/services/announcement-api";
    import type { AnnouncementListItem } from "@/types/announcement";
    import { useGridSearchPersistence } from "@/utils/grid-search-state";

    const router = useRouter();
    const onGridInitialized = useGridSearchPersistence("platform.announcements.grid");

    const announcements = ref<AnnouncementListItem[]>([]);
    const pageError = ref("");

    async function load(): Promise<void> {
        pageError.value = "";
        try {
            announcements.value = await fetchAnnouncements();
        }
        catch (error) {
            console.error(error);
            pageError.value = "公告資料載入失敗，請重新整理再試。";
        }
    }

    function goCreate(): void {
        void router.push("/announcements/new");
    }

    function goEdit(id: number): void {
        void router.push(`/announcements/${id}`);
    }

    onMounted(load);
</script>

<template>
    <section class="page-heading">
        <div>
            <h1>系統公告</h1>
            <p>發布後會出現在所有客戶後台的通知按鈕與「公告」選單。公告不提供刪除。</p>
        </div>
        <button class="ui-button ui-button-primary" type="button" @click="goCreate">
            <span class="material-symbols-outlined">add</span>
            <span>新增公告</span>
        </button>
    </section>

    <p v-if="pageError" class="alert alert-error" role="alert">{{ pageError }}</p>

    <section class="data-card">
        <DxDataGrid :data-source="announcements"
                    key-expr="Id"
                    :show-borders="true"
                    :column-auto-width="true"
                    :column-hiding-enabled="true"
                    :hover-state-enabled="true"
                    :allow-column-resizing="true"
                    no-data-text="目前沒有公告"
                    @initialized="onGridInitialized">
            <DxSearchPanel :visible="true" :width="260" placeholder="搜尋標題" />
            <DxPaging :page-size="20" />
            <DxStateStoring :enabled="true" type="sessionStorage" storage-key="platform.announcements.grid" :saving-timeout="0" />

            <DxColumn data-field="PublishDate"
                      caption="發布日期"
                      data-type="date"
                      format="yyyy/MM/dd"
                      sort-order="desc"
                      :sort-index="0"
                      :min-width="110"
                      :hiding-priority="1" />
            <DxColumn data-field="Status" caption="狀態" :min-width="80" :hiding-priority="2">
                <DxLookup :data-source="ANNOUNCEMENT_STATUS_OPTIONS" value-expr="value" display-expr="label" />
            </DxColumn>
            <DxColumn data-field="Title" caption="標題" :min-width="240" :hiding-priority="3" />
            <DxColumn data-field="LastModificationTime"
                      caption="最後編輯"
                      data-type="datetime"
                      format="yyyy/MM/dd HH:mm"
                      :min-width="140"
                      :hiding-priority="0" />
            <DxColumn caption="操作"
                      :width="80"
                      :fixed="true"
                      fixed-position="right"
                      :allow-sorting="false"
                      :allow-hiding="false"
                      cell-template="rowActions" />

            <template #rowActions="{ data }">
                <div class="grid-actions">
                    <button class="text-button"
                            type="button"
                            title="編輯"
                            @click="goEdit(data.data.Id)">
                        <span class="material-symbols-outlined">edit</span>
                    </button>
                </div>
            </template>
        </DxDataGrid>
    </section>
</template>
