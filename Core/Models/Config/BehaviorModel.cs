using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Core.Models.Config
{
    /// <summary>
    /// 行为
    /// </summary>
    public class BehaviorModel
    {
        [Config(Name = "睡眠监测", Description = "离开电脑或锁屏时自动停止统计，重启软件生效。（一般情况不建议关闭）", Group = "偏好")]
        /// <summary>
        /// 睡眠监测
        /// </summary>
        public bool IsSleepWatch { get; set; } = true;
        [Config(Options = "3分钟|5分钟|10分钟|15分钟|30分钟", Name = "空闲判定时长", Description = "无键鼠操作超过该时长后判定为离开电脑并暂停统计", Group = "偏好")]
        /// <summary>
        /// 空闲判定时长选项索引（0:3分钟, 1:5分钟, 2:10分钟, 3:15分钟, 4:30分钟）
        /// </summary>
        public int SleepIdleMinutesOption { get; set; } = 1;
        [Config(IsCanImportExport = true, Name = "忽略应用", Description = "可以通过进程名称或者正则表达式进行匹配。当使用正则表达式时可以匹配程序路径", Group = "忽略应用", Placeholder = "进程名称，不需要输入.exe。支持正则表达式")]
        /// <summary>
        /// 忽略的进程列表
        /// </summary>
        public List<string> IgnoreProcessList { get; set; } = new List<string>();

        /// <summary>
        /// 忽略的URL列表（已停用网页统计，保留属性以兼容旧配置文件）
        /// </summary>
        public List<string> IgnoreURLList { get; set; } = new List<string>();

        [Config(Name = "应用白名单", Description = "仅统计白名单内的应用", Group = "应用白名单")]
        /// <summary>
        /// 睡眠监测
        /// </summary>
        public bool IsWhiteList { get; set; } = false;
        [Config(IsCanImportExport = true, Name = "应用白名单", Description = "可以通过进程名称或者正则表达式进行匹配，当使用正则表达式时可以匹配程序路径", Group = "应用白名单", Placeholder = "进程名称，不需要输入.exe。支持正则表达式")]
        /// <summary>
        /// 应用白名单
        /// </summary>
        public List<string> ProcessWhiteList { get; set; } = new List<string>();
    }
}
