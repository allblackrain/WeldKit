using System;
using System.Collections.Generic;
using System.IO;
using ClosedXML.Excel;
using WeldKit.Domain.Models;
using WeldKit.Infrastructure.Excel;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>验证 WPS 导出不再依赖外部模板文件，且分页正常。</summary>
    public class WpsExportTests
    {
        private static ProductInfoModel SampleProduct()
        {
            return new ProductInfoModel
            {
                ProductNumber = "TEST-2026-001",
                ProductName = "测试容器",
                DrawingNumber = "DWG-001",
                VesselCategory = "II"
            };
        }

        private static WeldDataModel SampleWeld(string no)
        {
            return new WeldDataModel
            {
                WeldNo = no,
                Part = "筒体",
                Material1 = "Q345R",
                WeldingDataList = new List<WeldingDataModel>
                {
                    new WeldingDataModel
                    {
                        Layer = "1", Pass = "1", Method = "SMAW",
                        PQRNo = "PQR-001", WelderCode = "SMAW-FeⅡ-1G-12-Fef3J",
                        FillerBrand = "E5015", FillerSpec = "φ4.0",
                        CurrentMin = "140", CurrentMax = "180",
                        VoltageMin = "22", VoltageMax = "26"
                    }
                }
            };
        }

        [Fact]
        public void Export_WithoutTemplate_UsesBuiltInWorkbook()
        {
            string dir = Path.Combine(Path.GetTempPath(), "WeldKit_WpsTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string outPath = Path.Combine(dir, "WPS.xlsx");
            try
            {
                var exporter = new ClosedXmlWpsExporter();
                exporter.Export(null, outPath, SampleProduct(),
                    new List<WeldDataModel> { SampleWeld("A1") }, Path.Combine(dir, "JointDiagram"));

                Assert.True(File.Exists(outPath));
                using (var wb = new XLWorkbook(outPath))
                {
                    Assert.Equal(6, wb.Worksheets.Count);
                    Assert.NotNull(wb.Worksheet("封面"));
                    Assert.NotNull(wb.Worksheet("接头编号表"));
                    Assert.NotNull(wb.Worksheet("焊接材料汇总表"));
                    Assert.NotNull(wb.Worksheet("焊接工艺卡"));

                    Assert.Equal("TEST-2026-001", wb.Worksheet("封面").Cell("G23").GetString());
                    Assert.Equal("A1", wb.Worksheet("接头编号表").Cell("A5").GetString());
                    Assert.Equal("TEST-2026-001", wb.Worksheet("焊接工艺卡").Cell("C4").GetString());
                    Assert.Equal("A1", wb.Worksheet("焊接工艺卡").Cell("E4").GetString());
                    Assert.Equal("140~180", wb.Worksheet("焊接工艺卡").Cell("G12").GetString());
                    Assert.Equal("E5015", wb.Worksheet("焊接工艺卡").Cell("D12").GetString());
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void Export_ManyWelds_PaginatesBuiltInWorkbook()
        {
            string dir = Path.Combine(Path.GetTempPath(), "WeldKit_WpsTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string outPath = Path.Combine(dir, "WPS_Many.xlsx");
            try
            {
                var welds = new List<WeldDataModel>();
                for (int i = 1; i <= 16; i++) welds.Add(SampleWeld("A" + i));

                new ClosedXmlWpsExporter().Export("", outPath, SampleProduct(), welds, null);

                using (var wb = new XLWorkbook(outPath))
                {
                    var joint = wb.Worksheet("接头编号表");
                    Assert.Equal("A1", joint.Cell("A5").GetString());
                    Assert.Equal("A16", joint.Cell("A25").GetString()); // 第 2 页第一条
                    // 封面1 + 示意图1 + 接头编号表2 + 材料汇总1 + 技术要求1 = 6，工艺卡首页为第7页
                    Assert.Equal("第7页", wb.Worksheet("焊接工艺卡").Cell("N2").GetString());
                }
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
