# WFP原生禁网（V0.6.9，待试用）

使用Windows自带BFE/WFP接口，不额外安装软件、驱动或常驻服务，不开启Windows防火墙。**MpsSvc/Windows防火墙关闭或缺失时，只要BFE与WFP仍可用且当前账户有权限，可以尝试本方式。**BFE停止、系统核心组件缺失或拒绝访问时明确失败，不自动修复/启动服务。

## 操作入口

完整工具箱：**新增 · 待试用 → WFP原生禁网**；原“应用联网与上传限速”也有同一页面。默认选“WFP禁止应用联网”。

1. 选择目标EXE完整本地路径；先点“检测WFP”，查看BFE/本工具该路径的过滤器。进入页面不会自动修改或启动命令。
2. 需要修改时手动以管理员运行工具箱，核对确认窗口中的路径和影响。WFP检测/修改直接调用系统接口，不启动PowerShell或执行目标EXE。
3. 选择“WFP恢复应用联网”，只删除本工具该路径对应的四个过滤器。EXE已删除/重命名时可以手填原路径恢复；不会删其他应用规则。
4. “检测防火墙/QoS”仍是原组件检测；旧“禁止应用联网/恢复应用联网”仍是Windows防火墙规则方式。**WFP恢复不会删除旧防火墙规则，旧恢复也不会删除WFP过滤器**，要恢复曾使用的对应方式。

BAT自动化（工具箱和独立版一致）：添加 **WFP禁止应用联网 / WFP恢复应用联网**，选EXE填完整路径，参数2、3留空。动作可以放在条件分支，不允许放入自动重试块。导出仍是单BAT，运行电脑需要管理员、BFE/WFP和原有Windows PowerShell/编译环境；不需要旁边再带工具箱或辅助EXE。

## 规则范围与持久性

- 通过SDK的FwpmGetAppIdFromFileName0读取系统应用标识，按完整应用标识精确相等匹配。分别创建ALE_AUTH_CONNECT和ALE_AUTH_RECV_ACCEPT的IPv4/IPv6四层阻止过滤器；不靠PID/文件名猜测、不执行选择的EXE。
- 可能影响该软件的局域网、本机回环和本地服务连接。子进程/代理/其他EXE需分别控制；不是应用隔离沙箱。已有连接与重授权效果依系统实现，建议重启目标应用后核对实际流量。
- 过滤器与专用子层使用持久标记，不依赖工具箱保持打开。**删除工具/脚本文件不会自动解除禁网**，需要执行对应恢复。共享专用子层保留，空子层本身不会阻止流量。
- 不关联宿主Provider服务，避免BFE在服务不存在时停用Provider过滤器；不创建/绑定/冒用系统服务。不添加callout、不改变安全产品规则或访问权限、不使用允许动作/清除其他动作权限标志。
- 四层过滤器在一个BFE事务内核对并增删，任一失败则请求回退；提交后再次读取。提交确认丢失、回退或后续核验失败均显示未确认，不伪称未发生更改或已拦截。已有同名但标识/匹配范围异常的过滤器会拒绝覆盖/删除。
- 以路径和层生成稳定过滤器键，记录系统AppId的校验信息。卷映射、设备路径或应用系统标识变化时拒绝静默重指向旧规则；先恢复再重建。检测会尽量核对当前EXE标识，文件不可读/不存在时不声称已核对当前应用。
- BFE停用、组织权限限制、其他安全软件的规则优先级/防护、系统版本、更新与重启都可能影响实际效果。本版已验证逻辑和结构，**未在真实Windows或火绒/360环境确认拦截与重启保持**，请先用普通测试应用，实际检查IPv4/IPv6、TCP/UDP与重启后的状态。

## 模板、日志与兼容

WFP源码在 **src/ApplicationWfp.cs**；编译时复制到EXE旁的 **Scripts/ApplicationWfp.cs**，与Scripts/ApplicationTraffic.ps1一同作为带SHA-256校验的导出模板。独立包根目录已包含这份复制文件。完整升级并保留Scripts，不要把不同版本的源码模板混用。主界面原生WFP调用用已编译代码，导出BAT才需要将同版C#源码嵌入。

BAT在运行时按需编译内嵌的同版源码并调用WFP，不释放/安装第三方驱动或辅助EXE。沿用已有单BAT封装、UAC、窗口/自删选项；旧封装仍包含编码载荷，不宣称所有安全产品都不提示。主界面WFP不启动脚本进程，其他旧防火墙/QoS功能仍沿用显式操作后的可见PowerShell。

主界面WFP日志位于 **软件目录/Logs/operations-v1.tsv**，记录设备身份、主机名、MAC/IP、时间、操作/路径和结果；BAT位于 **BAT目录/Logs/network-operations-v1.tsv**。日志不可写会报告失败，不回退到AppData/TEMP。Windows配置本身与系统事件不属于工具日志。

程序仍以.NET Framework4.5官方引用编译。Win7 SP1需具备相应运行库/系统更新；本地系统DLL安全加载可能需要KB2533623等支持，缺失则报告不可用，不自动安装。Server冻结版不更改。**限速功能没有扩大：仍仅原生临时上传QoS，不能实现下载/双向限速。**

## 验证证据

- 对照微软SDK结构字段，C/MS ABI布局检查覆盖32/64位；云端实际.NET Marshal检查为64位，Windows32位运行与Add-Type编译检查已加入测试入口，未在云端执行。
- 通过注入WFP后端验证四层精确范围、幂等、归属冲突、部分创建/删除失败、命名空间回退、提交结果丢失、提交后核验失败、已删EXE恢复、AppId变化和检测不修改。
- 未真实创建云端/用户Windows的WFP过滤器；模拟通过不等于真实拦截或通过杀毒认证。详细数量见validation-v069.json。

参考：[FWPM_FILTER0](https://learn.microsoft.com/windows/win32/api/fwpmtypes/ns-fwpmtypes-fwpm_filter0)、[FwpmGetAppIdFromFileName0](https://learn.microsoft.com/windows/win32/api/fwpmu/nf-fwpmu-fwpmgetappidfromfilename0)、[FWPM_PROVIDER0](https://learn.microsoft.com/windows/win32/api/fwpmtypes/ns-fwpmtypes-fwpm_provider0)。
