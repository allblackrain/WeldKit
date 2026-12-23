# WeldKit

压力容器焊接工艺管理工具集 —— 从 ERP 集成工作台中抽离的独立 WPF 应用，覆盖**焊缝数据录入 / WPS 工艺规程导出 / 焊工资格管理 / 焊接工艺评定**三大业务域，无 ERP、无 CAD、无企业内网依赖，开箱可编译运行。

## 功能一览

| 模块 | 说明 | 依据标准 |
|---|---|---|
| **焊接数据** | 焊缝与焊道参数录入、按产品编号分区保存、节点图型式码推荐与预览、WPS 工艺规程导出、PQR/pWPS 适用性推荐、焊工代号判定 | NB/T 47014-2023、TSG Z6002 |
| **焊工资格** | 焊工档案、资格项目代号生成与解析、八维覆盖判定、到期提醒 | TSG Z6002 |
| **焊接工艺评定（WPQ）** | pWPS / PQR 台账与表单、母材与填充金属牌号库、表 5 / 表 15 评定因素、厚度覆盖范围计算、附录 C~F 特殊接头、评定报告生成 | NB/T 47014-2023 |

## 技术栈与架构

- **.NET 10 / WPF**（`net10.0-windows`），MVVM 使用 CommunityToolkit 风格的轻量模型 + `Microsoft.Extensions.DependencyInjection`
- **SQLite**：`Microsoft.Data.Sqlite` 裸 ADO.NET，无 ORM；共享盘写入走 `SqliteWriteGuard`（`BEGIN IMMEDIATE` + 退避重试）
- **Excel / Word**：`ClosedXML` + `DocumentFormat.OpenXml`（文件级读写，不驱动 Office 进程）
- **四层依赖**：`Presentation → Application → Domain`，`Infrastructure → Application + Domain`；Domain 除 `FileLog` 外零 IO、零外部依赖

```
src/
  WeldKit.Domain/         实体、纯业务规则、评定计算与报告 HTML 生成
  WeldKit.Application/    用例编排与端口（Abstractions）
  WeldKit.Infrastructure/ SQLite 建库与仓储、WPS 导出、简图存储、设置存储
  WeldKit.Presentation/   WPF 组合根、Shell 工作台、三个模块界面
tests/WeldKit.Tests/      xUnit 规则与数据库冒烟测试
docs/                    节点图命名规则
```

## 构建与运行

要求 **.NET 10 SDK** 与 **Windows（WPF）**：

```bash
dotnet build WeldKit.slnx
dotnet test  WeldKit.slnx
dotnet run --project src/WeldKit.Presentation/WeldKit.Presentation.csproj
```

首次启动会自动在 `%APPDATA%\WeldKit\` 下创建三个 SQLite 库并播种标准码表（焊接方法、母材分类、焊材分类、评定规则库、节点图型式码共 90 行）。**不携带任何真实人员、资格或生产数据。**

## 配置

配置文件 `%APPDATA%\WeldKit\settings.ini`（`key=value`）：

| 键 | 默认值 | 用途 |
|---|---|---|
| `Sqlite.WeldingDbPath` | `%APPDATA%\WeldKit\Database\WeldKit_Welding.db` | 焊缝与焊道参数（`welds` / `wps_process` / `product_info` / `node_picture_type`） |
| `Sqlite.WelderCertDbPath` | `%APPDATA%\WeldKit\Database\WeldKit_WelderCert.db` | 焊工资格库 |
| `Sqlite.WpqDbPath` | `%APPDATA%\WeldKit\Database\WeldKit_Wpq.db` | 焊接工艺评定库；接头简图存于同目录 `Sketches\` |
| `Welding.NodePictureDir` | `%APPDATA%\WeldKit\JointDiagram` | 节点图图库根目录，可指向团队共享目录 |

把三个库路径指向同一共享目录即可多人共用评定与资格数据；写入已通过 `SqliteWriteGuard` 串行化。

## WPS 模板与节点图图库

1. **WPS 模板（已内置，零外部依赖）**：`WpsTemplateBuilder` 用代码即时生成标准 6 表工作簿（封面 / 接头编号示意图 / 接头编号表 / 焊接材料汇总表 / 焊接工艺技术要求 / 焊接工艺卡），坐标与 `ClosedXmlWpsExporter` 顶部常量严格一致，导出开箱可用。界面勾选「套用受控表单」后，仍可选择企业自己的受控 `.xlsx` 原地写入（按常量区坐标对齐即可）。
2. **节点图图库（JointDiagram，可选自备）**：按 `docs/焊接节点图命名规则.md` 的 `族\型式码\参数.jpg` 目录结构摆放图片，目录由 `Welding.NodePictureDir` 指定。文件缺失不影响录入、保存与 WPS 导出（只是不插图），预览区会提示候选路径。

## 可选：从已有工艺库收集焊缝

「焊接数据 → 从工艺卡收集」通过 `IProcessCardSource` 端口读取可选的外部 SQLite 库（`mbom` / `pressure_card_row` / `nozzle_card_row` 三张表）。独立部署时没有这些表，功能会给出提示且不影响其他操作；如需启用，把 `Sqlite.WeldingDbPath` 指向含这三张表的库，或自行实现 `IProcessCardSource` 接入其他数据源。

## 相关项目（Related Work）

GitHub 上尚无与 WeldKit 完全对标的项目——尤其是「中文承压设备标准 + 单机桌面 + 完整评定覆盖规则」这一组合。以下是几个相近方向的开源与商业软件，便于判断是否适用：

| 项目 | 形态 / 技术栈 | 覆盖范围 | 与 WeldKit 的差异 |
|---|---|---|---|
| [nguyenhoang287/welding-management-system](https://github.com/nguyenhoang287/welding-management-system) | Rust + Dioxus 桌面 + PostgreSQL 17 | 焊工资格、WPS、焊口图、七阶段流转、NDT、QC 证据、ITP、XLSX 报表 | 功能最完整的开源桌面焊接质量系统，但面向国际/越南工程口径，不含 NB/T 47014 厚度覆盖与 TSG Z6002 八维判定；AGPL-3.0 |
| [michaelchndra/e-wtr](https://github.com/michaelchndra/e-wtr) | Next.js + Prisma（Web） | 焊工 / WPS 台账、WTR 生命周期、NDT、缺陷跟踪 | 偏 EPCC 管道施工文档流，不做评定覆盖范围计算 |
| [ashfordeOU/aero-agent-skills](https://github.com/ashfordeOU/aero-agent-skills/blob/main/skills/manufacturing-quality/special-processes/welding-qualification/SKILL.md) | Python 规则片段 | WPS/PQR 热输入、厚度覆盖、重评判定 | 按航空 AWS D17.1 / AS9100 口径，非承压设备标准 |
| [Kosmoray/dayan-enterprise-ai-skills](https://github.com/Kosmoray/dayan-enterprise-ai-skills/blob/main/skills/dayan-ship-offshore-ndt-weld-log/SKILL.md) | 核查清单 | 海工 WPS/WPQR 与 NDT 齐套核查 | 按 ASME IX / AWS D1.1 / ISO 15614，非计算型规则库 |
| [XiupingWu/welding-procedure-training-model](https://github.com/XiupingWu/welding-procedure-training-model) | Python 机器学习 | 焊接工艺参数预测 | 统计/预测模型，与 WeldKit 的确定性标准判定不是一类 |
| Weldassistant（商业闭源） | Windows 桌面 | WPS/WPQR 管理、焊工资格（EN ISO 9606）、焊接成本计算 | 定位最接近，但走 EN/ISO 体系，不支持国内承压标准且需付费 |

WeldKit 的侧重点是把 **NB/T 47014-2023 评定覆盖规则（表 5/6/15、附录 C~F）** 与 **TSG Z6002 焊工资格判定** 实现为可单测的纯领域代码，配合内置 WPS 模板生成与节点图命名规则，以 MIT 许可、单机零外部依赖的方式交付。

## 免责声明

项目中的标准条款、分类表与计算规则仅供工程参考。**实际生产中的焊接工艺评定、焊工资格判定与工艺文件签发，应按现行有效标准及企业质量体系由具备资质的人员审核确认。** 软件按 MIT 许可证提供，不附带任何明示或默示担保。

## 许可

[MIT](LICENSE)
