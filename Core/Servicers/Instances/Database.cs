using Core.Librarys;
using Core.Librarys.SQLite;
using Core.Servicers.Interfaces;
using ICSharpCode.SharpZipLib.Zip;
using Newtonsoft.Json;
using System;
using System.Data.SQLite;
using System.IO;
using System.Reflection;
using System.Text;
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
                        TaiDbContext.ResetWalState();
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
            "HoursLogModels"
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

        public string ExportMigrationPackage(string targetZipPath)
        {
            if (string.IsNullOrWhiteSpace(targetZipPath))
            {
                throw new ArgumentException("请指定迁移包保存路径。", nameof(targetZipPath));
            }

            string rootDir = FileHelper.GetRootDirectory();
            string tempDir = Path.Combine(rootDir, "Data", "Backups", $"migration-export-{Guid.NewGuid():N}");
            string tempZip = $"{targetZipPath}.{Guid.NewGuid():N}.tmp";
            Directory.CreateDirectory(tempDir);

            try
            {
                // 1. 生成一致性并经过完整性校验的数据库快照
                string dbSnapshot = Path.Combine(tempDir, "data.db");
                BackupDatabase(dbSnapshot);

                // 2. 收集清单信息
                var manifest = new
                {
                    Format = "Tai-Poki-Migration",
                    SchemaVersion = 1,
                    AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.5.0.6",
                    ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };

                string outDir = Path.GetDirectoryName(targetZipPath);
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }

                using (var fs = File.Create(tempZip))
                using (var zipStream = new ZipOutputStream(fs))
                {
                    zipStream.SetLevel(6);

                    AddBytesToZip(zipStream, "manifest.json", Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest, Formatting.Indented)));
                    AddFileToZip(zipStream, dbSnapshot, "Data/data.db");

                    string configPath = Path.Combine(rootDir, "Data", "AppConfig.json");
                    if (File.Exists(configPath))
                    {
                        AddFileToZip(zipStream, configPath, "Data/AppConfig.json");
                    }

                    string iconsDir = Path.Combine(rootDir, "AppIcons");
                    if (Directory.Exists(iconsDir))
                    {
                        foreach (string iconFile in Directory.GetFiles(iconsDir, "*", SearchOption.TopDirectoryOnly))
                        {
                            string entryName = "AppIcons/" + Path.GetFileName(iconFile);
                            AddFileToZip(zipStream, iconFile, entryName);
                        }
                    }

                    zipStream.Finish();
                }

                if (File.Exists(targetZipPath))
                {
                    File.Replace(tempZip, targetZipPath, null);
                }
                else
                {
                    File.Move(tempZip, targetZipPath);
                }

                return targetZipPath;
            }
            catch
            {
                DeleteIfExists(tempZip);
                throw;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch { }
            }
        }

        public string ImportMigrationPackage(string packageZipPath)
        {
            if (string.IsNullOrWhiteSpace(packageZipPath) || !File.Exists(packageZipPath))
            {
                throw new FileNotFoundException("所选迁移包文件不存在。", packageZipPath);
            }

            string rootDir = FileHelper.GetRootDirectory();
            string stageDir = Path.Combine(rootDir, "Data", "Backups", $"migration-import-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stageDir);

            try
            {
                string fullStageRoot = Path.GetFullPath(stageDir) + Path.DirectorySeparatorChar;
                using (var fs = File.OpenRead(packageZipPath))
                using (var zf = new ZipFile(fs))
                {
                    foreach (ZipEntry entry in zf)
                    {
                        if (!entry.IsFile) continue;
                        string normalized = entry.Name.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                        string destPath = Path.GetFullPath(Path.Combine(stageDir, normalized));
                        // 防止 Zip-Slip 路径穿越
                        if (!destPath.StartsWith(fullStageRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException($"迁移包包含非法路径条目：{entry.Name}");
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                        using (var entryStream = zf.GetInputStream(entry))
                        using (var outStream = File.Create(destPath))
                        {
                            entryStream.CopyTo(outStream);
                        }
                    }
                }

                string stagedDb = Path.Combine(stageDir, "Data", "data.db");
                if (!File.Exists(stagedDb))
                {
                    throw new InvalidOperationException("迁移包中未找到 Data/data.db 数据库文件。");
                }

                // 恢复数据库（自带完整性校验与原库安全备份）
                string safetyBackupPath = RestoreDatabase(stagedDb);

                // 恢复配置文件（备份旧配置后原子覆盖）
                string stagedConfig = Path.Combine(stageDir, "Data", "AppConfig.json");
                if (File.Exists(stagedConfig))
                {
                    string targetConfig = Path.Combine(rootDir, "Data", "AppConfig.json");
                    if (File.Exists(targetConfig))
                    {
                        string configBackup = Path.Combine(rootDir, "Data", "Backups", $"AppConfig-before-import-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                        File.Copy(targetConfig, configBackup, true);
                    }
                    File.Copy(stagedConfig, targetConfig, true);
                }

                // 合并应用图标
                string stagedIconsDir = Path.Combine(stageDir, "AppIcons");
                if (Directory.Exists(stagedIconsDir))
                {
                    string targetIconsDir = Path.Combine(rootDir, "AppIcons");
                    Directory.CreateDirectory(targetIconsDir);
                    foreach (string icon in Directory.GetFiles(stagedIconsDir, "*", SearchOption.TopDirectoryOnly))
                    {
                        string destIcon = Path.Combine(targetIconsDir, Path.GetFileName(icon));
                        File.Copy(icon, destIcon, true);
                    }
                }

                return safetyBackupPath;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(stageDir))
                    {
                        Directory.Delete(stageDir, true);
                    }
                }
                catch { }
            }
        }

        private static void AddFileToZip(ZipOutputStream zipStream, string sourceFile, string entryName)
        {
            var fi = new FileInfo(sourceFile);
            var entry = new ZipEntry(ZipEntry.CleanName(entryName))
            {
                DateTime = fi.LastWriteTime,
                Size = fi.Length
            };
            zipStream.PutNextEntry(entry);
            using (var fs = File.OpenRead(sourceFile))
            {
                fs.CopyTo(zipStream);
            }
            zipStream.CloseEntry();
        }

        private static void AddBytesToZip(ZipOutputStream zipStream, string entryName, byte[] data)
        {
            var entry = new ZipEntry(ZipEntry.CleanName(entryName))
            {
                DateTime = DateTime.Now,
                Size = data.Length
            };
            zipStream.PutNextEntry(entry);
            zipStream.Write(data, 0, data.Length);
            zipStream.CloseEntry();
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
