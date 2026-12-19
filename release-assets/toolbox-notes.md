## V0.6.13 更新

- BAT 自动化采用 07 蓝灰工作室界面。工具栏保留添加、打开、保存和生成，支持右键编辑、复制及拖动序号排序。启动仍进入系统概览。
- 清空文件夹保留根层 `desktop.ini` 和所选目录属性。仅为当前账户已确认的本地标准目录补回缺失的本地化配置。打开指定文件夹可选择本地目录或填写 UNC 路径。按键录入修复 Ctrl+A，新增列表选键及扩展按键。
- **新增 · 待试用 → 主机名与 IPv4 配置**。前三段、掩码、网关可设，末段读取主机名最后三位。例如 `PC-023` 对应 `192.168.30.23`。
- **学生机管理 → 学生机与网络唤醒**。多选设备后右键按 MAC 分配，核对原名称、新名称和目标 IP 后生成单个 BAT。
- BAT 不自动保存运行日志。网络恢复备份位于 BAT 旁的 `Backups/Network`。可见 BAT 自清理会保留工作流退出码。

解压后运行 `WinForms.exe`，保留同版 `Scripts` 和 `Database`。升级时把原 EXE 旁的 `Data` 复制到新 EXE 旁，机房清单位于 `Data/students-v055.tsv`。

地址动作需管理员，MAC 自动改名仅适用于工作组电脑，改名需手动重启。自动化验证覆盖已知地址冲突、失败回退和两个 BAT 引擎。真实机房网卡、中文资源管理器显示以及火绒和 360 组合仍需实机核对。

[BAT 自动化截图](https://github.com/dayazilaile/WinForms/blob/v0.6.13/docs/automation-v0613.png) · [BAT 独立版](https://github.com/dayazilaile/WinForms/releases/tag/v0.6.13-BAT)

[完整工具箱 Windows CI](https://github.com/dayazilaile/WinForms/actions/runs/50539437843)
