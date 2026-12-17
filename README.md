<p align="center">
  <img src="screenshots/icon.png" width="84" height="84" alt="CleanLite 图标">
</p>

<h1 align="center">CleanLite 轻净</h1>

<p align="center">
  在 Windows 上找出占空间的文件，逐项核对后再清理。
</p>

<p align="center">
  <strong>v1.2.5</strong> · Windows x64 · .NET 10 · WPF
</p>

<p align="center">
  <a href="#下载与运行">下载与运行</a> ·
  <a href="#功能截图">功能截图</a> ·
  <a href="#如何清理">如何清理</a> ·
  <a href="#查找大文件">查找大文件</a> ·
  <a href="#从源码构建">从源码构建</a>
</p>

![深色主题下的快速扫描结果，按占用大小列出完整路径和清理建议](screenshots/quick.png)

上图使用模拟数据。扫描共找到 **8.22 GB** 的项目，其中 **3.11 GB** 标为低风险。占用最大的 4.5 GB 模型仅供查看，不会进入清理清单。

## 下载与运行

1. 在仓库的 **Releases** 中选择 `v1.2.5`，下载 `CleanLite-1.2.5-win-x64.zip`。标有 `Source code` 的压缩包含源码，需要自行构建。
2. 确认电脑已安装 [.NET 10 桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。在 **Desktop Runtime** 下选择 **Windows x64**。
3. 解压后双击 `CleanLite.exe`。启动时会自动进行一次只读快速扫描，无需管理员权限。

程序本体约 330 KiB，不含运行时。当前版本未做数字签名，退出后不驻留。

## 功能截图

以下界面使用模拟数据，点击图片可查看原图。

<table>
  <tr>
    <td width="50%" valign="top">
      <a href="screenshots/search.png"><img src="screenshots/search.png" alt="筛选缓存" width="100%"></a>
      <br><strong>筛选缓存</strong><br>
      在「低风险」中搜索 cache，按名称或路径找出 5 个匹配项。
    </td>
    <td width="50%" valign="top">
      <a href="screenshots/manual.png"><img src="screenshots/manual.png" alt="手动核对清单" width="100%"></a>
      <br><strong>手动核对清单</strong><br>
      取消勾选临时文件后，清单只保留 2 个待处理文件，共 506 MB。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <a href="screenshots/location.png"><img src="screenshots/location.png" alt="选择扫描范围" width="100%"></a>
      <br><strong>选择扫描范围</strong><br>
      只扫描指定文件夹，列出大小达到 100 MB 的文件。
    </td>
    <td width="50%" valign="top">
      <a href="screenshots/folders.png"><img src="screenshots/folders.png" alt="查看目录占用" width="100%"></a>
      <br><strong>查看目录占用</strong><br>
      按占用大小排列一级目录，点击路径可打开对应文件夹。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <a href="screenshots/settings.png"><img src="screenshots/settings.png" alt="调整外观与恢复忽略项" width="100%"></a>
      <br><strong>调整外观与恢复忽略项</strong><br>
      滑动时实时显示模糊百分比，也可恢复之前忽略的路径。
    </td>
    <td width="50%" valign="top">
      <a href="screenshots/details.png"><img src="screenshots/details.png" alt="查看受保护的项目" width="100%"></a>
      <br><strong>查看受保护的项目</strong><br>
      点击模型名称查看完整路径和处理建议。该项目仅供查看。
    </td>
  </tr>
</table>

## 如何清理

**扫描不会删除文件。** 点击项目名称可以查看明细，点击路径或文件夹图标可以在资源管理器中定位。确认用途后，选择一种清理方式。

| 入口 | 哪些文件会进入确认清单 |
| --- | --- |
| 清理所选 | 仅包含你手动勾选的可清理项目。切换分类或修改搜索词会清空手动勾选。 |
| 自动清理 | 预选当前筛选结果中的全部低风险文件，独立于手动勾选。标为「需确认」的项目需手动选择。 |

在清单中逐个取消勾选想保留的文件。「全选文件」显示短横线时，表示只选中了部分文件。**只有点击「确认移入回收站」后，才会处理仍被勾选的文件。** 按 `Esc` 可以退出确认清单。

<p align="center">
  <img src="screenshots/confirm.png" width="740" alt="自动清理确认清单，逐个列出路径、大小、时间和可能影响">
</p>

### 哪些内容可以清理

| 清理建议 | 常见项目 | 注意事项 |
| --- | --- | --- |
| 低风险 | 浏览器、VS Code、npm、pip 的部分缓存，以及微信旧诊断日志 | 默认保留最近 7 天的文件。移除缓存后，应用可能需要重新下载或编译。 |
| 需确认 | 旧临时文件、已知安装包、未完成的模型下载 | 确认安装已完成或下载无需继续。已知安装包和未完成下载至少保留 24 小时。 |
| 仅查看 | AI 模型、工作区、会话记录、部分运行中的应用数据 | 可以查看位置和占用，不参与批量清理。 |

快速扫描只检查已知位置。对于用户的 `Temp` 目录，程序仅检查顶层的 `.tmp` 和 `.dmp` 文件，以及符合规则的 `_MEI` 解压子目录，且只列出超过 7 天的文件。每次快速扫描最多收集 50,000 个候选文件。

处理前，程序会再次核对文件身份、路径和修改时间。文件已更改、被占用、存在多个硬链接或无法确认回收结果时，请查看「清理记录」。停止清理只会中止后续操作，已回收的文件可以在 Windows 回收站中还原。

> **为什么清理后可用空间没有增加？** 移入回收站的文件仍占用磁盘空间。需要恢复时，请先在回收站中还原。确认无需保留后，再自行决定是否清空回收站。

## 查找大文件

点击「深度扫描」，选择本地固定磁盘或文件夹，设置文件大小下限（100 MB、500 MB 或 1 GB），然后点击「开始扫描」。

![浅色主题下的深度扫描，扫描期间实时列出大文件并支持搜索和暂停](screenshots/deep.png)

- 大文件**分批出现**，扫描期间可以搜索、按大小排序或打开所在位置。暂停会冻结列表，取消后保留已显示的结果并标记为不完整。
- 扫描完成后可切换到**「目录占用」**查看一级目录。文件大小下限只影响大文件列表。目录统计可能包含已列出的大文件，两组数字不能直接相加。
- 深度扫描结果**仅供查看**，不参与手动或自动清理。最多列出 10,000 个大文件，受访问权限、链接和离线文件影响，统计可能不完整。

## 常用操作

| 操作 | 方法 |
| --- | --- |
| 搜索项目名称或路径 | 按 `Ctrl + F` |
| 重新快速扫描 | 空闲时按 `F5` |
| 复制完整路径 | 右键点击结果，选择「复制完整路径」 |
| 忽略文件或目录 | 右键选择「忽略此路径」。忽略单个文件会保留同组其他文件，忽略目录会跳过其下内容，目录统计同步更新。 |
| 恢复全部忽略项 | 在设置中勾选「恢复已忽略的路径」并保存。保存失败时会撤销更改并提示。 |
| 调整外观 | 点击太阳或月亮图标切换深浅主题。在设置中点击或拖动「背景模糊」滑杆，聚焦后可用方向键按 1% 微调。启用「减少透明度」或由系统控制模糊时，滑杆停用。 |

## 本地数据与问题反馈

程序不发送遥测数据，也不会联网检查更新。以下文件保存在当前 Windows 用户的本地目录中。

| 文件 | 内容 |
| --- | --- |
| `%LOCALAPPDATA%\CleanLite\options.json` | 外观设置及忽略路径 |
| `%LOCALAPPDATA%\CleanLite\history.txt` | 清理时间、文件路径和处理结果 |

提交 Issue 时，请附上 Windows 版本、CleanLite 版本、复现步骤、预期结果和实际结果。截图和日志中可能包含用户名、文件名和私人路径，请先遮挡或替换这些信息。

## 从源码构建

在 Windows x64 上安装 [.NET 10 SDK x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)，在仓库根目录打开 PowerShell，运行以下命令。

```powershell
.\src\build.cmd
```

构建脚本会将单文件程序输出到 `Release\CleanLite.exe`。程序依赖桌面运行时，不需要第三方 NuGet 包。

<details>
<summary>开发者测试与注意事项</summary>

使用 `VERIFY` 编译常量构建独立验证版。验证版会生成测试样本，执行本机只读扫描和界面检查，并将截图和 `verify.log` 写入运行目录。请在单独的测试目录运行，不要公开包含真实路径的验证产物。

独立项目 `src\tests\Test.csproj` 用于测试文件保护和回收站流程。运行时会在专用测试目录创建随机文件，并实际将该样本移入回收站，不会清空回收站。

</details>

## 第三方声明

[NativeFile.cs](src/NativeFile.cs) 中的文件身份校验代码改编自 [lw.CleanC](https://github.com/lxw112190/lw.CleanC/tree/8c35d8585ac6d34111bf884d3b7f2eb4bbfe1ada)。原作者的版权声明和 MIT 许可全文见 [NOTICE.txt](src/NOTICE.txt)，也可以在设置中的「关于 CleanLite」查看。
