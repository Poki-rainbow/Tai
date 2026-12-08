using Core.Librarys.SQLite;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Core.Servicers.Interfaces
{
    public interface IDatabase
    {
        TaiDbContext GetReaderContext();
        void CloseReader();
        // 写入上下文由调用方释放，写锁需在同一线程解除。
        TaiDbContext GetWriterContext();
        void CloseWriter();
        /// <summary>
        /// 生成一致的本地 SQLite 数据库备份并校验完整性，返回备份文件路径
        /// </summary>
        string BackupDatabase(string targetPath = null);
        /// <summary>
        /// 校验并从指定备份文件恢复整库，恢复前会自动备份当前库，返回恢复前自动备份的路径
        /// </summary>
        string RestoreDatabase(string backupPath);
        /// <summary>
        /// 导出完整换机迁移包（.zip），包含一致性数据库、AppConfig.json、应用图标与版本清单
        /// </summary>
        string ExportMigrationPackage(string targetZipPath);
        /// <summary>
        /// 校验并导入换机迁移包（.zip），导入前自动备份当前库与配置，返回原库安全备份路径
        /// </summary>
        string ImportMigrationPackage(string packageZipPath);
    }
}
