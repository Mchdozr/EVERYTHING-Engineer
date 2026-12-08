-- GlaStok: uygulama için en az yetkili SQL kullanıcısı (GÜV-12)
-- Uygulama yalnızca veri okur/yazar; şema değişikliği (migration) scripts/migrate.sh ile sa üzerinden
-- tek seferlik yapılır. Bu yüzden kullanıcıya DDL yetkisi verilmez.
--
-- Çalıştırma (şifre komut satırında görünmesin diye SQLCMDPASSWORD ile):
--   export SQLCMDPASSWORD='<SA şifresi>'
--   docker exec -i -e SQLCMDPASSWORD estok-sqlserver /opt/mssql-tools18/bin/sqlcmd \
--     -S localhost -U sa -C -b -v APP_DB_PASSWORD="<güçlü uygulama şifresi>" < scripts/init-db-user.sql
-- Sonra .env:  APP_DB_USER=estok_app  ve  APP_DB_PASSWORD=<aynı şifre>  → docker compose up -d api

USE master;
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = 'estok_app')
BEGIN
    CREATE LOGIN estok_app WITH PASSWORD = N'$(APP_DB_PASSWORD)', CHECK_POLICY = ON;
    PRINT N'Login estok_app oluşturuldu';
END
ELSE
BEGIN
    ALTER LOGIN estok_app WITH PASSWORD = N'$(APP_DB_PASSWORD)';
    PRINT N'Login estok_app şifresi güncellendi';
END
GO

USE EstokDemo;
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'estok_app')
BEGIN
    CREATE USER estok_app FOR LOGIN estok_app;
    PRINT N'User estok_app oluşturuldu';
END
GO

ALTER ROLE db_datareader ADD MEMBER estok_app;
ALTER ROLE db_datawriter ADD MEMBER estok_app;
GRANT EXECUTE TO estok_app;
-- Önceki sürüm DDL yetkisi veriyordu; geri al.
REVOKE ALTER ON SCHEMA::dbo FROM estok_app;
REVOKE CREATE TABLE FROM estok_app;
REVOKE REFERENCES FROM estok_app;

PRINT N'estok_app: yalnızca okuma/yazma/çalıştırma yetkisi';
GO
