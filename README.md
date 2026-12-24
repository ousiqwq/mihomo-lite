# Mihomo Lite

Windows 上的轻量级 [mihomo](https://github.com/MetaCubeX/mihomo) 桌面控制器。用一张线路图管理流量去向，给一组域名和 IP 选好出口，就能让不同应用和服务各走各的线路。

**[下载 Windows x64 版](../../releases/latest)**　·　[规则组](#规则组)　·　[链式代理](#链式代理)　·　[命令行](#命令行)

![线路图中，办公内网直连，开发工具走三跳代理链，影音服务走默认代理，广告请求被拒绝](docs/routing.png)

## 规则组

每个规则组有自己的名称、图标和出口。点击组名可批量编辑条件，点击右侧出口可将整组改为直连、拒绝、默认代理、指定节点、策略组或代理链。

| 条件 | 匹配范围 |
| --- | --- |
| `example.org` | 域名及所有子域名 |
| `=api.example.org` | 仅匹配该完整域名 |
| `192.0.2.0/24`、`2001:db8::/32` | IPv4 与 IPv6 网段，也支持单个 IP |
| `geosite:cn`、`geoip:cn` | 域名分类和 IP 地区 |

内置 16 个图标。支持查找、整理去重、启停和排序。选择「精确优先」时，更具体的条件先匹配。选择「按组顺序」时，上面的组先匹配。

<details>
<summary>查看规则组编辑器</summary>

![规则组编辑器](docs/group.png)

</details>

## 链式代理

节点可以单独使用，也能串成多跳代理链。第一跳是入口，最后一跳是访问目标的出口。可以插入中转、调换顺序或整链反转。链名和节点名变更后，引用它们的分流方案会同步更新。

![代理链编辑器](docs/chain.png)

## 节点与分流方案

- **节点管理**　提供 VMess、VLESS、AnyTLS、Trojan、Shadowsocks、Hysteria2、TUIC、HTTP/HTTPS 和 SOCKS5 表单，也支持分享链接、Base64、内联节点 YAML 和 HTTPS 订阅。
- **独立方案**　每套方案保存自己的规则组、匹配顺序、基础规则、默认代理和其余流量出口。可配合国内及局域网直连、来源规则使用。
- **临时模式**　全局代理、全部直连和「代理并保留分流」可随时切换。选回原方案即可恢复，已保存的规则组仍在。

## Windows 集成

下载发行包后解压，打开 **MihomoLite.exe**。发行包包含 mihomo 内核，适用于装有 .NET Framework 4.8 的 Windows x64。首次使用地区分类时，内核可能联网获取规则数据库。

- 系统代理和 TUN 可独立勾选，启动内核时生效。运行中可选择「重启并应用」。TUN 需要管理员权限，支持 mixed、system、gVisor 和 mips 四种协议栈。
- 关闭窗口收起到托盘。退出后再次打开会恢复上次运行状态，主动停止内核后会保持停止。可选登录自启并收起到托盘。
- 使用原生 WinForms，支持深色、浅色、跟随系统和窗口尺寸记忆。

## 命令行

`mhctl.exe` 与图形界面共用配置。下例将两个域名和一个网段加入同一个直连组。

```powershell
.\mhctl.exe status
.\mhctl.exe ruleset put '办公内网' work direct 'wiki.example.org' 'files.example.org' '192.0.2.0/24'
.\mhctl.exe ruleset show '办公内网'
.\mhctl.exe help
```

`ruleset put` 会替换同名组的全部条件。仅调整出口时可用 `ruleset target`。另提供 [Codex Skill](skill/mihomo-lite/SKILL.md)。

## 数据与许可

节点配置与订阅地址使用 Windows 当前用户的 DPAPI 保护。规则和显示名称可读，内核运行和校验期间会生成含连接信息的文件。请勿公开个人配置或运行目录。图中均为演示数据。

Mihomo Lite 采用 [GNU GPL v3.0](LICENSE)。[第三方组件与源码](NOTICE)
