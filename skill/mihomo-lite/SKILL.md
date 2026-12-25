---
name: mihomo-lite
description: 使用 Windows 上的 mhctl 管理 Mihomo Lite 的启动偏好、节点、规则组、分流方案、代理链和订阅。适用于用户明确要求查看或操作 Mihomo Lite 的场景。
---

# Mihomo Lite

在 PowerShell 中用 `Get-Command -Name 'mhctl.exe' -CommandType Application` 定位命令。若未加入 PATH，可在用户指定的安装目录中定位同名程序。仅操作用户指定的实例。

读取 `status` 和 `help`，确认实际状态与可用命令。命令通常返回 UTF-8 JSON。检查退出码，失败时先处理错误，再执行依赖该结果的操作。

## 运行状态

- `running`、`liveTun`、`systemProxy` 表示当前状态。`startTun`、`startSystem`、`startStack` 表示下次启动的选择。`resumeCore` 表示重新打开时是否恢复运行。
- `startup tun on|off`、`startup system on|off` 和 `startup stack mixed|system|gvisor|mips` 仅保存偏好。运行中省略 startup 会尝试立即应用。仅在用户要求时切换网络接管、重启或调整登录自启。
- `start` 和 `restart` 按偏好启动。TUN 需要 Windows 管理员授权。`stop` 保留勾选项并取消手动打开时的自动恢复。开启 `autostart` 后，登录 Windows 会按勾选项启动内核，即使之前手动停止过。
- `autostart on` 开启普通自启。经用户明确要求，在管理员终端运行 `autostart admin` 可安装受保护的程序副本并注册当前用户的管理员登录任务，登录时启动 TUN 无需再次确认。用 `status` 核对 `autoStart` 和 `adminAutoStart`。用管理员权限运行 `autostart off` 可移除登录任务。
- `tunReady` 表示内核开启 TUN 且网卡已连接，`liveStack`、`tunDevice` 和 `tunProblem` 给出实际协议栈、网卡及异常。自动恢复时若两项均已勾选，TUN 失败会尝试单独启动系统代理并保留选择。运行中执行 `tun on` 可能重启内核。

## 规则与方案

- `plan list` 查看当前方案和临时模式。`plan save` 复制方案并切换到副本，`plan use` 恢复指定方案。`mode rule` 切回默认方案。`mode proxy` 保留当前自定义规则组，其余走代理。
- 使用 `ruleset list` 和 `ruleset show` 读取完整条件。`ruleset put` 会整组替换，追加时应合并原条件。只改出口用 `ruleset target`。用 `ruleset icons` 查看图标。
- 域名默认包含子域，前缀 = 表示精确匹配。可混用 IP、CIDR、GeoSite 和 GeoIP。出口可选 direct、proxy、reject 或 node:名称。
- `nodes` 查看节点及策略组，`chain list` 和 `chain show` 查看代理链与引用。`chain put` 按入口到出口的顺序创建或替换整条链。链和节点跨方案共享。删除前检查引用，明确替代出口。
- 导入或更新订阅会替换上一个来源。敏感资料通过界面或标准输入传递。避免在命令参数、回复和日志中暴露密钥、地址、订阅或分享链接。

修改后用 `status` 和相应列表核对结果。运行时可用 `rules` 核对命中，停止时用 `check` 校验配置。区分已保存、已生效和实际连通三种结果。
