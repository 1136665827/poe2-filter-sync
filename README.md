# 流放之路2 国服 · NeverSink 过滤器自动同步工具 (PoE2FilterSync)

基于 .NET 10 构建的本地网页控制台小工具，专为《流放之路2》（国服《流放之路：降临》）玩家自动同步 [NeverSink-Filter-for-PoE2](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2) 过滤器到本地游戏目录，提供网页全中文可视化操作、GitHub 文件夹分组、实时 SVG 掉落效果预览以及 WeGame 冲突检测。

## 主要功能

* **自动拉取与本地同步**：直接拉取 NeverSink 官方 PoE2 GitHub Release / 分支压缩包，一键同步到 `文档\My Games\Path of Exile 2\`，支持系统代理、自定义 HTTP 代理与 GitHub 加速镜像前缀。
* **按 GitHub 文件夹分组 & 多版本说明**：将官方仓库的 7 档严格度（0 极宽松 ～ 6 极度严格）与风格主题文件夹（经典默认、暗黑护眼、极简禅意、光环等）分组展示，并在侧边提供中文选型指南。
* **内联 SVG 掉落效果预览**：在网页右侧直接以 SVG 模拟渲染常见《流放之路2》掉落物在当前过滤规则下的显示效果（含颜色、字号、光柱、小地图图标、是否被隐藏），支持切换模拟区域等级。
* **WeGame 过滤冲突检测与 `.ini` 改写**：检测 `WeGameFilters` 目录残留与 `poe2_production_tc_Config.ini` 指向，支持在游戏未运行时备份清理残留或改写 `item_filter=` 指向本地过滤器。
* **不内置规则编辑**：需要深度自定义配色、音效或规则时，可通过顶部链接前往官方 [FilterBlade](https://www.filterblade.xyz/?game=Poe2) 编辑后导出使用。

## 目录结构

* `src/`：ASP.NET Core Minimal API 后端服务与嵌入式单页前端 (`wwwroot/index.html`)
* `build.bat`：Windows 一键打包单文件 `.exe` 脚本
* `.github/workflows/release.yml`：推送 `v*` 标签时自动编译并发布 `PoE2FilterSync.exe` 到 GitHub Releases

## 使用与源码编译

### 直接使用
1. 从 [Releases](https://github.com/1136665827/poe2-filter-sync/releases) 下载 `PoE2FilterSync.exe`（自包含单文件，无需额外安装 .NET 运行时）。
2. 双击运行后会自动打开浏览器控制台页面。

### 本地编译
需要安装 [.NET 10 SDK](https://dotnet.microsoft.com/download)：
```bat
build.bat
```
输出文件位于 `dist\PoE2FilterSync.exe`。

## 致谢与声明

* 过滤器规则数据来源于 [NeverSinkDev/NeverSink-Filter-for-PoE2](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2)，版权与规则维护归原作者所有。
* 本项目采用 [MIT License](LICENSE) 开源。
