# EtheriT.Coker.Migrations

EF Core migration 專用專案。MVC、Public、Platform 都不要參考它。

以下指令在 Visual Studio「套件管理器主控台」執行。

## 新增 migration

```powershell
Add-Migration <名稱> -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
```

## 更新本機 DB

```powershell
Update-Database -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
```

預設連到本機 `localhost` 的 `Coker6`。要用其他 DB 時加上 `-Connection "<連線字串>"`，或設定環境變數 `COKER_MIGRATIONS_CONNECTION`。

## 產生研發、正式環境的更新 SQL

`-From` 填該伺服器最後套用的 migration：

```powershell
Script-Migration -From <最後套用的 migration> -Project EtheriT.Coker.Migrations -StartupProject EtheriT.Coker.Migrations -Context CokerDbContext
```

沒有加 `-From` 會從 Init 開始，產生建立所有資料表的 SQL，只能用在全新 DB。

## Init 的全文檢索

EF 不會自動產生全文檢索目錄與索引。以後重建 Init 時，要把 Init 內建立 `CokerSearchCatalog` 的 SQL 一併保留。
