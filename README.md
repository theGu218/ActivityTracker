# ActivityTracker
> **[2.0 桌面预览版的下载、运行与验收](docs/DESKTOP.md)**
>
> 当前开发主线是 Windows x64 桌面版。打开 `ActivityTracker.exe` 即可查看今天使用了哪些应用，点击应用可查看每小时用时。关闭看板后默认由托盘继续记录。开发版沿用 **2.0.0-preview.4** 的版本号，近期改动见[桌面版更新日志](docs/DESKTOP.md#开发版更新记录)。

## Python 版（维护中）

以下内容适用于原有的 Python 版。两个版本的数据库独立，统计不能相加。

Windows 本地应用时长统计工具。后台采集应用级活动，用默认浏览器查看离线看板。当前版本为 **1.0.0-alpha.2**，适合本地试用。

## 试用

1. 如果拿到目录版，请解压整个文件夹。双击 `ActivityTracker.exe`，保留同目录的 `_internal` 文件夹。
2. 看板首次采样约需 2 秒，默认每 10 秒刷新。再次双击会复用后台并打开看板。访问凭据由启动器传入，请勿分享启动链接。
3. 在“应用管理”中为 MuMu 等软件勾选“挂机”并保存。其他软件默认只在前台操作或后台持续发声时计时。
4. 关闭标签页保留采集。在“设置”中使用“保存并退出”结束后台。开机启动默认不创建，启用后在用户登录时用 `--service` 静默启动。

## 统计口径

| 指标 | 定义 |
| --- | --- |
| 电脑运行 | 本程序覆盖的清醒时间。含锁屏，排除未运行、休眠和过长的采样缺口 |
| 专注 | 唯一前台应用。默认无键鼠输入 180 秒后暂停，前台应用持续发声时豁免。锁屏暂停 |
| 闲置 | 运行减专注，含锁屏、无焦点和无法识别应用的时间 |
| 使用次数 | 每次进入专注状态算一次，同一应用持续使用、同组窗口切换或跨午夜不会重复增加。闲置后恢复会新增一次 |
| 后台伴随 | 各应用独立累计。仅计持续发声或用户勾选挂机的应用。主账本已计入的应用跳过，音频和挂机重复时按音频计 |
| 时间线 | 记录每段专注的起始时间和时长，按本地自然日分段，界面展示所选范围最近 200 段 |

例如 4 小时中写代码 2 小时、浏览器 1 小时、闲置 1 小时，同时听歌 4 小时、模拟器挂机 3 小时。主账本合计 3 小时，副账本累计 7 小时。数据按确认的采样状态计算，实际播放的头几秒可能被过滤。

- 前台采样间隔可设 1～5 秒。音频检测约每 250 毫秒读取会话输出电平，约每 2 秒枚举会话。持续约 5 秒才计时，允许约 1.5 秒短暂停顿。静音或信号不足可能漏记。没有音频设备或接口异常时，前台与手动挂机继续工作。
- 音频按应用识别，浏览器后台标签发声也可能使同浏览器的前台操作获得豁免。
- MuMu 根据内置进程名合并，多个实例只计一份。版本差异可在“应用管理”里添加实际运行的进程名并归组。避免将独立更新服务归入挂机组。
- 调整显示名称和分类会改变历史展示。进程归组只影响后续采样。当前不自动迁移旧 JSON 数据。

## 存储与隐私

数据位于 `%LOCALAPPDATA%\ActivityTracker`，与启动路径无关。只记录应用标识、用时、专注时间段、分类及用户设置。没有窗口标题、网址、聊天内容、键盘内容或录音。数据库未额外加密，请保护好 Windows 用户账户。

- `activity.db` 使用 SQLite WAL，每 30 秒尝试提交，正常退出也会提交。强制终止可能丢失最近未保存的数据。备份前请正常退出再复制整个数据目录。
- `activity.log` 为限量故障日志。`session.key` 为当前会话的本机凭据。请勿上传数据目录或将其附在 Issue 中。
- 仅绑定 `127.0.0.1`，默认端口 18765。端口被占用时程序停止启动。需要更改时，在数据目录中新建 `bootstrap.ini`，保存后重新启动。

```ini
[http]
port=18766
```

## 源码运行

目标环境是 Windows x64 和 Python 3.12～3.14。下列命令使用 PowerShell，在仓库根目录执行。仅运行时可将依赖文件换成 `requirements.txt`。

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements-dev.txt
.\.venv\Scripts\pythonw.exe main.py
```

静默采集可在末尾加上 `--service`。调试时使用 `python.exe main.py`，按 Ctrl+C 退出。原生 HTML、CSS、JavaScript 和 SVG 无需前端构建步骤。

## 验证与打包

请先退出已运行的 ActivityTracker。集成测试使用临时数据目录和随机本机端口，实际采集数秒后退出。单元测试仅操作临时快捷方式。

```powershell
.\.venv\Scripts\python.exe -m unittest discover -s tests -v
.\.venv\Scripts\python.exe tests/smoke.py
.\.venv\Scripts\python.exe -m PyInstaller packaging/ActivityTracker.spec
.\.venv\Scripts\python.exe tests/smoke.py dist/ActivityTracker/ActivityTracker.exe
```

输出目录为 `dist/ActivityTracker/`。新版覆盖已有构建时请先确认输出目录中没有个人文件。源码和打包版共用同一用户数据库及互斥锁。

## GitHub 协作流程

1. 用 Issue 记录需求、复现方式和验收条件。请使用模拟数据描述问题。
2. 从最新 main 开始，按独立改动提交。获授权的文档、样式和低风险小功能可以直接推送 main。大规模重构、数据库改动、核心统计逻辑调整及其他高风险改动走短期分支和 PR。
3. 普通推送和面向 main 的 PR 都会触发 GitHub Actions，验证 .NET 桌面版和 Python 版。直接推送后核对 CI，PR 等 CI 通过并由负责人确认后再合并，保留独立提交。
4. main 禁止删除和强推。GitHub 自动清理合并后的远端来源分支。提交记录和标签不要包含个人活动数据。
5. 发布前完成真实音乐播放与暂停、MuMu 多开、锁屏、休眠、登录自启及长时间内存测试。核对 SQLite 运行库版本和 [WAL 修复说明](https://sqlite.org/wal.html#the_wal_reset_bug)。
6. 确认发布范围、许可与更新日志后，给验证过的提交打版本标签，在 GitHub Releases 附上整个目录的压缩包及校验值。

普通推送与 PR 自动生成带提交号的 ZIP、SHA256 和更新说明，在对应 Actions 运行页的 Artifacts 中保留 14 天。仅版本标签会进入发布草稿步骤。CI 在 Windows 目录版上试跑 42 秒，检查工作集峰值样本和退出前的定期写入，不能替代长时间真机验证。

参考 [更新日志](changelog.md)、[架构与统计口径](docs/ARCHITECTURE.md)、[路线图](docs/ROADMAP.md)、[隐私说明](PRIVACY.md)、[贡献指南](CONTRIBUTING.md) 与 [看板回归检查](tests/dashboard.md)。
