using Core.Librarys;
using Core.Librarys.SQLite;
using Core.Servicers.Interfaces;
using System;
using System.Data.SQLite;
using System.IO;
using System.Threading;

namespace Core.Servicers.Instances
{
    public class Database : IDatabase
    {
        private readonly object _writeLocker = new object();

        public TaiDbContext GetReaderContext()
        {
            return new TaiDbContext();
        }

        public void CloseReader()
        {
        }

        public TaiDbContext GetWriterContext()
        {
            Monitor.Enter(_writeLocker);
            try
            {
                return new TaiDbContext();
            }
            catch
            {
                Monitor.Exit(_writeLocker);
                throw;
            }
        }

        public void CloseWriter()
        {
            if (Monitor.IsEntered(_writeLocker))
            {
                Monitor.Exit(_writeLocker);
            }
        }

        public string BackupDatabase(string targetPath = null)
        {
            string sourcePath = Path.Combine(FileHelper.GetRootDirectory(), "Data", "data.db");
            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("未找到本地数据库文件。", sourcePath);
            }

            if (string.IsNullOrWhiteSpace(targetPath))
            {
                string backupDir = Path.Combine(FileHelper.GetRootDirectory(), "Data", "Backups");
                Directory.CreateDirectory(backupDir);
                targetPath = Path.Combine(backupDir, $"data-backup-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            }
            else
            {
                if (string.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("备份目标路径不能与当前正在使用的数据库文件相同。");
                }
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }

            string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                lock (_writeLocker)
                {
                    BackupSqliteFile(sourcePath, tempPath);
                }

                VerifySqliteDatabase(tempPath, true);
                if (File.Exists(targetPath))
                {
                    File.Replace(tempPath, targetPath, null);
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
                return targetPath;
            }
            catch
            {
                DeleteIfExists(tempPath);
                throw;
            }
        }

        public string RestoreDatabase(string backupPath)
        {
            if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
            {
                throw new FileNotFoundException("所选备份文件不存在。", backupPath);
            }

            string targetPath = Path.Combine(FileHelper.GetRootDirectory(), "Data", "data.db");
            if (string.Equals(Path.GetFullPath(backupPath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("不能从当前正在使用的数据库文件自身恢复。");
            }

            string safetyBackupDir = Path.Combine(FileHelper.GetRootDirectory(), "Data", "Backups");
            Directory.CreateDirectory(safetyBackupDir);
            string stagedPath = Path.Combine(safetyBackupDir, $"restore-stage-{Guid.NewGuid():N}.db");
            string safetyBackupPath = Path.Combine(safetyBackupDir, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.db");

            try
            {
                // 通过 SQLite Backup API 导出独立候选库（自动合并源库 WAL），并校验完整性与 Tai 表结构
                BackupSqliteFile(backupPath, stagedPath);
                VerifySqliteDatabase(stagedPath, true);

                lock (_writeLocker)
                {
                    if (File.Exists(targetPath))
                    {
                        BackupSqliteFile(targetPath, safetyBackupPath);
                        VerifySqliteDatabase(safetyBackupPath, false);
                    }

                    SQLiteConnection.ClearAllPools();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();

                    try
                    {
                        if (File.Exists(targetPath))
                        {
                            File.Replace(stagedPath, targetPath, null);
                        }
                        else
                        {
                            File.Move(stagedPath, targetPath);
                        }
                        DeleteIfExists(targetPath + "-wal");
                        DeleteIfExists(targetPath + "-shm");
                        VerifySqliteDatabase(targetPath, true);
                    }
                    catch
                    {
                        if (File.Exists(safetyBackupPath))
                        {
                            try
                            {
                                SQLiteConnection.ClearAllPools();
                                File.Copy(safetyBackupPath, targetPath, true);
                                DeleteIfExists(targetPath + "-wal");
                                DeleteIfExists(targetPath + "-shm");
                            }
                            catch { }
                        }
                        throw;
                    }
                }

                return safetyBackupPath;
            }
            finally
            {
                DeleteIfExists(stagedPath);
            }
        }

        private static void BackupSqliteFile(string sourcePath, string destPath)
        {
            using (var source = new SQLiteConnection($"Data Source={sourcePath};Pooling=False;"))
            using (var dest = new SQLiteConnection($"Data Source={destPath};Pooling=False;"))
            {
                source.Open();
                dest.Open();
                source.BackupDatabase(dest, "main", "main", -1, null, 0);
            }
        }

        private static readonly string[] RequiredTaiTables =
        {
            "AppModels",
            "DailyLogModels",
            "HoursLogModels",
            "WebSiteModels",
            "WebBrowseLogModels"
        };

        private static void VerifySqliteDatabase(string dbPath, bool requireTaiSchema)
        {
            using (var conn = new SQLiteConnection($"Data Source={dbPath};Read Only=True;Pooling=False;"))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "PRAGMA integrity_check;";
                    string result = cmd.ExecuteScalar()?.ToString();
                    if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("数据库完整性校验失败：" + (result ?? "未知结果"));
                    }
                }

                if (requireTaiSchema)
                {
                    foreach (string tableName in RequiredTaiTables)
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.CommandText = "select count(*) from sqlite_master where type='table' and name=@name;";
                            cmd.Parameters.AddWithValue("@name", tableName);
                            long count = Convert.ToInt64(cmd.ExecuteScalar());
                            if (count == 0)
                            {
                                throw new InvalidOperationException($"所选文件不是有效的 Tai 数据库（缺少数据表 {tableName}）。");
                            }
                        }
                    }
                }
            }
        }

        private static void DeleteIfExists(string filePath)
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
    }
}
