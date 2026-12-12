# Windows 打包

在干净检出的 Windows 环境使用 PowerShell 7、NuGet CLI、VS 2022 MSBuild（含 .NET Framework 4.8 开发工具包）和 Inno Setup 6。运行 `./installer/build.ps1`。脚本从 Inno Setup 仓库固定提交下载简体中文翻译，仅构建 UI、Core 和 TaiBug。请勿在存有个人数据的输出目录打包。

工作流在 Windows 上生成 `dist` 下的安装包、绿色版和 SHA256SUMS.txt，并在临时环境中实际安装、覆盖和卸载。测试脚本仅供隔离的 CI 主机使用，会写入当前用户卸载项和开始菜单。测试使用模拟文件，不验证旧数据库架构兼容性。

先在 `ProductVersion.cs` 设置三段式版本号，再推送与其匹配、形如 `v2.0.1` 的新标签会在测试通过后自动创建公开 Release。请勿提前创建同名 Release。分支构建只上传 Actions 产物。构建不含代码签名。安装程序按用户安装，升级沿用固定 AppId，请勿随版本更改。

安装时请保持 Tai 退出，检查备份所需空间。回退时退出程序，将当前目录另存，使用旧版程序搭配升级前的完整 Data 和 AppIcons。


交互式安装按顺序检查当前用户的安装登记、运行进程、Tai task 计划任务、启动项、兼容性记录、MuiCache 和本地固定盘常用目录。只读取路径和文件元数据，不运行候选目录中的程序。绿色版需要同时存在 Tai.exe、Core.dll 和 Data\data.db。静默安装沿用原有路径规则，不自动选择绿色版。迁移要求独立的空目录，拒绝目录链接。
