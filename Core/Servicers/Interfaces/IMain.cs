using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Core.Servicers.Interfaces
{
    /// <summary>
    /// 主要服务
    /// </summary>
    public interface IMain
    {
        /// <summary>
        /// 运行服务（仅首次启动调用）
        /// </summary>
        void Run();
        /// <summary>
        /// 结算当前会话并退出服务
        /// </summary>
        void Exit();
        /// <summary>
        /// 启动服务
        /// </summary>
        void Start();
        /// <summary>
        /// 停止服务
        /// </summary>
        void Stop();
        /// <summary>
        /// 是否处于手动暂停统计状态
        /// </summary>
        bool IsPaused { get; }
        /// <summary>
        /// 是否处于自动空闲/锁屏/休眠暂挂状态
        /// </summary>
        bool IsSleeping { get; }
        /// <summary>
        /// 手动暂停统计
        /// </summary>
        void Pause();
        /// <summary>
        /// 恢复统计
        /// </summary>
        void Resume();
        /// <summary>
        /// 等待当前所有在途的异步时长写入队列落盘完成（用于数据库备份/恢复维护交接）
        /// </summary>
        Task FlushPendingWritesAsync();
        /// <summary>
        /// 试算进程名或可执行文件路径是否会被当前忽略/白名单规则排除
        /// </summary>
        bool TestIgnoreApp(string input, out string matchedRule);

        /// <summary>
        /// 更新某个进程时间时发生
        /// </summary>
        event EventHandler OnUpdateTime;
        /// <summary>
        /// 初始化完成时发生
        /// </summary>
        event EventHandler OnStarted;
        /// <summary>
        /// 手动暂停或恢复统计状态变化时发生
        /// </summary>
        event EventHandler OnPauseStateChanged;
    }
}
